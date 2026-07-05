using System.Collections.ObjectModel;
using System.Windows.Input;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class DashboardViewModel : ViewModelBase
{
    private readonly Action<string> _navigate;
    private string _backupReminderMessage = string.Empty;

    public DashboardViewModel(Action<string> navigate)
    {
        _navigate = navigate;
        OpenModuleCommand = new RelayCommand(parameter => OpenModule(parameter as string));

        ModuleCards = new ObservableCollection<DashboardModule>
        {
            new("import", "Import Excel", "Load student records into the local database.", "\uE8A5"),
            new("students", "Student Records", "Browse school years, sections, and student details.", "\uE716"),
            new("photos", "Photo Management", "Auto match photos by LRN or capture webcam photos.", "\uE722"),
            new("printing", "ID Preview and Printing", "Preview templates and prepare direct printing.", "\uE749"),
            new("backup", "Backup and Restore", "Protect and restore local system data.", "\uE777"),
            new("settings", "Settings", "Manage system preferences and passcode.", "\uE713")
        };

        SummaryCards = new ObservableCollection<DashboardMetric>();
        LoadSummary();
    }

    public ObservableCollection<DashboardModule> ModuleCards { get; }

    public ObservableCollection<DashboardMetric> SummaryCards { get; }

    public ICommand OpenModuleCommand { get; }

    public string BackupReminderMessage
    {
        get => _backupReminderMessage;
        private set
        {
            _backupReminderMessage = value;
            OnPropertyChanged();
        }
    }

    private void OpenModule(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            _navigate(key);
        }
    }

    private void LoadSummary()
    {
        var summary = DashboardService.GetSummary();

        SummaryCards.Clear();
        SummaryCards.Add(new DashboardMetric("Total Students", summary.TotalStudents.ToString("N0"), "Active student records"));
        SummaryCards.Add(new DashboardMetric("Photos Needing Review", summary.PhotosNeedingReview.ToString("N0"), "Photo records marked for review"));
        SummaryCards.Add(new DashboardMetric("Printed IDs", summary.PrintedIds.ToString("N0"), "Logged ID print records"));
        SummaryCards.Add(new DashboardMetric("Recent Imports", summary.RecentImports.ToString("N0"), "Import log entries"));
        LoadBackupReminder();
    }

    private void LoadBackupReminder()
    {
        var lastBackup = SettingsService.GetSetting(BackupService.LastBackupDateSettingKey);
        var reminderDays = BackupService.GetReminderDays();
        if (!DateTime.TryParse(lastBackup, out var lastBackupDate))
        {
            BackupReminderMessage = "Backup reminder: no backup has been recorded yet.";
            return;
        }

        var daysSinceBackup = (DateTime.UtcNow - lastBackupDate.ToUniversalTime()).TotalDays;
        BackupReminderMessage = daysSinceBackup >= reminderDays
            ? $"Backup reminder: it has been {Math.Floor(daysSinceBackup)} day(s) since the last backup."
            : $"Last backup: {lastBackupDate.ToLocalTime():yyyy-MM-dd hh:mm tt}.";
    }
}
