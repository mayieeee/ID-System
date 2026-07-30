using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.Views;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class MainWindowViewModel : ViewModelBase
{
    private UserControl _currentView;
    private string _currentPageTitle;
    private bool _isAccessGranted;

    public MainWindowViewModel()
    {
        NavigationItems = new ObservableCollection<NavigationItem>
        {
            new("dashboard", "Dashboard", "\uE80F"),
            new("import", "Import Excel", "\uE8A5"),
            new("students", "Student Records", "\uE716"),
            new("photos", "Photo Management", "\uE722"),
            new("printing", "ID Preview and Printing", "\uE749"),
            new("templates", "Template Manager", "\uE8A5"),
            new("backup", "Backup and Restore", "\uE777"),
            new("storage", "Storage Manager", "\uE8B7"),
            new("audit", "Audit Log", "\uE9D9"),
            new("settings", "Settings", "\uE713")
        };

        _currentView = new AccessView(GrantAccess);
        _currentPageTitle = "Access / Login";
        NavigateCommand = new RelayCommand(parameter => NavigateTo(parameter as string ?? "dashboard"));
    }

    public ObservableCollection<NavigationItem> NavigationItems { get; }

    public ICommand NavigateCommand { get; }

    public UserControl CurrentView
    {
        get => _currentView;
        private set
        {
            _currentView = value;
            OnPropertyChanged();
        }
    }

    public string CurrentPageTitle
    {
        get => _currentPageTitle;
        private set
        {
            _currentPageTitle = value;
            OnPropertyChanged();
        }
    }

    public void NavigateTo(string key)
    {
        if (key == "exit")
        {
            var answer = DialogService.ShowConfirmation(
                "Exit Application",
                "Do you want to exit the School ID system?",
                "Please make sure any current import, crop, or backup work is finished before closing.",
                "Exit",
                "Cancel",
                DialogType.Warning);

            if (answer.Confirmed)
            {
                Application.Current.Shutdown();
            }

            return;
        }

        if (!_isAccessGranted && key != "access")
        {
            key = "access";
        }

        CurrentView = CreateView(key);
        CurrentPageTitle = key switch
        {
            "access" => "Access / Login",
            "templates" => "Template Manager",
            _ => NavigationItems.FirstOrDefault(item => item.Key == key)?.Title ?? "Dashboard"
        };
        SetActiveNavigationItem(key);
    }

    public void TimeoutToAccessScreen()
    {
        if (!_isAccessGranted)
        {
            return;
        }

        _isAccessGranted = false;
        AuditLogService.Record("SessionTimeout", "Security", AuditLogService.ResultSuccess, "Session returned to access screen after inactivity.");
        NavigateTo("access");
    }

    private void GrantAccess()
    {
        _isAccessGranted = true;
        NavigateTo("dashboard");
    }

    private UserControl CreateView(string key)
    {
        return key switch
        {
            "access" => new AccessView(GrantAccess),
            "dashboard" => new DashboardView(NavigateTo),
            "import" => new ImportExcelView(NavigateTo),
            "students" => new StudentRecordsExplorerView(NavigateTo),
            "photos" => new PhotoManagementView(NavigateTo),
            "templates" => new TemplateManagementView(),
            "printing" => new IdPreviewPrintingView(NavigateTo),
            "backup" => new BackupRestoreView(),
            "storage" => new StorageManagerView(),
            "audit" => new AuditLogView(),
            "settings" => new SettingsView(NavigateTo),
            _ => new DashboardView(NavigateTo)
        };
    }

    private void SetActiveNavigationItem(string key)
    {
        foreach (var item in NavigationItems)
        {
            item.IsActive = string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase);
        }
    }
}
