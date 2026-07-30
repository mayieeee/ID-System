using System.Windows.Input;
using System.Diagnostics;
using System.IO;
using SchoolIdManagementSystem.Models;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class BackupRestoreViewModel : ViewModelBase
{
    private string _backupDestination = string.Empty;
    private string _restoreFilePath = string.Empty;
    private string _lastBackupDateText = "No backup recorded yet.";
    private int _backupReminderDays = 7;
    private string _reminderMessage = string.Empty;
    private string _statusMessage = "Create a ZIP backup of the database, photos, signatures, templates, and layout files.";

    public BackupRestoreViewModel()
    {
        BrowseBackupDestinationCommand = new RelayCommand(_ => BrowseBackupDestination());
        CreateBackupCommand = new RelayCommand(_ => CreateBackup());
        BrowseRestoreFileCommand = new RelayCommand(_ => BrowseRestoreFile());
        ValidateRestoreFileCommand = new RelayCommand(_ => ValidateRestoreFile());
        RestoreBackupCommand = new RelayCommand(_ => RestoreBackup());
        SaveReminderSettingCommand = new RelayCommand(_ => SaveReminderSetting());

        LoadSettings();
    }

    public ICommand BrowseBackupDestinationCommand { get; }
    public ICommand CreateBackupCommand { get; }
    public ICommand BrowseRestoreFileCommand { get; }
    public ICommand ValidateRestoreFileCommand { get; }
    public ICommand RestoreBackupCommand { get; }
    public ICommand SaveReminderSettingCommand { get; }

    public string BackupDestination
    {
        get => _backupDestination;
        set
        {
            _backupDestination = value;
            OnPropertyChanged();
        }
    }

    public string RestoreFilePath
    {
        get => _restoreFilePath;
        set
        {
            _restoreFilePath = value;
            OnPropertyChanged();
        }
    }

    public string LastBackupDateText
    {
        get => _lastBackupDateText;
        private set
        {
            _lastBackupDateText = value;
            OnPropertyChanged();
        }
    }

    public int BackupReminderDays
    {
        get => _backupReminderDays;
        set
        {
            _backupReminderDays = value <= 0 ? 1 : value;
            OnPropertyChanged();
        }
    }

    public string ReminderMessage
    {
        get => _reminderMessage;
        private set
        {
            _reminderMessage = value;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            _statusMessage = value;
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
            InitialDirectory = string.IsNullOrWhiteSpace(BackupDestination) ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : BackupDestination
        };

        if (dialog.ShowDialog() == true)
        {
            BackupDestination = dialog.FolderName;
            SettingsService.SetSetting(BackupService.BackupDestinationSettingKey, BackupDestination);
        }
    }

    private void CreateBackup()
    {
        var result = BackupService.CreateBackup(BackupDestination);
        StatusMessage = result.Message;
        if (result.Success)
        {
            RefreshBackupReminder();
            var answer = DialogService.ShowConfirmation(
                "Backup Created",
                "Backup ZIP created successfully.",
                $"The backup was saved to:{Environment.NewLine}{result.FilePath}",
                "Open Backup Folder",
                "Close",
                DialogType.Success);

            if (answer.Confirmed && !string.IsNullOrWhiteSpace(result.FilePath))
            {
                OpenFolder(Path.GetDirectoryName(result.FilePath));
            }
        }
        else
        {
            DialogService.ShowError("Backup Failed", "Backup could not be created.", result.Message);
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
            ValidateRestoreFile();
        }
    }

    private void ValidateRestoreFile()
    {
        var result = BackupService.ValidateBackup(RestoreFilePath);
        StatusMessage = result.Message;
    }

    private void RestoreBackup()
    {
        var validation = BackupService.ValidateBackup(RestoreFilePath);
        if (!validation.Success)
        {
            StatusMessage = validation.Message;
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Restore Backup",
            "Restore this backup?",
            "Restoring will replace the current local database, photos, signatures, templates, and layout files with the backup contents.",
            "Restore",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            StatusMessage = "Restore cancelled.";
            return;
        }

        var result = RestoreService.RestoreBackup(RestoreFilePath);
        StatusMessage = result.Message;
        RefreshBackupReminder();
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

    private static void OpenFolder(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = folderPath,
            UseShellExecute = true
        });
    }
}
