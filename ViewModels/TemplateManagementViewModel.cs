using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.Views;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class TemplateManagementViewModel : ViewModelBase
{
    private IdTemplate? _selectedTemplate;
    private string _activeSection = "Choose";
    private string _templateName = string.Empty;
    private string _frontImagePath = string.Empty;
    private string _backImagePath = string.Empty;
    private string _orientation = "Portrait";
    private double _idWidthCm = 5.5;
    private double _idHeightCm = 8.5;
    private bool _isDefault;
    private string _selectedSampleName = "SACHA DUBOIS";
    private string _statusMessage = "Choose an existing template or add a new blank front/back design.";
    private BitmapSource? _previewFrontImage;
    private BitmapSource? _previewBackImage;

    public TemplateManagementViewModel()
    {
        Templates = new ObservableCollection<IdTemplate>();
        Sections = new ObservableCollection<string> { "Choose", "Add" };
        Orientations = new ObservableCollection<string> { "Portrait", "Landscape" };
        SampleNames = new ObservableCollection<string>
        {
            "SACHA DUBOIS",
            "ALEXA JOY C. GERONA",
            "ALCHEA GRACE N. LACERNA",
            "MARIA CHRISTINE ANGELICA SANTOS"
        };

        BrowseFrontImageCommand = new RelayCommand(_ => FrontImagePath = PickFile("Image files (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg") ?? FrontImagePath);
        BrowseBackImageCommand = new RelayCommand(_ => BackImagePath = PickFile("Image files (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg") ?? BackImagePath);
        AddTemplateCommand = new RelayCommand(_ => AddTemplate(openEditorAfterSave: false));
        SaveAndOpenFieldEditorCommand = new RelayCommand(_ => AddTemplate(openEditorAfterSave: true));
        SetDefaultCommand = new RelayCommand(_ => SetDefault());
        ArchiveTemplateCommand = new RelayCommand(_ => ArchiveTemplate());
        PreviewTemplateCommand = new RelayCommand(_ => PreviewTemplate());
        ValidateSelectedTemplateCommand = new RelayCommand(_ => ValidateSelectedTemplate());
        OpenFieldEditorCommand = new RelayCommand(_ => OpenFieldEditor());

        TemplateService.EnsureBuiltInTemplateFiles();
        LoadTemplates();
    }

    public ObservableCollection<IdTemplate> Templates { get; }
    public ObservableCollection<string> Sections { get; }
    public ObservableCollection<string> Orientations { get; }
    public ObservableCollection<string> SampleNames { get; }

    public ICommand BrowseFrontImageCommand { get; }
    public ICommand BrowseBackImageCommand { get; }
    public ICommand AddTemplateCommand { get; }
    public ICommand SaveAndOpenFieldEditorCommand { get; }
    public ICommand SetDefaultCommand { get; }
    public ICommand ArchiveTemplateCommand { get; }
    public ICommand PreviewTemplateCommand { get; }
    public ICommand ValidateSelectedTemplateCommand { get; }
    public ICommand OpenFieldEditorCommand { get; }

    public IdTemplate? SelectedTemplate
    {
        get => _selectedTemplate;
        set
        {
            _selectedTemplate = value;
            OnPropertyChanged();
        }
    }

    public string ActiveSection
    {
        get => _activeSection;
        set
        {
            _activeSection = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsChooseSection));
            OnPropertyChanged(nameof(IsAddSection));
        }
    }

    public bool IsChooseSection => string.Equals(ActiveSection, "Choose", StringComparison.OrdinalIgnoreCase);
    public bool IsAddSection => string.Equals(ActiveSection, "Add", StringComparison.OrdinalIgnoreCase);

    public string TemplateName { get => _templateName; set { _templateName = value; OnPropertyChanged(); } }
    public string FrontImagePath { get => _frontImagePath; set { _frontImagePath = value; OnPropertyChanged(); OnPropertyChanged(nameof(FrontImageFileName)); } }
    public string BackImagePath { get => _backImagePath; set { _backImagePath = value; OnPropertyChanged(); OnPropertyChanged(nameof(BackImageFileName)); } }
    public string FrontImageFileName => string.IsNullOrWhiteSpace(FrontImagePath) ? "No front image selected yet." : $"Selected: {Path.GetFileName(FrontImagePath)}";
    public string BackImageFileName => string.IsNullOrWhiteSpace(BackImagePath) ? "No back image selected yet." : $"Selected: {Path.GetFileName(BackImagePath)}";
    public string Orientation { get => _orientation; set { _orientation = value; OnPropertyChanged(); ApplyOrientationDefaults(); } }
    public double IdWidthCm { get => _idWidthCm; set { _idWidthCm = Math.Max(0.1, value); OnPropertyChanged(); } }
    public double IdHeightCm { get => _idHeightCm; set { _idHeightCm = Math.Max(0.1, value); OnPropertyChanged(); } }
    public bool IsDefault { get => _isDefault; set { _isDefault = value; OnPropertyChanged(); } }
    public string SelectedSampleName { get => _selectedSampleName; set { _selectedSampleName = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public BitmapSource? PreviewFrontImage { get => _previewFrontImage; private set { _previewFrontImage = value; OnPropertyChanged(); } }
    public BitmapSource? PreviewBackImage { get => _previewBackImage; private set { _previewBackImage = value; OnPropertyChanged(); } }

    private void LoadTemplates()
    {
        Templates.Clear();
        foreach (var template in TemplateService.GetAllTemplates())
        {
            Templates.Add(template);
        }

        SelectedTemplate = Templates.FirstOrDefault(template => template.IsDefault == 1) ?? Templates.FirstOrDefault();
    }

    private void AddTemplate(bool openEditorAfterSave)
    {
        if (string.IsNullOrWhiteSpace(TemplateName) ||
            string.IsNullOrWhiteSpace(FrontImagePath) ||
            string.IsNullOrWhiteSpace(BackImagePath))
        {
            StatusMessage = "Template name, front image, and back image are required.";
            DialogService.ShowWarning("Add Template", StatusMessage);
            return;
        }

        try
        {
            var savedTemplate = TemplateService.AddFixedTemplateFromImages(
                TemplateName.Trim(),
                FrontImagePath,
                BackImagePath,
                Orientation,
                IdWidthCm,
                IdHeightCm,
                IsDefault);

            LoadTemplates();
            SelectedTemplate = Templates.FirstOrDefault(template => template.Id == savedTemplate.Id) ?? savedTemplate;
            ActiveSection = "Choose";
            StatusMessage = "Template saved. You can now edit field positions.";

            if (openEditorAfterSave)
            {
                OpenFieldEditor();
            }
            else
            {
                DialogService.ShowSuccess("Template Saved", "The blank template was saved.", "Use Edit Fields to place student data on top of the design.");
            }
        }
        catch (Exception ex)
        {
            DialogService.ShowError("Add Template", "The template could not be saved.", ex.Message);
        }
    }

    private void SetDefault()
    {
        if (SelectedTemplate is null)
        {
            ShowSelectTemplateWarning();
            return;
        }

        TemplateService.SetDefaultTemplate(SelectedTemplate.Id);
        SettingsService.SetSetting("DefaultTemplateId", SelectedTemplate.Id.ToString());
        StatusMessage = $"{SelectedTemplate.TemplateName} is now the default template.";
        DialogService.ShowSuccess("Default Template", StatusMessage);
        LoadTemplates();
    }

    private void ArchiveTemplate()
    {
        if (SelectedTemplate is null)
        {
            ShowSelectTemplateWarning();
            return;
        }

        var activeTemplates = Templates.Count(template => template.IsActive == 1);
        if (SelectedTemplate.IsActive == 1 && activeTemplates <= 1)
        {
            StatusMessage = "You cannot delete the only active template.";
            DialogService.ShowWarning("Delete Template", StatusMessage);
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Delete Template",
            "Delete this template?",
            "This will remove the template from the system list. Template files will be kept in storage.",
            "Delete",
            "Cancel",
            DialogType.Warning);

        if (!answer.Confirmed)
        {
            StatusMessage = "Delete template cancelled.";
            return;
        }

        TemplateService.ArchiveTemplate(SelectedTemplate.Id);
        StatusMessage = "Template removed from the active list.";
        DialogService.ShowSuccess("Template Deleted", "The template was removed from the system list.", "Its PNG and JSON files were kept in storage.");
        LoadTemplates();
    }

    private void ValidateSelectedTemplate()
    {
        if (SelectedTemplate is null)
        {
            ShowSelectTemplateWarning();
            return;
        }

        var validation = TemplateRendererService.ValidateTemplate(SelectedTemplate);
        var strictMessage = ValidateRequiredLayoutJson(SelectedTemplate);
        var isValid = validation.IsValid && string.IsNullOrWhiteSpace(strictMessage);
        StatusMessage = isValid
            ? "Template layout files are valid."
            : $"Template JSON/image validation failed: {validation.Message} {strictMessage}".Trim();

        if (isValid)
        {
            DialogService.ShowSuccess("Validate JSON", "Template layout files are valid.");
        }
        else
        {
            DialogService.ShowError("Validate JSON", "One or more template files need attention.", StatusMessage);
        }
    }

    private void PreviewTemplate()
    {
        if (SelectedTemplate is null)
        {
            ShowSelectTemplateWarning();
            return;
        }

        var result = TemplateRendererService.RenderTemplate(SelectedTemplate, CreateSampleStudent());
        PreviewFrontImage = result.FrontImage;
        PreviewBackImage = result.BackImage;
        StatusMessage = string.IsNullOrWhiteSpace(result.WarningMessage)
            ? "Sample preview rendered using saved template layout files."
            : result.WarningMessage;

        if (!string.IsNullOrWhiteSpace(result.WarningMessage))
        {
            DialogService.ShowWarning("Sample Preview", "The preview was rendered with warnings.", result.WarningMessage);
        }
    }

    private void OpenFieldEditor()
    {
        if (SelectedTemplate is null)
        {
            ShowSelectTemplateWarning();
            return;
        }

        var editingTemplateName = SelectedTemplate.TemplateName;
        var window = new TemplateFieldEditorWindow(SelectedTemplate)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };
        window.ShowDialog();

        LoadTemplates();
        SelectedTemplate = Templates.FirstOrDefault(template => string.Equals(template.TemplateName, editingTemplateName, StringComparison.OrdinalIgnoreCase))
            ?? SelectedTemplate;
        PreviewTemplate();
        StatusMessage = "Template field editor closed. Sample preview refreshed with the latest saved layout.";
    }

    private void ShowSelectTemplateWarning()
    {
        StatusMessage = "Please select a template first.";
        DialogService.ShowWarning("Template Manager", StatusMessage);
    }

    private Student CreateSampleStudent()
    {
        return new Student
        {
            Lrn = "0123 4567 8901",
            Fullname = _selectedSampleName,
            TrackCode = "ACADEMIC",
            Sex = "Female",
            BirthDate = "09/02/2008",
            Guardian = "Amy Peralta",
            Address = "Brooklyn St., Beverly Hills",
            SchoolYear = "2026-2027",
            Year1 = "Grade 11",
            Y1Section = "STEM A",
            Year2 = "Grade 12",
            Y2Section = "STEM B"
        };
    }

    private static string ValidateRequiredLayoutJson(IdTemplate template)
    {
        var messages = new List<string>();
        ValidateRequiredLayoutJsonFile(template.FrontLayoutJsonPath, "Front", messages);
        ValidateRequiredLayoutJsonFile(template.BackLayoutJsonPath, "Back", messages);
        return string.Join(" ", messages);
    }

    private static void ValidateRequiredLayoutJsonFile(string layoutPath, string side, List<string> messages)
    {
        var resolvedPath = ResolveTemplatePath(layoutPath);
        if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
        {
            messages.Add($"{side}: Layout JSON not found: {layoutPath}");
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(resolvedPath));
            var root = document.RootElement;
            foreach (var propertyName in new[] { "templateName", "side", "orientation", "idSizeCm", "backgroundImage", "fields" })
            {
                if (!root.TryGetProperty(propertyName, out _))
                {
                    messages.Add($"{side}: Missing required JSON property '{propertyName}'.");
                }
            }
        }
        catch (JsonException ex)
        {
            messages.Add($"{side}: Layout JSON cannot be parsed. {ex.Message}");
        }
    }

    private static string ResolveTemplatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
        {
            return path;
        }

        var candidates = new[]
        {
            Path.Combine(DatabaseService.DatabaseDirectory, path),
            Path.Combine(Environment.CurrentDirectory, path),
            Path.Combine(AppContext.BaseDirectory, path)
        };

        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    private static string? PickFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void ApplyOrientationDefaults()
    {
        if (string.Equals(Orientation, "Portrait", StringComparison.OrdinalIgnoreCase))
        {
            IdWidthCm = 5.5;
            IdHeightCm = 8.5;
        }
        else
        {
            IdWidthCm = 8.5;
            IdHeightCm = 5.5;
        }
    }

}
