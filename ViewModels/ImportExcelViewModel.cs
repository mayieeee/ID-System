using System.Collections.ObjectModel;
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
    private string _schoolYear;
    private string _selectedFilesText = "No Excel file selected yet.";
    private string _summaryText = "Select one or more Excel files to preview records before saving.";
    private bool _updateDuplicates;
    private bool _isBusy;

    public ImportExcelViewModel(Action<string>? navigateTo = null)
    {
        _navigateTo = navigateTo;
        _schoolYear = SettingsService.GetSetting("DefaultSchoolYear") ?? "2025-2026";
        PreviewRows = new ObservableCollection<ExcelStudentPreviewRow>();
        ErrorRows = new ObservableCollection<ImportErrorRow>();
        SelectFilesCommand = new RelayCommand(_ => SelectFiles(), _ => !IsBusy);
        ImportCommand = new RelayCommand(_ => ImportRows(), _ => !IsBusy);
    }

    public ObservableCollection<ExcelStudentPreviewRow> PreviewRows { get; }

    public ObservableCollection<ImportErrorRow> ErrorRows { get; }

    public ICommand SelectFilesCommand { get; }

    public ICommand ImportCommand { get; }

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
        set
        {
            UpdateDuplicates = !value;
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            _isBusy = value;
            OnPropertyChanged();
        }
    }

    private void SelectFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Excel file(s)",
            Filter = "Excel files (*.xls;*.xlsx;*.xlsm)|*.xls;*.xlsx;*.xlsm|All files (*.*)|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        try
        {
            PreviewRows.Clear();
            ErrorRows.Clear();

            var preview = ExcelImportService.PreviewFiles(dialog.FileNames);
            foreach (var row in preview.Rows)
            {
                PreviewRows.Add(row);
            }

            foreach (var error in preview.Errors)
            {
                ErrorRows.Add(error);
            }

            SelectedFilesText = string.Join(", ", dialog.FileNames.Select(Path.GetFileName));
            SummaryText = $"Preview ready: {PreviewRows.Count:N0} valid row(s), {ErrorRows.Count:N0} error(s). Review before importing.";
        }
        catch (Exception ex)
        {
            SummaryText = $"Import preview failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ImportRows()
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
                "Duplicate LRNs will update existing student records.",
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

        IsBusy = true;
        try
        {
            var duplicateAction = UpdateDuplicates ? DuplicateImportAction.Update : DuplicateImportAction.Skip;
            var result = ExcelImportService.SavePreviewRows(PreviewRows, ErrorRows, SchoolYear.Trim(), duplicateAction);
            SettingsService.SetSetting("DefaultSchoolYear", SchoolYear.Trim());
            SummaryText = $"Import complete. {result.SummaryText}";
            var success = DialogService.ShowConfirmation(
                "Import Successful",
                $"{result.SuccessfulImports:N0} student record(s) were imported successfully.",
                "You can now view these records in Student Records.",
                "View Student Records",
                "Close",
                DialogType.Success);

            if (success.Confirmed)
            {
                _navigateTo?.Invoke("students");
            }
        }
        catch (Exception ex)
        {
            SummaryText = $"Import failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
