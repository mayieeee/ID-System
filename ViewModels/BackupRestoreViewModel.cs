using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class BackupRestoreViewModel : ViewModelBase
{
    private readonly RelayCommand _browseBackupDestinationCommand;
    private readonly AsyncRelayCommand _createBackupCommand;
    private readonly RelayCommand _browseRestoreFileCommand;
    private readonly AsyncRelayCommand _validateRestoreFileCommand;
    private readonly AsyncRelayCommand _restoreBackupCommand;
    private readonly RelayCommand _saveReminderSettingCommand;
    private readonly RelayCommand _cancelOperationCommand;
    private string _backupDestination = string.Empty;
    private string _restoreFilePath = string.Empty;
    private string _lastBackupDateText = "No backup recorded yet.";
    private int _backupReminderDays = 7;
    private string _reminderMessage = string.Empty;
    private string _statusMessage = "Create a ZIP backup of the database, photos, signatures, templates, and layout files.";
    private string _currentOperation = string.Empty;
    private string _operationStatusText = string.Empty;
    private double _operationProgress;
    private bool _isAdministrativeOperationBusy;
    private bool _canCancelOperation;
    private bool _isProtectedRestoreCommit;
    private int _operationGate;
    private CancellationTokenSource? _operationCancellation;

    public BackupRestoreViewModel()
    {
        _browseBackupDestinationCommand = new RelayCommand(_ => BrowseBackupDestination(), _ => !IsAdministrativeOperationBusy);
        _createBackupCommand = new AsyncRelayCommand(_ => CreateBackupAsync(), _ => !IsAdministrativeOperationBusy, HandleCommandException);
        _browseRestoreFileCommand = new RelayCommand(_ => BrowseRestoreFile(), _ => !IsAdministrativeOperationBusy);
        _validateRestoreFileCommand = new AsyncRelayCommand(_ => ValidateRestoreFileAsync(), _ => !IsAdministrativeOperationBusy, HandleCommandException);
        _restoreBackupCommand = new AsyncRelayCommand(_ => RestoreBackupAsync(), _ => !IsAdministrativeOperationBusy, HandleCommandException);
        _saveReminderSettingCommand = new RelayCommand(_ => SaveReminderSetting(), _ => !IsAdministrativeOperationBusy);
        _cancelOperationCommand = new RelayCommand(_ => CancelOperation(), _ => IsAdministrativeOperationBusy && CanCancelOperation);
        BrowseBackupDestinationCommand = _browseBackupDestinationCommand;
        CreateBackupCommand = _createBackupCommand;
        BrowseRestoreFileCommand = _browseRestoreFileCommand;
        ValidateRestoreFileCommand = _validateRestoreFileCommand;
        RestoreBackupCommand = _restoreBackupCommand;
        SaveReminderSettingCommand = _saveReminderSettingCommand;
        CancelOperationCommand = _cancelOperationCommand;
        LoadSettings();
    }

    public ICommand BrowseBackupDestinationCommand { get; }
    public ICommand CreateBackupCommand { get; }
    public ICommand BrowseRestoreFileCommand { get; }
    public ICommand ValidateRestoreFileCommand { get; }
    public ICommand RestoreBackupCommand { get; }
    public ICommand SaveReminderSettingCommand { get; }
    public ICommand CancelOperationCommand { get; }

    public string BackupDestination { get => _backupDestination; set { _backupDestination = value; OnPropertyChanged(); } }
    public string RestoreFilePath { get => _restoreFilePath; set { _restoreFilePath = value; OnPropertyChanged(); } }
    public string LastBackupDateText { get => _lastBackupDateText; private set { _lastBackupDateText = value; OnPropertyChanged(); } }
    public int BackupReminderDays { get => _backupReminderDays; set { _backupReminderDays = value <= 0 ? 1 : value; OnPropertyChanged(); } }
    public string ReminderMessage { get => _reminderMessage; private set { _reminderMessage = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public string CurrentOperation { get => _currentOperation; private set { _currentOperation = value; OnPropertyChanged(); } }
    public string OperationStatusText { get => _operationStatusText; private set { _operationStatusText = value; OnPropertyChanged(); } }
    public double OperationProgress { get => _operationProgress; private set { _operationProgress = value; OnPropertyChanged(); } }

    public bool IsAdministrativeOperationBusy
    {
        get => _isAdministrativeOperationBusy;
        private set
        {
            _isAdministrativeOperationBusy = value;
            OnPropertyChanged();
            RaiseCommandStates();
        }
    }

    public bool CanCancelOperation
    {
        get => _canCancelOperation;
        private set
        {
            _canCancelOperation = value;
            OnPropertyChanged();
            _cancelOperationCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsProtectedRestoreCommit
    {
        get => _isProtectedRestoreCommit;
        private set
        {
            _isProtectedRestoreCommit = value;
            OnPropertyChanged();
        }
    }

    private void LoadSettings()
    {
        BackupDestination = BackupService.GetDefaultBackupDestination();
        BackupReminderDays = BackupService.GetReminderDays();
        RefreshBackupReminder();
    }

    private void BrowseBackupDestination()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose backup destination folder",
            InitialDirectory = string.IsNullOrWhiteSpace(BackupDestination)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : BackupDestination
        };
        if (dialog.ShowDialog() == true)
        {
            BackupDestination = dialog.FolderName;
            SettingsService.SetSetting(BackupService.BackupDestinationSettingKey, BackupDestination);
        }
    }

    private async Task CreateBackupAsync()
    {
        if (!TryBeginOperation("Creating backup", out var token))
        {
            return;
        }

        try
        {
            var result = await BackupService.CreateBackupAsync(BackupDestination, token, CreateProgressReporter());
            StatusMessage = result.Message;
            if (result.Success)
            {
                RefreshBackupReminder();
                var answer = DialogService.ShowConfirmation(
                    "Backup Created", "Backup ZIP created and validated successfully.",
                    $"The backup was saved to:{Environment.NewLine}{result.FilePath}",
                    "Open Backup Folder", "Close", DialogType.Success);
                if (answer.Confirmed && !string.IsNullOrWhiteSpace(result.FilePath))
                {
                    OpenFolder(Path.GetDirectoryName(result.FilePath));
                }
            }
            else if (!result.Canceled)
            {
                DialogService.ShowError("Backup Failed", "Backup could not be created.", result.Message);
            }
        }
        finally
        {
            EndOperation();
        }
    }

    private void BrowseRestoreFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select School ID backup ZIP",
            Filter = "ZIP backup files (*.zip)|*.zip"
        };
        if (dialog.ShowDialog() == true)
        {
            RestoreFilePath = dialog.FileName;
            _validateRestoreFileCommand.Execute(null);
        }
    }

    private async Task<BackupOperationResult?> ValidateRestoreFileAsync()
    {
        if (!TryBeginOperation("Validating backup", out var token))
        {
            return null;
        }

        try
        {
            var result = await BackupService.ValidateBackupAsync(RestoreFilePath, token, CreateProgressReporter());
            StatusMessage = result.Message;
            return result;
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task RestoreBackupAsync()
    {
        if (!TryBeginOperation("Preparing restore", out var token))
        {
            return;
        }

        try
        {
            var validation = await BackupService.ValidateBackupAsync(RestoreFilePath, token, CreateProgressReporter());
            if (!validation.Success)
            {
                StatusMessage = validation.Message;
                return;
            }

            var answer = DialogService.ShowConfirmation(
                "Restore Backup", "Restore this validated backup?",
                "A verified safety backup will be created first. After live replacement starts, restore cannot be canceled and the application must remain open.",
                "Restore", "Cancel", DialogType.Warning);
            if (!answer.Confirmed)
            {
                StatusMessage = "Restore cancelled before any application data was changed.";
                return;
            }

            CurrentOperation = "Restoring backup";
            var result = await RestoreService.RestoreBackupAsync(RestoreFilePath, token, CreateProgressReporter());
            StatusMessage = result.Message;
            RefreshBackupReminder();
            if (result.Outcome == RestoreOutcome.RestoreFailedRollbackFailed)
            {
                DialogService.ShowError("Serious Restore Failure", "Restore and rollback both encountered problems.", result.Message);
            }
            else if (result.Outcome == RestoreOutcome.RestoreFailedRollbackSucceeded)
            {
                DialogService.ShowError("Restore Rolled Back", "Restore failed, but previous data was restored.", result.Message);
            }
            else if (result.Success)
            {
                DialogService.ShowConfirmation("Restore Complete", "Backup restored and verified successfully.",
                    "Restart the application if an open page still shows old information.", "Close", "Close", DialogType.Success);
            }
        }
        finally
        {
            EndOperation();
        }
    }

    private IProgress<AdministrativeOperationProgress> CreateProgressReporter()
    {
        return new Progress<AdministrativeOperationProgress>(update =>
        {
            OperationStatusText = update.Message;
            OperationProgress = update.Percentage;
            CanCancelOperation = update.CanCancel;
            IsProtectedRestoreCommit = update.IsProtectedCommit;
        });
    }

    private bool TryBeginOperation(string operation, out CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref _operationGate, 1, 0) != 0)
        {
            StatusMessage = "Another backup or restore operation is already running.";
            cancellationToken = CancellationToken.None;
            return false;
        }

        _operationCancellation = new CancellationTokenSource();
        cancellationToken = _operationCancellation.Token;
        CurrentOperation = operation;
        OperationStatusText = operation + "...";
        OperationProgress = 0;
        CanCancelOperation = true;
        IsProtectedRestoreCommit = false;
        IsAdministrativeOperationBusy = true;
        return true;
    }

    private void EndOperation()
    {
        var cancellation = _operationCancellation;
        _operationCancellation = null;
        IsAdministrativeOperationBusy = false;
        CanCancelOperation = false;
        IsProtectedRestoreCommit = false;
        CurrentOperation = string.Empty;
        Interlocked.Exchange(ref _operationGate, 0);
        cancellation?.Dispose();
    }

    private void CancelOperation()
    {
        if (!CanCancelOperation || IsProtectedRestoreCommit)
        {
            return;
        }

        OperationStatusText = "Canceling at a safe boundary...";
        _operationCancellation?.Cancel();
    }

    private void SaveReminderSetting()
    {
        SettingsService.SetSetting(BackupService.BackupReminderDaysSettingKey, BackupReminderDays.ToString());
        RefreshBackupReminder();
        StatusMessage = "Backup reminder setting saved.";
    }

    private void RefreshBackupReminder()
    {
        var lastBackup = SettingsService.GetSetting(BackupService.LastBackupDateSettingKey);
        if (!DateTime.TryParse(lastBackup, out var lastBackupDate))
        {
            LastBackupDateText = "No backup recorded yet.";
            ReminderMessage = "Reminder: create a backup soon so your records and photos are protected.";
            return;
        }

        LastBackupDateText = lastBackupDate.ToLocalTime().ToString("yyyy-MM-dd hh:mm tt");
        var daysSinceBackup = (DateTime.UtcNow - lastBackupDate.ToUniversalTime()).TotalDays;
        ReminderMessage = daysSinceBackup >= BackupReminderDays
            ? $"Reminder: it has been {Math.Floor(daysSinceBackup)} day(s) since the last backup."
            : "Backup status looks good.";
    }

    private void RaiseCommandStates()
    {
        _browseBackupDestinationCommand.RaiseCanExecuteChanged();
        _createBackupCommand.RaiseCanExecuteChanged();
        _browseRestoreFileCommand.RaiseCanExecuteChanged();
        _validateRestoreFileCommand.RaiseCanExecuteChanged();
        _restoreBackupCommand.RaiseCanExecuteChanged();
        _saveReminderSettingCommand.RaiseCanExecuteChanged();
        _cancelOperationCommand.RaiseCanExecuteChanged();
    }

    private void HandleCommandException(Exception ex)
    {
        StatusMessage = $"Administrative operation failed: {ex.Message}";
        DiagnosticLogService.Error(nameof(BackupRestoreViewModel), nameof(HandleCommandException),
            "Backup or restore command failed.", null, ex);
        EndOperation();
    }

    public void OnViewUnloaded()
    {
        if (CanCancelOperation && !IsProtectedRestoreCommit)
        {
            _operationCancellation?.Cancel();
        }
    }

    private static void OpenFolder(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return;
        }

        Process.Start(new ProcessStartInfo { FileName = folderPath, UseShellExecute = true });
    }
}
