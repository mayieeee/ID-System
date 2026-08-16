using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class TemplateFieldEditorViewModel : ViewModelBase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private string _templateName = "Proposed Template";
    private string _side = "Front";
    private string _orientation = "Portrait";
    private double _idWidthCm = 5.5;
    private double _idHeightCm = 8.5;
    private string _templateImagePath = string.Empty;
    private BitmapSource? _templateImage;
    private BitmapSource? _samplePreviewImage;
    private int _imagePixelWidth;
    private int _imagePixelHeight;
    private string _newFieldSource = "Fullname";
    private string _selectedSampleName = "SACHA DUBOIS";
    private TemplateEditorFieldViewModel? _selectedField;
    private string _statusMessage = "Select a blank template image, add fields, then save the JSON layout.";
    private bool _makeDefault;
    private IdTemplate? _loadedTemplate;
    private bool _isLoadingTemplateSide;

    public TemplateFieldEditorViewModel()
    {
        Fields = new ObservableCollection<TemplateEditorFieldViewModel>();
        FieldSources = new ObservableCollection<string>
        {
            "Fullname", "Lrn", "TrackCode", "Address", "Sex", "BirthDate", "Guardian",
            "SchoolYear", "Year1", "Y1Section", "Year2", "Y2Section", "Year3", "Y3Section",
            "Year4", "Y4Section", "PhotoProcessedPath", "SignaturePath"
        };
        Sides = new ObservableCollection<string> { "Front", "Back" };
        Orientations = new ObservableCollection<string> { "Portrait", "Landscape" };
        Alignments = new ObservableCollection<string> { "Left", "Center", "Right" };
        FontWeights = new ObservableCollection<string> { "Regular", "Bold" };
        FitModes = new ObservableCollection<string> { "cover", "contain", "stretch" };
        SampleNames = new ObservableCollection<string>
        {
            "SACHA DUBOIS",
            "ALEXA JOY C. GERONA",
            "ALCHEA GRACE N. LACERNA",
            "MARIA CHRISTINE ANGELICA SANTOS"
        };

        BrowseImageCommand = new RelayCommand(_ => BrowseImage());
        AddFieldCommand = new RelayCommand(_ => AddField());
        DeleteFieldCommand = new RelayCommand(_ => DeleteSelectedField());
        DuplicateFieldCommand = new RelayCommand(_ => DuplicateSelectedField());
        SaveLayoutCommand = new RelayCommand(_ => SaveLayout());
        SaveAndPreviewCommand = new RelayCommand(_ => SaveAndPreview());
        PreviewSampleCommand = new RelayCommand(_ => PreviewWithSampleStudent());
        LoadExistingLayoutCommand = new RelayCommand(_ => LoadExistingLayout());
    }

    public TemplateFieldEditorViewModel(IdTemplate template) : this()
    {
        LoadTemplate(template);
    }

    public TemplateFieldEditorViewModel(string templateName, string? frontImagePath, string? backImagePath) : this()
    {
        TemplateName = string.IsNullOrWhiteSpace(templateName) ? TemplateName : templateName.Trim();
        if (!string.IsNullOrWhiteSpace(frontImagePath))
        {
            Side = "Front";
            LoadTemplateImage(ResolveLayoutPath(frontImagePath, Environment.CurrentDirectory));
        }
        else if (!string.IsNullOrWhiteSpace(backImagePath))
        {
            Side = "Back";
            LoadTemplateImage(ResolveLayoutPath(backImagePath, Environment.CurrentDirectory));
        }
    }

    public ObservableCollection<TemplateEditorFieldViewModel> Fields { get; }
    public ObservableCollection<string> FieldSources { get; }
    public ObservableCollection<string> Sides { get; }
    public ObservableCollection<string> Orientations { get; }
    public ObservableCollection<string> Alignments { get; }
    public ObservableCollection<string> FontWeights { get; }
    public ObservableCollection<string> FitModes { get; }
    public ObservableCollection<string> SampleNames { get; }

    public ICommand BrowseImageCommand { get; }
    public ICommand AddFieldCommand { get; }
    public ICommand DeleteFieldCommand { get; }
    public ICommand DuplicateFieldCommand { get; }
    public ICommand SaveLayoutCommand { get; }
    public ICommand SaveAndPreviewCommand { get; }
    public ICommand PreviewSampleCommand { get; }
    public ICommand LoadExistingLayoutCommand { get; }

    public string TemplateName { get => _templateName; set { _templateName = value; OnPropertyChanged(); } }
    public string Side
    {
        get => _side;
        set
        {
            _side = value;
            OnPropertyChanged();
            ApplySideDefaults();
            if (_loadedTemplate is not null && !_isLoadingTemplateSide)
            {
                LoadTemplateSide(_loadedTemplate);
            }
        }
    }
    public string Orientation { get => _orientation; set { _orientation = value; OnPropertyChanged(); } }
    public double IdWidthCm { get => _idWidthCm; set { _idWidthCm = Math.Max(0.1, value); OnPropertyChanged(); } }
    public double IdHeightCm { get => _idHeightCm; set { _idHeightCm = Math.Max(0.1, value); OnPropertyChanged(); } }
    public string TemplateImagePath { get => _templateImagePath; set { _templateImagePath = value; OnPropertyChanged(); } }
    public BitmapSource? TemplateImage { get => _templateImage; private set { _templateImage = value; OnPropertyChanged(); } }
    public BitmapSource? SamplePreviewImage { get => _samplePreviewImage; private set { _samplePreviewImage = value; OnPropertyChanged(); } }
    public int ImagePixelWidth { get => _imagePixelWidth; private set { _imagePixelWidth = value; OnPropertyChanged(); } }
    public int ImagePixelHeight { get => _imagePixelHeight; private set { _imagePixelHeight = value; OnPropertyChanged(); } }
    public string NewFieldSource { get => _newFieldSource; set { _newFieldSource = value; OnPropertyChanged(); } }
    public string SelectedSampleName { get => _selectedSampleName; set { _selectedSampleName = value; OnPropertyChanged(); } }
    public bool MakeDefault { get => _makeDefault; set { _makeDefault = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }

    public TemplateEditorFieldViewModel? SelectedField
    {
        get => _selectedField;
        set
        {
            if (_selectedField is not null)
            {
                _selectedField.IsSelected = false;
            }

            _selectedField = value;
            if (_selectedField is not null)
            {
                _selectedField.IsSelected = true;
            }

            OnPropertyChanged();
        }
    }

    public void SelectField(TemplateEditorFieldViewModel field)
    {
        SelectedField = field;
    }

    private void LoadTemplate(IdTemplate template)
    {
        _loadedTemplate = template;
        TemplateName = template.TemplateName;
        Side = "Front";
        LoadTemplateSide(template);
        StatusMessage = $"Loaded {template.TemplateName}. Choose Front or Back, adjust fields, then save.";
    }

    private void BrowseImage()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Image files (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        LoadTemplateImage(dialog.FileName);
    }

    private void LoadTemplateImage(string path)
    {
        try
        {
            var bitmap = LoadBitmap(path);
            TemplateImagePath = path;
            TemplateImage = bitmap;
            ImagePixelWidth = bitmap.PixelWidth;
            ImagePixelHeight = bitmap.PixelHeight;
            StatusMessage = $"Loaded template image: {ImagePixelWidth} x {ImagePixelHeight} px.";
        }
        catch
        {
            DialogService.ShowError("Template Image", "The template image could not be loaded.", "Please choose a valid PNG, JPG, or JPEG file.");
        }
    }

    private void LoadTemplateSide(IdTemplate template)
    {
        _loadedTemplate = template;
        _isLoadingTemplateSide = true;
        try
        {
            var isFront = string.Equals(Side, "Front", StringComparison.OrdinalIgnoreCase);
            var imagePath = isFront ? template.FrontImagePath : template.BackImagePath;
            var layoutPath = isFront ? template.FrontLayoutJsonPath : template.BackLayoutJsonPath;

            Fields.Clear();
            SelectedField = null;

            if (!string.IsNullOrWhiteSpace(imagePath))
            {
                var resolvedImage = ResolveLayoutPath(imagePath, Environment.CurrentDirectory);
                if (File.Exists(resolvedImage))
                {
                    LoadTemplateImage(resolvedImage);
                }
                else
                {
                    TemplateImagePath = string.Empty;
                    TemplateImage = null;
                    ImagePixelWidth = 0;
                    ImagePixelHeight = 0;
                    StatusMessage = $"Template image not found: {imagePath}";
                }
            }

            if (string.IsNullOrWhiteSpace(layoutPath))
            {
                return;
            }

            var resolvedLayout = ResolveLayoutPath(layoutPath, Environment.CurrentDirectory);
            if (!File.Exists(resolvedLayout))
            {
                StatusMessage = $"Layout JSON not found: {layoutPath}";
                return;
            }

            LoadLayoutFromFile(resolvedLayout, loadBackgroundFromJson: false);
        }
        finally
        {
            _isLoadingTemplateSide = false;
        }
    }

    private void AddField()
    {
        if (string.IsNullOrWhiteSpace(NewFieldSource))
        {
            StatusMessage = "Choose a field source first.";
            return;
        }

        var source = NewFieldSource.Trim();
        var isImage = source is "PhotoProcessedPath" or "SignaturePath";
        var field = new TemplateEditorFieldViewModel
        {
            FieldKey = CreateUniqueFieldKey(source),
            Type = isImage ? "image" : "text",
            Source = source,
            X = 40,
            Y = 40,
            Width = isImage ? 180 : 260,
            Height = isImage ? 220 : 42,
            Fit = source == "SignaturePath" ? "contain" : "cover",
            FontSize = source == "Fullname" ? 40 : 22,
            MaxFontSize = source == "Fullname" ? 40 : 22,
            MinFontSize = source == "Fullname" ? 20 : 14,
            FontWeight = source == "Fullname" || source == "TrackCode" ? "Bold" : "Regular",
            AutoFit = source == "Fullname",
            MaxLines = 1,
            Uppercase = source == "Fullname" || source == "TrackCode"
        };

        Fields.Add(field);
        SelectedField = field;
    }

    private void DeleteSelectedField()
    {
        if (SelectedField is null)
        {
            StatusMessage = "Select a field to delete.";
            return;
        }

        var removed = SelectedField;
        Fields.Remove(removed);
        SelectedField = Fields.FirstOrDefault();
    }

    private void DuplicateSelectedField()
    {
        if (SelectedField is null)
        {
            StatusMessage = "Select a field to duplicate.";
            return;
        }

        var copy = TemplateEditorFieldViewModel.FromLayoutField(
            CreateUniqueFieldKey(SelectedField.Source),
            SelectedField.ToLayoutField());
        copy.X += 16;
        copy.Y += 16;
        Fields.Add(copy);
        SelectedField = copy;
    }

    private bool SaveLayout(bool showSuccessDialog = true)
    {
        if (!ValidateEditorInputs())
        {
            return false;
        }

        try
        {
            AppStorageService.EnsureStorageFolders();
            var safeName = SanitizeFileName(TemplateName);
            var sideToken = Side.ToLowerInvariant();
            var imageExtension = Path.GetExtension(TemplateImagePath).ToLowerInvariant();
            var existingImagePath = GetExistingSidePath(image: true);
            var existingLayoutPath = GetExistingSidePath(image: false);
            var imageFileName = !string.IsNullOrWhiteSpace(existingImagePath)
                ? Path.GetFileName(existingImagePath)
                : $"{safeName}_{sideToken}{imageExtension}";
            var layoutFileName = !string.IsNullOrWhiteSpace(existingLayoutPath)
                ? Path.GetFileName(existingLayoutPath)
                : $"{safeName}_{sideToken}_layout.json";
            var imageDestination = Path.Combine(AppStorageService.TemplateDirectory, imageFileName);
            var layoutDestination = Path.Combine(AppStorageService.TemplateLayoutDirectory, layoutFileName);

            if (!string.Equals(Path.GetFullPath(TemplateImagePath), Path.GetFullPath(imageDestination), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(TemplateImagePath, imageDestination, overwrite: true);
            }

            var relativeImagePath = $"Templates/{imageFileName}";
            var relativeLayoutPath = $"TemplateLayouts/{layoutFileName}";
            var layout = BuildLayout(relativeImagePath);
            var json = JsonSerializer.Serialize(layout, JsonOptions);
            File.WriteAllText(layoutDestination, json);
            var savedLayout = JsonSerializer.Deserialize<TemplateLayout>(File.ReadAllText(layoutDestination), JsonOptions);
            if (savedLayout is null || savedLayout.Fields.Count != Fields.Count)
            {
                throw new InvalidOperationException("The saved layout could not be verified. Please try saving again.");
            }

            TemplateRendererService.InvalidateTemplateAssets(imageDestination, layoutDestination);

            if (_loadedTemplate is not null && _loadedTemplate.Id > 0)
            {
                TemplateService.UpdateTemplateSideById(
                    _loadedTemplate.Id,
                    "Student ID",
                    Side,
                    relativeImagePath,
                    relativeLayoutPath,
                    MakeDefault);
                _loadedTemplate = TemplateService.GetTemplateById(_loadedTemplate.Id) ?? _loadedTemplate;
            }
            else
            {
                TemplateService.UpsertTemplateSide(
                    TemplateName.Trim(),
                    "Student ID",
                    Side,
                    relativeImagePath,
                    relativeLayoutPath,
                    MakeDefault);
                _loadedTemplate = TemplateService.GetTemplateByName(TemplateName.Trim());
            }

            StatusMessage = $"Saved {Side.ToLowerInvariant()} layout: {relativeLayoutPath}";
            if (showSuccessDialog)
            {
                DialogService.ShowSuccess("Template Layout Saved", "Template layout saved.", "Preview now uses the latest JSON layout from disk.");
            }

            return true;
        }
        catch (Exception ex)
        {
            DialogService.ShowError("Save Layout", "The layout could not be saved.", ex.Message);
            return false;
        }
    }

    private void SaveAndPreview()
    {
        if (SaveLayout(showSuccessDialog: false))
        {
            PreviewWithSampleStudent();
            DialogService.ShowSuccess("Template Layout Saved", "Template layout saved.", "The sample preview has been refreshed with the latest field positions.");
        }
    }

    private void PreviewWithSampleStudent()
    {
        if (!ValidateEditorInputs(showDialogs: false))
        {
            return;
        }

        try
        {
            var tempLayoutPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}_layout.json");
            File.WriteAllText(tempLayoutPath, JsonSerializer.Serialize(BuildLayout(TemplateImagePath), JsonOptions));

            var student = new Student
            {
                Fullname = SelectedSampleName,
                Lrn = "0123 4567 8901",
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

            SamplePreviewImage = TemplateRendererService.RenderSide(TemplateImagePath, tempLayoutPath, student);
            StatusMessage = "Sample preview rendered. Use it to check spacing before saving.";
        }
        catch (Exception ex)
        {
            DialogService.ShowError("Sample Preview", "The sample preview could not be rendered.", ex.Message);
        }
    }

    private void LoadExistingLayout()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "JSON layout files (*.json)|*.json"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            LoadLayoutFromFile(dialog.FileName, loadBackgroundFromJson: true);
        }
        catch (Exception ex)
        {
            DialogService.ShowError("Load Layout", "The layout JSON could not be loaded.", ex.Message);
        }
    }

    private void LoadLayoutFromFile(string layoutPath, bool loadBackgroundFromJson)
    {
        var json = File.ReadAllText(layoutPath);
        var layout = JsonSerializer.Deserialize<TemplateLayout>(json, JsonOptions);
        if (layout is null)
        {
            StatusMessage = "The selected layout file is empty.";
            return;
        }

        TemplateName = CleanTemplateName(layout.TemplateName ?? TemplateName);
        if (!string.IsNullOrWhiteSpace(layout.Side))
        {
            _side = layout.Side;
            OnPropertyChanged(nameof(Side));
        }

        Orientation = layout.Orientation ?? Orientation;
        IdWidthCm = layout.IdSizeCm.Width <= 0 ? IdWidthCm : layout.IdSizeCm.Width;
        IdHeightCm = layout.IdSizeCm.Height <= 0 ? IdHeightCm : layout.IdSizeCm.Height;
        Fields.Clear();
        foreach (var (key, field) in layout.Fields)
        {
            Fields.Add(TemplateEditorFieldViewModel.FromLayoutField(key, field));
        }

        SelectedField = Fields.FirstOrDefault();

        if (loadBackgroundFromJson && !string.IsNullOrWhiteSpace(layout.BackgroundImage))
        {
            var resolvedImage = ResolveLayoutPath(layout.BackgroundImage, layoutPath);
            if (File.Exists(resolvedImage))
            {
                LoadTemplateImage(resolvedImage);
            }
        }

        StatusMessage = "Existing layout loaded.";
    }

    private TemplateLayout BuildLayout(string backgroundImagePath)
    {
        return new TemplateLayout
        {
            TemplateName = $"{TemplateName.Trim()} {Side}",
            Side = Side,
            Orientation = Orientation,
            IdSizeCm = new IdSizeCm { Width = IdWidthCm, Height = IdHeightCm },
            BackgroundImage = backgroundImagePath,
            OriginalImageWidth = ImagePixelWidth,
            OriginalImageHeight = ImagePixelHeight,
            Fields = Fields.ToDictionary(field => field.FieldKey, field => field.ToLayoutField(), StringComparer.OrdinalIgnoreCase)
        };
    }

    private bool ValidateEditorInputs(bool showDialogs = true)
    {
        if (string.IsNullOrWhiteSpace(TemplateName))
        {
            ShowValidation("Please enter a template name.", showDialogs);
            return false;
        }

        if (string.IsNullOrWhiteSpace(TemplateImagePath) || !File.Exists(TemplateImagePath))
        {
            ShowValidation("Please select a valid blank template image.", showDialogs);
            return false;
        }

        if (Fields.Count == 0)
        {
            ShowValidation("Please add at least one dynamic field before saving.", showDialogs);
            return false;
        }

        return true;
    }

    private void ShowValidation(string message, bool showDialogs)
    {
        StatusMessage = message;
        if (showDialogs)
        {
            DialogService.ShowWarning("Template Field Editor", message);
        }
    }

    private string CreateUniqueFieldKey(string source)
    {
        var baseKey = source switch
        {
            "PhotoProcessedPath" => "photo",
            "SignaturePath" => "signature",
            _ => char.ToLowerInvariant(source[0]) + source[1..]
        };

        var key = baseKey;
        var index = 2;
        while (Fields.Any(field => string.Equals(field.FieldKey, key, StringComparison.OrdinalIgnoreCase)))
        {
            key = $"{baseKey}{index}";
            index++;
        }

        return key;
    }

    private void ApplySideDefaults()
    {
        if (string.Equals(Side, "Front", StringComparison.OrdinalIgnoreCase))
        {
            IdWidthCm = 5.5;
            IdHeightCm = 8.5;
            Orientation = "Portrait";
        }
    }

    private string? GetExistingSidePath(bool image)
    {
        if (_loadedTemplate is null)
        {
            return null;
        }

        var isFront = string.Equals(Side, "Front", StringComparison.OrdinalIgnoreCase);
        return image
            ? isFront ? _loadedTemplate.FrontImagePath : _loadedTemplate.BackImagePath
            : isFront ? _loadedTemplate.FrontLayoutJsonPath : _loadedTemplate.BackLayoutJsonPath;
    }

    private static BitmapImage LoadBitmap(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static string SanitizeFileName(string value)
    {
        var safe = value.Trim().Replace(' ', '_').ToLowerInvariant();
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            safe = safe.Replace(invalidChar, '_');
        }

        return safe;
    }

    private static string CleanTemplateName(string value)
    {
        return value
            .Replace(" Front", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace(" Back", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    private static string ResolveLayoutPath(string path, string layoutPath)
    {
        if (Path.IsPathRooted(path))
        {
            return path;
        }

        var candidates = new[]
        {
            Path.Combine(Path.GetDirectoryName(layoutPath) ?? string.Empty, path),
            Path.Combine(DatabaseService.DatabaseDirectory, path),
            Path.Combine(Environment.CurrentDirectory, path),
            Path.Combine(AppContext.BaseDirectory, path)
        };

        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }
}
