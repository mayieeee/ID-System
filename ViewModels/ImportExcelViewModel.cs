using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class ImportExcelViewModel : ViewModelBase
{
    private readonly Action<string>? _navigateTo;
    private readonly AsyncRelayCommand _selectFilesCommand;
    private readonly AsyncRelayCommand _importCommand;
    private readonly RelayCommand _cancelCommand;
    private IReadOnlyList<ExcelStudentPreviewRow> _previewRows = [];
    private IReadOnlyList<ImportErrorRow> _errorRows = [];
    private string _schoolYear;
    private string _selectedFilesText = "No Excel file selected yet.";
    private string _summaryText = "Select one or more Excel files to preview records before saving.";
    private string _operationStatus = string.Empty;
    private bool _updateDuplicates;
    private bool _isPreviewLoading;
    private bool _isImporting;
    private bool _canCancelOperation;
    private double _progressValue;
    private int _operationGate;
    private CancellationTokenSource? _operationCancellation;

    public ImportExcelViewModel(Action<string>? navigateTo = null)
    {
        _navigateTo = navigateTo;
        _schoolYear = SettingsService.GetSetting("DefaultSchoolYear") ?? "2025-2026";
        _selectFilesCommand = new AsyncRelayCommand(
            _ => SelectFilesAsync(),
            _ => !IsImportBusy,
            HandleCommandException);
        _importCommand = new AsyncRelayCommand(
            _ => ImportRowsAsync(),
            _ => !IsImportBusy && PreviewRows.Count > 0,
            HandleCommandException);
        _cancelCommand = new RelayCommand(_ => CancelOperation(), _ => IsImportBusy && CanCancelOperation);
        SelectFilesCommand = _selectFilesCommand;
        ImportCommand = _importCommand;
        CancelCommand = _cancelCommand;
    }

    public IReadOnlyList<ExcelStudentPreviewRow> PreviewRows
    {
        get => _previewRows;
        private set
        {
            _previewRows = value;
            OnPropertyChanged();
            _importCommand.RaiseCanExecuteChanged();
        }
    }

    public IReadOnlyList<ImportErrorRow> ErrorRows
    {
        get => _errorRows;
        private set
        {
            _errorRows = value;
            OnPropertyChanged();
        }
    }

    public ICommand SelectFilesCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand CancelCommand { get; }

    public string SchoolYear
    {
        get => _schoolYear;
        set
        {
            _schoolYear = value;
            OnPropertyChanged();
        }
    }

    public string SelectedFilesText
    {
        get => _selectedFilesText;
        private set
        {
            _selectedFilesText = value;
            OnPropertyChanged();
        }
    }

    public string SummaryText
    {
        get => _summaryText;
        private set
        {
            _summaryText = value;
            OnPropertyChanged();
        }
    }

    public string OperationStatus
    {
        get => _operationStatus;
        private set
        {
            _operationStatus = value;
            OnPropertyChanged();
        }
    }

    public bool UpdateDuplicates
    {
        get => _updateDuplicates;
        set
        {
            _updateDuplicates = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SkipDuplicates));
        }
    }

    public bool SkipDuplicates
    {
        get => !UpdateDuplicates;
        set => UpdateDuplicates = !value;
    }

    public bool IsPreviewLoading
    {
        get => _isPreviewLoading;
        private set
        {
            _isPreviewLoading = value;
            OnPropertyChanged();
            RaiseBusyStateChanged();
        }
    }

    public bool IsImporting
    {
        get => _isImporting;
        private set
        {
            _isImporting = value;
            OnPropertyChanged();
            RaiseBusyStateChanged();
        }
    }

    public bool IsImportBusy => IsPreviewLoading || IsImporting;
    public bool IsBusy => IsImportBusy;

    public bool CanCancelOperation
    {
        get => _canCancelOperation;
        private set
        {
            _canCancelOperation = value;
            OnPropertyChanged();
            _cancelCommand.RaiseCanExecuteChanged();
        }
    }

    public double ProgressValue
    {
        get => _progressValue;
        private set
        {
            _progressValue = value;
            OnPropertyChanged();
        }
    }

    private async Task SelectFilesAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Excel file(s)",
            Filter = "Excel files (*.xls;*.xlsx;*.xlsm)|*.xls;*.xlsx;*.xlsm|All files (*.*)|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog() == true)
        {
            await LoadPreviewAsync(dialog.FileNames);
        }
    }

    internal async Task<ExcelImportPreviewResult?> LoadPreviewAsync(IReadOnlyList<string> filePaths)
    {
        if (!TryBeginOperation(isPreview: true, out var cancellationToken))
        {
            SummaryText = "Another import operation is already running.";
            return null;
        }

        PreviewRows = [];
        ErrorRows = [];
        SelectedFilesText = string.Join(", ", filePaths.Select(Path.GetFileName));
        SummaryText = "Reading and validating the selected Excel file(s)...";
        try
        {
            var preview = await ExcelImportService.PreviewFilesAsync(
                filePaths,
                SchoolYear,
                cancellationToken,
                CreateProgressReporter());
            cancellationToken.ThrowIfCancellationRequested();
            PreviewRows = preview.Rows;
            ErrorRows = preview.Errors;
            SummaryText =
                $"Preview ready: {PreviewRows.Count:N0} valid row(s), {ErrorRows.Count:N0} error(s). " +
                $"Existing students resolved in {preview.ExistingLrnQueries:N0} query(s). Review before importing.";
            return preview;
        }
        catch (OperationCanceledException)
        {
            SummaryText = "Preview canceled. No database changes were made.";
            OperationStatus = "Canceled.";
            return null;
        }
        catch (Exception ex)
        {
            SummaryText = $"Import preview failed: {ex.Message}";
            DiagnosticLogService.Error(nameof(ImportExcelViewModel), nameof(LoadPreviewAsync),
                "Excel preview failed.", null, ex);
            return null;
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task ImportRowsAsync()
    {
        if (PreviewRows.Count == 0)
        {
            SummaryText = "Please select Excel file(s) and review the preview before importing.";
            return;
        }

        if (string.IsNullOrWhiteSpace(SchoolYear))
        {
            SummaryText = "Please enter a school year before importing.";
            return;
        }

        if (UpdateDuplicates)
        {
            var duplicateAnswer = DialogService.ShowConfirmation(
                "Update Duplicate Records",
                "Changed duplicate LRNs will update existing student records. Unchanged records will not be rewritten.",
                "Continue only if this Excel file should replace matching student details already saved in the system.",
                "Update Records",
                "Cancel",
                DialogType.Warning);
            if (!duplicateAnswer.Confirmed)
            {
                SummaryText = "Import cancelled. Duplicate records were not updated.";
                return;
            }
        }

        var answer = DialogService.ShowConfirmation(
            "Confirm Excel Import",
            $"Import {PreviewRows.Count:N0} valid student record(s) for school year {SchoolYear.Trim()}?",
            "Import",
            "Cancel");
        if (!answer.Confirmed)
        {
            SummaryText = "Import cancelled.";
            return;
        }

        await SaveConfirmedRowsAsync();
    }

    internal async Task<ImportSaveResult?> SaveConfirmedRowsAsync()
    {
        if (!TryBeginOperation(isPreview: false, out var cancellationToken))
        {
            SummaryText = "Another import operation is already running.";
            return null;
        }

        SummaryText = "Preparing the confirmed import...";
        try
        {
            var duplicateAction = UpdateDuplicates ? DuplicateImportAction.Update : DuplicateImportAction.Skip;
            var result = await ExcelImportService.SavePreviewRowsAsync(
                PreviewRows,
                ErrorRows,
                SchoolYear.Trim(),
                duplicateAction,
                cancellationToken,
                CreateProgressReporter());
            try
            {
                SettingsService.SetSetting("DefaultSchoolYear", SchoolYear.Trim());
            }
            catch (Exception ex)
            {
                DiagnosticLogService.Warning(nameof(ImportExcelViewModel), nameof(SaveConfirmedRowsAsync),
                    "Import committed, but the default school-year setting could not be updated.", null, ex);
            }

            SummaryText = $"Import complete. {result.SummaryText}";
            var success = DialogService.ShowConfirmation(
                "Import Successful",
                $"{result.SuccessfulImports:N0} student record(s) were saved successfully.",
                $"Unchanged: {result.UnchangedRecords:N0}. You can now view these records in Student Records.",
                "View Student Records",
                "Close",
                DialogType.Success);
            if (success.Confirmed)
            {
                _navigateTo?.Invoke("students");
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            SummaryText = "Import canceled before database changes.";
            OperationStatus = "Canceled before commit.";
            return null;
        }
        catch (Exception ex)
        {
            SummaryText = $"Import failed and was rolled back: {ex.Message}";
            DiagnosticLogService.Error(nameof(ImportExcelViewModel), nameof(SaveConfirmedRowsAsync),
                "Confirmed Excel import failed.", null, ex);
            return null;
        }
        finally
        {
            EndOperation();
        }
    }

    private IProgress<ImportOperationProgress> CreateProgressReporter()
    {
        return new Progress<ImportOperationProgress>(update =>
        {
            OperationStatus = update.Message;
            ProgressValue = update.Percentage;
            CanCancelOperation = update.CanCancel;
        });
    }

    private bool TryBeginOperation(bool isPreview, out CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _operationGate, 1, 0) != 0)
        {
            cancellationToken = CancellationToken.None;
            return false;
        }

        _operationCancellation = new CancellationTokenSource();
        cancellationToken = _operationCancellation.Token;
        ProgressValue = 0;
        CanCancelOperation = true;
        IsPreviewLoading = isPreview;
        IsImporting = !isPreview;
        return true;
    }

    private void EndOperation()
    {
        var completedCancellation = _operationCancellation;
        _operationCancellation = null;
        IsPreviewLoading = false;
        IsImporting = false;
        CanCancelOperation = false;
        Interlocked.Exchange(ref _operationGate, 0);
        completedCancellation?.Dispose();
    }

    private void CancelOperation()
    {
        if (!CanCancelOperation)
        {
            return;
        }

        OperationStatus = "Canceling at a safe point...";
        _operationCancellation?.Cancel();
    }

    private void RaiseBusyStateChanged()
    {
        OnPropertyChanged(nameof(IsImportBusy));
        OnPropertyChanged(nameof(IsBusy));
        _selectFilesCommand.RaiseCanExecuteChanged();
        _importCommand.RaiseCanExecuteChanged();
        _cancelCommand.RaiseCanExecuteChanged();
    }

    private void HandleCommandException(Exception ex)
    {
        SummaryText = $"Import operation failed: {ex.Message}";
        DiagnosticLogService.Error(nameof(ImportExcelViewModel), nameof(HandleCommandException),
            "An asynchronous import command failed.", null, ex);
    }

    public void OnViewUnloaded()
    {
        if (CanCancelOperation)
        {
            _operationCancellation?.Cancel();
        }
    }
}
