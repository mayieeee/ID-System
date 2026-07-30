using System.Collections.ObjectModel;
using System.Windows.Input;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly Action<string>? _navigateTo;
    private string _currentSchoolYear = string.Empty;
    private string _schoolName = string.Empty;
    private string? _defaultPrinter;
    private IdTemplate? _defaultTemplate;
    private string _backupLocation = string.Empty;
    private int _backupReminderDays = 7;
    private string _lastBackupDate = "No backup recorded yet.";
    private string _currentPasscode = string.Empty;
    private string _newPasscode = string.Empty;
    private string _confirmPasscode = string.Empty;
    private int _inactivityTimeoutMinutes = PasscodeService.DefaultInactivityTimeoutMinutes;
    private Facilitator? _selectedFacilitator;
    private string _facilitatorName = string.Empty;
    private string _facilitatorDepartment = string.Empty;
    private string _statusMessage = "Settings are focused on workflow, printing, backup, access, and facilitators.";

    public SettingsViewModel(Action<string>? navigateTo = null)
    {
        _navigateTo = navigateTo;
        Printers = new ObservableCollection<string>();
        Templates = new ObservableCollection<IdTemplate>();
        Facilitators = new ObservableCollection<Facilitator>();

        SaveGeneralCommand = new RelayCommand(_ => SaveGeneral());
        SavePrintingCommand = new RelayCommand(_ => SavePrinting());
        BrowseBackupLocationCommand = new RelayCommand(_ => BrowseBackupLocation());
        SaveBackupCommand = new RelayCommand(_ => SaveBackup());
        SaveAccessCommand = new RelayCommand(_ => SaveAccess());
        AddFacilitatorCommand = new RelayCommand(_ => AddFacilitator());
        UpdateFacilitatorCommand = new RelayCommand(_ => UpdateFacilitator());
        RemoveFacilitatorCommand = new RelayCommand(_ => RemoveFacilitator());
        ClearFacilitatorFormCommand = new RelayCommand(_ => ClearFacilitatorForm());
        OpenTemplateManagementCommand = new RelayCommand(_ => _navigateTo?.Invoke("templates"));

        LoadSettings();
    }

    public ObservableCollection<string> Printers { get; }
    public ObservableCollection<IdTemplate> Templates { get; }
    public ObservableCollection<Facilitator> Facilitators { get; }

    public ICommand SaveGeneralCommand { get; }
    public ICommand SavePrintingCommand { get; }
    public ICommand BrowseBackupLocationCommand { get; }
    public ICommand SaveBackupCommand { get; }
    public ICommand SaveAccessCommand { get; }
    public ICommand AddFacilitatorCommand { get; }
    public ICommand UpdateFacilitatorCommand { get; }
    public ICommand RemoveFacilitatorCommand { get; }
    public ICommand ClearFacilitatorFormCommand { get; }
    public ICommand OpenTemplateManagementCommand { get; }

    public string CurrentSchoolYear { get => _currentSchoolYear; set { _currentSchoolYear = value; OnPropertyChanged(); } }
    public string SchoolName { get => _schoolName; set { _schoolName = value; OnPropertyChanged(); } }
    public string? DefaultPrinter { get => _defaultPrinter; set { _defaultPrinter = value; OnPropertyChanged(); } }
    public IdTemplate? DefaultTemplate { get => _defaultTemplate; set { _defaultTemplate = value; OnPropertyChanged(); } }
    public string BackupLocation { get => _backupLocation; set { _backupLocation = value; OnPropertyChanged(); } }
    public int BackupReminderDays { get => _backupReminderDays; set { _backupReminderDays = value <= 0 ? 1 : value; OnPropertyChanged(); } }
    public string LastBackupDate { get => _lastBackupDate; private set { _lastBackupDate = value; OnPropertyChanged(); } }
    public string CurrentPasscode { get => _currentPasscode; set { _currentPasscode = value; OnPropertyChanged(); } }
    public string NewPasscode { get => _newPasscode; set { _newPasscode = value; OnPropertyChanged(); } }
    public string ConfirmPasscode { get => _confirmPasscode; set { _confirmPasscode = value; OnPropertyChanged(); } }
    public int InactivityTimeoutMinutes { get => _inactivityTimeoutMinutes; set { _inactivityTimeoutMinutes = value <= 0 ? 1 : value; OnPropertyChanged(); } }
    public string FacilitatorName { get => _facilitatorName; set { _facilitatorName = value; OnPropertyChanged(); } }
    public string FacilitatorDepartment { get => _facilitatorDepartment; set { _facilitatorDepartment = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }

    public Facilitator? SelectedFacilitator
    {
        get => _selectedFacilitator;
        set
        {
            _selectedFacilitator = value;
            OnPropertyChanged();
            if (value is not null)
            {
                FacilitatorName = value.Name ?? string.Empty;
                FacilitatorDepartment = value.Department ?? string.Empty;
            }
        }
    }

    private void LoadSettings()
    {
        CurrentSchoolYear = SettingsService.GetSetting("DefaultSchoolYear") ?? "2025-2026";
        SchoolName = SettingsService.GetSetting("SchoolName") ?? string.Empty;
        DefaultPrinter = SettingsService.GetSetting("DefaultPrinter");
        BackupLocation = BackupService.GetDefaultBackupDestination();
        BackupReminderDays = BackupService.GetReminderDays();
        InactivityTimeoutMinutes = PasscodeService.GetInactivityTimeoutMinutes();

        var lastBackup = SettingsService.GetSetting(BackupService.LastBackupDateSettingKey);
        LastBackupDate = DateTime.TryParse(lastBackup, out var parsed)
            ? parsed.ToLocalTime().ToString("yyyy-MM-dd hh:mm tt")
            : "No backup recorded yet.";

        Printers.Clear();
        foreach (var printer in DirectPrintService.GetInstalledPrinters())
        {
            Printers.Add(printer);
        }

        if (string.IsNullOrWhiteSpace(DefaultPrinter))
        {
            DefaultPrinter = Printers.FirstOrDefault();
        }

        Templates.Clear();
        foreach (var template in TemplateService.GetActiveTemplates())
        {
            Templates.Add(template);
        }

        var savedTemplateId = SettingsService.GetSetting("DefaultTemplateId");
        DefaultTemplate = int.TryParse(savedTemplateId, out var templateId)
            ? Templates.FirstOrDefault(template => template.Id == templateId) ?? Templates.FirstOrDefault(template => template.IsDefault == 1) ?? Templates.FirstOrDefault()
            : Templates.FirstOrDefault(template => template.IsDefault == 1) ?? Templates.FirstOrDefault();

        LoadFacilitators();
    }

    private void SaveGeneral()
    {
        if (string.IsNullOrWhiteSpace(CurrentSchoolYear))
        {
            StatusMessage = "Current school year cannot be empty.";
            return;
        }

        SettingsService.SetSetting("DefaultSchoolYear", CurrentSchoolYear.Trim());
        SettingsService.SetSetting("SchoolName", string.IsNullOrWhiteSpace(SchoolName) ? null : SchoolName.Trim());
        AuditLogService.Record("SettingsChanged", "Settings", AuditLogService.ResultSuccess, "General settings changed.");
        StatusMessage = "General settings saved. School logo and address are handled by the fixed template image.";
    }

    private void SavePrinting()
    {
        if (string.IsNullOrWhiteSpace(DefaultPrinter))
        {
            StatusMessage = "Please select a default printer.";
            return;
        }

        if (DefaultTemplate is null)
        {
            StatusMessage = "Please select a default ID template.";
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Change Default Template",
            $"Set '{DefaultTemplate.TemplateName}' as the default ID template?",
            "This template will be selected automatically in ID Preview and Printing.",
            "Set Default",
            "Cancel");

        if (!answer.Confirmed)
        {
            StatusMessage = "Default template change cancelled.";
            return;
        }

        SettingsService.SetSetting("DefaultPrinter", DefaultPrinter);
        SettingsService.SetSetting("DefaultTemplateId", DefaultTemplate.Id.ToString());
        TemplateService.SetDefaultTemplate(DefaultTemplate.Id);
        AuditLogService.Record("SettingsChanged", "Settings", AuditLogService.ResultSuccess, "Printing defaults changed.");

        StatusMessage = "Printing defaults saved.";
    }

    private void BrowseBackupLocation()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose default backup location",
            InitialDirectory = string.IsNullOrWhiteSpace(BackupLocation) ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : BackupLocation
        };

        if (dialog.ShowDialog() == true)
        {
            BackupLocation = dialog.FolderName;
        }
    }

    private void SaveBackup()
    {
        if (string.IsNullOrWhiteSpace(BackupLocation))
        {
            StatusMessage = "Please choose a backup location.";
            return;
        }

        if (BackupReminderDays <= 0)
        {
            StatusMessage = "Backup reminder days must be 1 or higher.";
            return;
        }

        SettingsService.SetSetting(BackupService.BackupDestinationSettingKey, BackupLocation);
        SettingsService.SetSetting(BackupService.BackupReminderDaysSettingKey, BackupReminderDays.ToString());
        AuditLogService.Record("SettingsChanged", "Settings", AuditLogService.ResultSuccess, "Backup settings changed.");
        StatusMessage = "Backup settings saved.";
    }

    private void SaveAccess()
    {
        if (string.IsNullOrWhiteSpace(CurrentPasscode) ||
            string.IsNullOrWhiteSpace(NewPasscode) ||
            string.IsNullOrWhiteSpace(ConfirmPasscode))
        {
            StatusMessage = "Enter the current passcode, new passcode, and confirmation.";
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Change Passcode",
            "Change the main system passcode?",
            $"The new passcode must be at least {PasscodeService.MinimumPasscodeLength} characters. Staff will need it the next time they open the system.",
            "Change Passcode",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            StatusMessage = "Passcode change cancelled.";
            return;
        }

        try
        {
            PasscodeService.ChangePasscode(CurrentPasscode, NewPasscode, ConfirmPasscode);
            PasscodeService.SetInactivityTimeoutMinutes(InactivityTimeoutMinutes);
            CurrentPasscode = string.Empty;
            NewPasscode = string.Empty;
            ConfirmPasscode = string.Empty;
            StatusMessage = "Main system passcode and timeout settings saved.";
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
    }

    private void LoadFacilitators()
    {
        Facilitators.Clear();
        foreach (var facilitator in FacilitatorService.GetAllFacilitators())
        {
            Facilitators.Add(facilitator);
        }
    }

    private void AddFacilitator()
    {
        if (string.IsNullOrWhiteSpace(FacilitatorName))
        {
            StatusMessage = "Enter a facilitator name first.";
            return;
        }

        FacilitatorService.AddFacilitator(FacilitatorName.Trim(), string.IsNullOrWhiteSpace(FacilitatorDepartment) ? null : FacilitatorDepartment.Trim());
        ClearFacilitatorForm();
        LoadFacilitators();
        StatusMessage = "Facilitator added.";
    }

    private void UpdateFacilitator()
    {
        if (SelectedFacilitator is null)
        {
            StatusMessage = "Select a facilitator to update.";
            return;
        }

        if (string.IsNullOrWhiteSpace(FacilitatorName))
        {
            StatusMessage = "Facilitator name cannot be empty.";
            return;
        }

        SelectedFacilitator.Name = FacilitatorName.Trim();
        SelectedFacilitator.Department = string.IsNullOrWhiteSpace(FacilitatorDepartment) ? null : FacilitatorDepartment.Trim();
        FacilitatorService.UpdateFacilitator(SelectedFacilitator);
        LoadFacilitators();
        StatusMessage = "Facilitator updated.";
    }

    private void RemoveFacilitator()
    {
        if (SelectedFacilitator is null)
        {
            StatusMessage = "Select a facilitator to remove.";
            return;
        }

        FacilitatorService.DeleteFacilitator(SelectedFacilitator.Id);
        ClearFacilitatorForm();
        LoadFacilitators();
        StatusMessage = "Facilitator removed.";
    }

    private void ClearFacilitatorForm()
    {
        SelectedFacilitator = null;
        FacilitatorName = string.Empty;
        FacilitatorDepartment = string.Empty;
    }
}
