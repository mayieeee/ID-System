using System.Collections.ObjectModel;
using System.Windows.Input;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class DashboardViewModel : ViewModelBase
{
    private readonly Action<string> _navigate;
    private readonly Func<DashboardSnapshot> _loadDashboard;
    private string _currentSchoolYear = "Not configured";
    private string _backupReminderMessage = string.Empty;
    private string _loadErrorMessage = string.Empty;
    private bool _hasConfiguredSchoolYear;
    private bool _hasLoadError;
    private bool _isBackupDue;
    private bool _hasNoStudents;

    public DashboardViewModel(Action<string> navigate)
        : this(navigate, DashboardService.GetDashboard)
    {
    }

    internal DashboardViewModel(Action<string> navigate, Func<DashboardSnapshot> loadDashboard)
    {
        _navigate = navigate;
        _loadDashboard = loadDashboard;
        OpenModuleCommand = new RelayCommand(parameter => OpenModule(parameter as string));
        OpenRecentSectionCommand = new RelayCommand(parameter => OpenRecentSection(parameter as SectionFolder));
        RefreshCommand = new RelayCommand(_ => Load());

        ModuleCards = new ObservableCollection<DashboardModule>
        {
            new("import", "Import Students", "Preview and add student records from Excel.", "\uE8A5"),
            new("students", "Student Records", "Browse school years, sections, and student details.", "\uE716"),
            new("photos", "Manage Photos", "Match, crop, capture, and review student photos.", "\uE722"),
            new("printing", "Print IDs", "Select students and prepare the ID print preview.", "\uE749")
        };

        SummaryCards = new ObservableCollection<DashboardMetric>();
        RecentSections = new ObservableCollection<SectionFolder>();
        RecentActivities = new ObservableCollection<DashboardActivity>();
        Load();
    }

    public ObservableCollection<DashboardModule> ModuleCards { get; }
    public ObservableCollection<DashboardMetric> SummaryCards { get; }
    public ObservableCollection<SectionFolder> RecentSections { get; }
    public ObservableCollection<DashboardActivity> RecentActivities { get; }

    public ICommand OpenModuleCommand { get; }
    public ICommand OpenRecentSectionCommand { get; }
    public ICommand RefreshCommand { get; }

    public string CurrentSchoolYear
    {
        get => _currentSchoolYear;
        private set
        {
            _currentSchoolYear = value;
            OnPropertyChanged();
        }
    }

    public string BackupReminderMessage
    {
        get => _backupReminderMessage;
        private set
        {
            _backupReminderMessage = value;
            OnPropertyChanged();
        }
    }

    public string LoadErrorMessage
    {
        get => _loadErrorMessage;
        private set
        {
            _loadErrorMessage = value;
            OnPropertyChanged();
        }
    }

    public bool HasConfiguredSchoolYear
    {
        get => _hasConfiguredSchoolYear;
        private set
        {
            _hasConfiguredSchoolYear = value;
            OnPropertyChanged();
        }
    }

    public bool HasLoadError
    {
        get => _hasLoadError;
        private set
        {
            _hasLoadError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDashboardData));
        }
    }

    public bool HasDashboardData => !HasLoadError;

    public bool IsBackupDue
    {
        get => _isBackupDue;
        private set
        {
            _isBackupDue = value;
            OnPropertyChanged();
        }
    }

    public bool HasNoStudents
    {
        get => _hasNoStudents;
        private set
        {
            _hasNoStudents = value;
            OnPropertyChanged();
        }
    }

    public bool HasRecentSections => RecentSections.Count > 0;
    public bool HasRecentActivities => RecentActivities.Count > 0;

    private void OpenModule(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            _navigate(key);
        }
    }

    private void OpenRecentSection(SectionFolder? section)
    {
        if (section is not null)
        {
            NavigationContextService.SaveStudentRecordsNavigation(new StudentRecordsNavigationContext
            {
                SchoolYear = section.SchoolYear,
                YearLevel = section.YearLevel,
                SectionName = section.SectionName
            });
            _navigate("students");
        }
    }

    private void Load()
    {
        try
        {
            var snapshot = _loadDashboard();
            HasLoadError = false;
            LoadErrorMessage = string.Empty;
            HasConfiguredSchoolYear = !string.IsNullOrWhiteSpace(snapshot.SchoolYear);
            CurrentSchoolYear = HasConfiguredSchoolYear ? snapshot.SchoolYear! : "Not configured";
            BackupReminderMessage = snapshot.BackupStatusMessage;
            IsBackupDue = snapshot.IsBackupDue;
            HasNoStudents = snapshot.Summary.TotalStudents == 0;

            SummaryCards.Clear();
            SummaryCards.Add(new DashboardMetric(
                "Total Students",
                snapshot.Summary.TotalStudents.ToString("N0"),
                "Active records in this school year",
                "Info"));
            SummaryCards.Add(new DashboardMetric(
                "With Photos",
                snapshot.Summary.StudentsWithPhotos.ToString("N0"),
                "Photo status is available",
                "Success"));
            SummaryCards.Add(new DashboardMetric(
                "Missing Photos",
                snapshot.Summary.StudentsMissingPhotos.ToString("N0"),
                "Students still needing a photo",
                "Warning"));
            SummaryCards.Add(new DashboardMetric(
                "Sections",
                snapshot.Summary.SectionCount.ToString("N0"),
                "Distinct grade and section groups",
                "Neutral"));

            RecentSections.Clear();
            foreach (var section in snapshot.RecentSections)
            {
                RecentSections.Add(section);
            }

            RecentActivities.Clear();
            foreach (var activity in snapshot.RecentActivities)
            {
                RecentActivities.Add(activity);
            }

            OnPropertyChanged(nameof(HasRecentSections));
            OnPropertyChanged(nameof(HasRecentActivities));
        }
        catch
        {
            SummaryCards.Clear();
            RecentSections.Clear();
            RecentActivities.Clear();
            HasConfiguredSchoolYear = false;
            CurrentSchoolYear = "Unavailable";
            BackupReminderMessage = string.Empty;
            IsBackupDue = false;
            HasNoStudents = false;
            LoadErrorMessage = "Dashboard data could not be loaded. Check the local database, then try again.";
            HasLoadError = true;
            OnPropertyChanged(nameof(HasRecentSections));
            OnPropertyChanged(nameof(HasRecentActivities));
        }
    }
}
