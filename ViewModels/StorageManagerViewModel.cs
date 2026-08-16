using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class StorageManagerViewModel : ViewModelBase
{
    private StorageLocationInfo? _selectedLocation;
    private BackupFileInfo? _selectedBackup;
    private string? _selectedSchoolYear;
    private SchoolYearPurgeSummary? _purgeSummary;
    private int _deleteBackupsOlderThanDays = 90;
    private string _statusMessage = "Storage Manager helps you view local data folders, storage usage, backups, and safe cleanup options.";
    private bool _isBusy;
    private string _lastScannedText = "Not scanned yet.";
    private string _totalUsedText = "0 B";
    private string _backupReminderStatus = "Checking backup status...";
    private string _backupFolder = string.Empty;

    public StorageManagerViewModel()
    {
        StorageLocations = new ObservableCollection<StorageLocationInfo>();
        BackupFiles = new ObservableCollection<BackupFileInfo>();
        SchoolYears = new ObservableCollection<string>();

        RefreshCommand = new RelayCommand(async _ => await RefreshAsync());
        OpenDataFolderCommand = new RelayCommand(_ => OpenFolder(DatabaseService.DatabaseDirectory));
        OpenPhotosFolderCommand = new RelayCommand(_ => OpenFolder(System.IO.Path.Combine(AppStorageService.StorageDirectory, "Photos")));
        OpenTemplatesFolderCommand = new RelayCommand(_ => OpenFolder(AppStorageService.TemplateDirectory));
        OpenBackupsFolderCommand = new RelayCommand(_ => OpenFolder(BackupService.GetDefaultBackupDestination()));
        ChooseBackupFolderCommand = new RelayCommand(async _ => await ChooseBackupFolderAsync());
        CopyDatabasePathCommand = new RelayCommand(_ => CopyDatabasePath());
        CopySystemInfoCommand = new RelayCommand(_ => CopySystemInfo());
        EmptyDeletedPhotosCommand = new RelayCommand(async _ => await EmptyDeletedPhotosAsync());
        ClearPreviewCacheCommand = new RelayCommand(async _ => await ClearPreviewCacheAsync());
        DeleteSelectedBackupCommand = new RelayCommand(async _ => await DeleteSelectedBackupAsync());
        DeleteOldBackupsCommand = new RelayCommand(async _ => await DeleteOldBackupsAsync());
        CreateBackupFirstCommand = new RelayCommand(async _ => await CreateBackupFirstAsync());
        PurgeSchoolYearCommand = new RelayCommand(async _ => await PurgeSchoolYearAsync());

        _ = RefreshAsync();
    }

    public ObservableCollection<StorageLocationInfo> StorageLocations { get; }
    public ObservableCollection<BackupFileInfo> BackupFiles { get; }
    public ObservableCollection<string> SchoolYears { get; }

    public ICommand RefreshCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand OpenPhotosFolderCommand { get; }
    public ICommand OpenTemplatesFolderCommand { get; }
    public ICommand OpenBackupsFolderCommand { get; }
    public ICommand ChooseBackupFolderCommand { get; }
    public ICommand CopyDatabasePathCommand { get; }
    public ICommand CopySystemInfoCommand { get; }
    public ICommand EmptyDeletedPhotosCommand { get; }
    public ICommand ClearPreviewCacheCommand { get; }
    public ICommand DeleteSelectedBackupCommand { get; }
    public ICommand DeleteOldBackupsCommand { get; }
    public ICommand CreateBackupFirstCommand { get; }
    public ICommand PurgeSchoolYearCommand { get; }

    public StorageLocationInfo? SelectedLocation { get => _selectedLocation; set { _selectedLocation = value; OnPropertyChanged(); } }
    public BackupFileInfo? SelectedBackup { get => _selectedBackup; set { _selectedBackup = value; OnPropertyChanged(); } }
    public string DatabasePath => DatabaseService.DatabasePath;
    public string DataFolderPath => DatabaseService.DatabaseDirectory;
    public string BackupFolder { get => _backupFolder; private set { _backupFolder = value; OnPropertyChanged(); } }
    public string BuildType =>
#if DEBUG
        "Debug";
#else
        "Release";
#endif
    public string TotalUsedText { get => _totalUsedText; private set { _totalUsedText = value; OnPropertyChanged(); } }
    public string LastScannedText { get => _lastScannedText; private set { _lastScannedText = value; OnPropertyChanged(); } }
    public string BackupReminderStatus { get => _backupReminderStatus; private set { _backupReminderStatus = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public bool IsBusy { get => _isBusy; private set { _isBusy = value; OnPropertyChanged(); } }
    public int DeleteBackupsOlderThanDays { get => _deleteBackupsOlderThanDays; set { _deleteBackupsOlderThanDays = Math.Max(1, value); OnPropertyChanged(); } }

    public string? SelectedSchoolYear
    {
        get => _selectedSchoolYear;
        set
        {
            _selectedSchoolYear = value;
            OnPropertyChanged();
            _ = LoadPurgeSummaryAsync();
        }
    }

    public SchoolYearPurgeSummary? PurgeSummary
    {
        get => _purgeSummary;
        private set
        {
            _purgeSummary = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasPurgeSummary));
        }
    }

    public bool HasPurgeSummary => PurgeSummary is not null;

    public async Task RefreshAsync()
    {
        IsBusy = true;
        StatusMessage = "Scanning storage folders...";
        try
        {
            var locationsTask = StorageManagerService.GetStorageLocationsAsync();
            var backupsTask = StorageManagerService.GetBackupFilesAsync();
            var schoolYearsTask = StorageManagerService.GetSchoolYearsAsync();

            var locations = await locationsTask;
            var backups = await backupsTask;
            var schoolYears = await schoolYearsTask;

            StorageLocations.Clear();
            foreach (var location in locations)
            {
                StorageLocations.Add(location);
            }

            BackupFiles.Clear();
            foreach (var backup in backups)
            {
                BackupFiles.Add(backup);
            }

            SchoolYears.Clear();
            foreach (var year in schoolYears)
            {
                SchoolYears.Add(year);
            }

            TotalUsedText = StorageSizeFormatter.Format(locations.Sum(location => location.SizeBytes));
            LastScannedText = $"Last scanned: {DateTime.Now:yyyy-MM-dd hh:mm tt}";
            BackupReminderStatus = StorageManagerService.HasRecentBackup()
                ? "Recent backup found."
                : "No recent backup found. Create a backup before cleanup or purge.";
            BackupFolder = BackupService.GetDefaultBackupDestination();
            StatusMessage = "Storage information refreshed.";
            await LoadPurgeSummaryAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = "Something went wrong while scanning storage.";
            DialogService.ShowError("Storage Manager", StatusMessage, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadPurgeSummaryAsync()
    {
        PurgeSummary = await StorageManagerService.GetPurgeSummaryAsync(SelectedSchoolYear);
    }

    private static void OpenFolder(string path)
    {
        try
        {
            StorageManagerService.OpenFolder(path);
        }
        catch (Exception ex)
        {
            DialogService.ShowError("Open Folder", "The folder could not be opened.", ex.Message);
        }
    }

    private void CopyDatabasePath()
    {
        Clipboard.SetText(DatabasePath);
        StatusMessage = "Database path copied.";
    }

    private async Task ChooseBackupFolderAsync()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose backup folder",
            InitialDirectory = string.IsNullOrWhiteSpace(BackupFolder)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : BackupFolder
        };

        if (dialog.ShowDialog() != true)
        {
            StatusMessage = "Choose backup folder cancelled.";
            return;
        }

        SettingsService.SetSetting(BackupService.BackupDestinationSettingKey, dialog.FolderName);
        BackupFolder = dialog.FolderName;
        StatusMessage = "Backup folder saved.";
        await RefreshAsync();
    }

    private void CopySystemInfo()
    {
        var defaultTemplate = TemplateService.GetDefaultTemplate()?.TemplateName ?? "No default template";
        var defaultPrinter = SettingsService.GetSetting("DefaultPrinter") ?? "No default printer";
        Clipboard.SetText($"""
            School ID Management and Printing System
            Version: 1.1
            Build Type: {BuildType}
            Database: {DatabasePath}
            Data Folder: {DataFolderPath}
            Default Template: {defaultTemplate}
            Default Printer: {defaultPrinter}
            Backup Status: {BackupReminderStatus}
            """);
        StatusMessage = "System information copied.";
    }

    private async Task EmptyDeletedPhotosAsync()
    {
        var answer = DialogService.ShowConfirmation(
            "Empty Deleted Photos",
            "Permanently delete deleted-photo files?",
            "These files were removed from student records earlier. This action cannot be undone unless you have a backup.",
            "Empty Folder",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            StatusMessage = "Empty deleted photos cancelled.";
            return;
        }

        var deleted = await StorageManagerService.EmptyDeletedPhotosAsync();
        StatusMessage = $"Deleted photos folder emptied. {deleted:N0} file(s) removed.";
        await RefreshAsync();
    }

    private async Task ClearPreviewCacheAsync()
    {
        var answer = DialogService.ShowConfirmation(
            "Clear Preview Cache",
            "Clear preview photos?",
            "This will not delete original or processed photos. The system can recreate preview images when needed.",
            "Clear Cache",
            "Cancel");

        if (!answer.Confirmed)
        {
            StatusMessage = "Clear preview cache cancelled.";
            return;
        }

        var deleted = await StorageManagerService.ClearPreviewCacheAsync();
        StatusMessage = $"Preview cache cleared. {deleted:N0} file(s) removed.";
        await RefreshAsync();
    }

    private async Task DeleteSelectedBackupAsync()
    {
        if (SelectedBackup is null)
        {
            StatusMessage = "Select a backup ZIP first.";
            return;
        }

        var warning = BackupFiles.Count <= 1
            ? "This appears to be the only backup in the selected backup folder. Consider creating another backup first."
            : "Only the selected ZIP file will be deleted.";

        var answer = DialogService.ShowConfirmation(
            "Delete Backup",
            $"Delete {SelectedBackup.FileName}?",
            warning,
            "Delete Backup",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            StatusMessage = "Delete backup cancelled.";
            return;
        }

        var deleted = await StorageManagerService.DeleteBackupAsync(SelectedBackup);
        StatusMessage = deleted ? "Selected backup deleted." : "The selected backup could not be deleted.";
        await RefreshAsync();
    }

    private async Task DeleteOldBackupsAsync()
    {
        var answer = DialogService.ShowConfirmation(
            "Delete Old Backups",
            $"Delete backup ZIP files older than {DeleteBackupsOlderThanDays} days?",
            "This will only delete ZIP files in the configured backup folder. Keep at least one recent backup before cleanup.",
            "Delete Old Backups",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            StatusMessage = "Delete old backups cancelled.";
            return;
        }

        var deleted = await StorageManagerService.DeleteBackupsOlderThanAsync(DeleteBackupsOlderThanDays);
        StatusMessage = $"{deleted:N0} old backup file(s) deleted.";
        await RefreshAsync();
    }

    private async Task CreateBackupFirstAsync()
    {
        IsBusy = true;
        StatusMessage = "Creating backup before purge...";
        try
        {
            var result = await Task.Run(() => BackupService.CreateBackup(BackupService.GetDefaultBackupDestination()));
            StatusMessage = result.Message;
            if (result.Success)
            {
                DialogService.ShowSuccess("Backup Created", "Backup created successfully.", result.FilePath ?? string.Empty);
            }
            else
            {
                DialogService.ShowWarning("Backup", result.Message);
            }
        }
        finally
        {
            IsBusy = false;
            await RefreshAsync();
        }
    }

    private async Task PurgeSchoolYearAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SelectedSchoolYear))
        {
            StatusMessage = "Select a school year before purging.";
            DialogService.ShowWarning("Purge School Year", StatusMessage);
            return;
        }

        if (PurgeSummary is null || !string.Equals(PurgeSummary.SchoolYear, SelectedSchoolYear, StringComparison.OrdinalIgnoreCase))
        {
            PurgeSummary = await StorageManagerService.GetPurgeSummaryAsync(SelectedSchoolYear);
        }

        if (PurgeSummary is null)
        {
            StatusMessage = "The purge summary could not be prepared.";
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Purge School Year",
            $"Purge all records for {SelectedSchoolYear}?",
            $"Students: {PurgeSummary.StudentCount:N0}\n" +
            $"Original photos: {PurgeSummary.OriginalPhotoCount:N0}\n" +
            $"Processed photos: {PurgeSummary.ProcessedPhotoCount:N0}\n" +
            $"Preview photos: {PurgeSummary.PreviewPhotoCount:N0}\n" +
            $"Signatures: {PurgeSummary.SignatureCount:N0}\n" +
            $"Other managed files: {PurgeSummary.OtherManagedFileCount:N0}\n\n" +
            "The system must create and verify a safety backup before any linked file or student record is changed.",
            "Purge",
            "Cancel",
            DialogType.Danger);

        if (!answer.Confirmed)
        {
            StatusMessage = "Purge school year cancelled.";
            return;
        }

        IsBusy = true;
        try
        {
            StatusMessage = "Creating and verifying the mandatory safety backup...";
            var result = await StorageManagerService.PurgeSchoolYearAsync(SelectedSchoolYear);
            if (!result.Success)
            {
                StatusMessage = result.Message;
                DialogService.ShowError(
                    "Purge School Year",
                    result.Message,
                    $"Errors: {result.Errors:N0}\nSafety backup: {result.SafetyBackupPath ?? "Not created"}\nRecovery manifest: {result.RecoveryManifestPath ?? "Not required"}");
                return;
            }

            StatusMessage = $"Purged {result.StudentsRemoved:N0} student record(s). Moved {result.FilesMoved:N0} file(s); skipped {result.FilesSkipped:N0}; errors {result.Errors:N0}.";
            DialogService.ShowSuccess(
                "School Year Purged",
                StatusMessage,
                $"Safety backup: {result.SafetyBackupPath}\nRecovery manifest: {result.RecoveryManifestPath}");
            SelectedSchoolYear = null;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = "Something went wrong while purging the selected school year.";
            DialogService.ShowError("Purge School Year", StatusMessage, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
