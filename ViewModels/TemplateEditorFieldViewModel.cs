using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class TemplateEditorFieldViewModel : ViewModelBase
{
    private string _fieldKey = "field";
    private string _type = "text";
    private string _source = "Fullname";
    private string _text = string.Empty;
    private double _x = 40;
    private double _y = 40;
    private double _width = 220;
    private double _height = 42;
    private string _fit = "cover";
    private double _cornerRadius;
    private string _fontFamily = "Arial";
    private double _fontSize = 24;
    private double _maxFontSize;
    private double _minFontSize = 18;
    private string _fontWeight = "Bold";
    private string _color = "#003B70";
    private string _align = "Center";
    private bool _autoFit = true;
    private int _maxLines = 1;
    private bool _uppercase;
    private bool _textShadow;
    private bool _isSelected;

    public string FieldKey { get => _fieldKey; set { _fieldKey = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayText)); } }
    public string Type { get => _type; set { _type = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsImage)); OnPropertyChanged(nameof(IsText)); OnPropertyChanged(nameof(DisplayText)); } }
    public string Source { get => _source; set { _source = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayText)); } }
    public string Text { get => _text; set { _text = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayText)); } }
    public double X { get => _x; set { _x = Math.Max(0, Math.Round(value, 1)); OnPropertyChanged(); } }
    public double Y { get => _y; set { _y = Math.Max(0, Math.Round(value, 1)); OnPropertyChanged(); } }
    public double Width { get => _width; set { _width = Math.Max(8, Math.Round(value, 1)); OnPropertyChanged(); } }
    public double Height { get => _height; set { _height = Math.Max(8, Math.Round(value, 1)); OnPropertyChanged(); } }
    public string Fit { get => _fit; set { _fit = value; OnPropertyChanged(); } }
    public double CornerRadius { get => _cornerRadius; set { _cornerRadius = Math.Max(0, Math.Round(value, 1)); OnPropertyChanged(); } }
    public string FontFamily { get => _fontFamily; set { _fontFamily = value; OnPropertyChanged(); } }
    public double FontSize { get => _fontSize; set { _fontSize = Math.Max(1, Math.Round(value, 1)); if (_maxFontSize <= 0) { _maxFontSize = _fontSize; OnPropertyChanged(nameof(MaxFontSize)); } OnPropertyChanged(); } }
    public double MaxFontSize { get => _maxFontSize <= 0 ? FontSize : _maxFontSize; set { _maxFontSize = Math.Max(1, Math.Round(value, 1)); _fontSize = _maxFontSize; OnPropertyChanged(); OnPropertyChanged(nameof(FontSize)); } }
    public double MinFontSize { get => _minFontSize; set { _minFontSize = Math.Max(1, Math.Round(value, 1)); OnPropertyChanged(); } }
    public string FontWeight { get => _fontWeight; set { _fontWeight = value; OnPropertyChanged(); } }
    public string Color { get => _color; set { _color = value; OnPropertyChanged(); } }
    public string Align { get => _align; set { _align = value; OnPropertyChanged(); } }
    public bool AutoFit { get => _autoFit; set { _autoFit = value; OnPropertyChanged(); } }
    public int MaxLines { get => _maxLines; set { _maxLines = Math.Max(0, value); OnPropertyChanged(); } }
    public bool Uppercase { get => _uppercase; set { _uppercase = value; OnPropertyChanged(); } }
    public bool TextShadow { get => _textShadow; set { _textShadow = value; OnPropertyChanged(); } }
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }

    public bool IsImage => string.Equals(Type, "image", StringComparison.OrdinalIgnoreCase);
    public bool IsText => !IsImage;
    public string DisplayText => Source == "CustomText" && !string.IsNullOrWhiteSpace(Text)
        ? Text
        : IsImage ? Source.Replace("Path", string.Empty) : Source;

    public TemplateLayoutField ToLayoutField()
    {
        return new TemplateLayoutField
        {
            Type = Type,
            Source = Source,
            Text = Text,
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            Fit = Fit,
            CornerRadius = CornerRadius,
            FontFamily = FontFamily,
            FontSize = FontSize,
            MaxFontSize = MaxFontSize,
            MinFontSize = MinFontSize,
            FontWeight = FontWeight,
            Color = Color,
            Align = Align,
            AutoFit = AutoFit,
            MaxLines = MaxLines,
            Uppercase = Uppercase,
            TextShadow = TextShadow
        };
    }

    public static TemplateEditorFieldViewModel FromLayoutField(string key, TemplateLayoutField field)
    {
        return new TemplateEditorFieldViewModel
        {
            FieldKey = key,
            Type = field.Type,
            Source = field.Source,
            Text = field.Text,
            X = field.X,
            Y = field.Y,
            Width = field.Width,
            Height = field.Height,
            Fit = field.Fit,
            CornerRadius = field.CornerRadius,
            FontFamily = field.FontFamily,
            FontSize = field.FontSize,
            MaxFontSize = field.MaxFontSize <= 0 ? field.FontSize : field.MaxFontSize,
            MinFontSize = field.MinFontSize <= 0 ? 18 : field.MinFontSize,
            FontWeight = field.FontWeight,
            Color = field.Color,
            Align = field.Align,
            AutoFit = field.AutoFit,
            MaxLines = field.MaxLines,
            Uppercase = field.Uppercase,
            TextShadow = field.TextShadow
        };
    }
}
