using System.Text.Json.Serialization;

namespace SchoolIdManagementSystem.Models;

public sealed class TemplateLayout
{
    public string? TemplateName { get; set; }
    public string? Side { get; set; }
    public string? Orientation { get; set; }
    public IdSizeCm IdSizeCm { get; set; } = new();
    public string? BackgroundImage { get; set; }
    public int OriginalImageWidth { get; set; }
    public int OriginalImageHeight { get; set; }
    public Dictionary<string, TemplateLayoutField> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class IdSizeCm
{
    public double Width { get; set; } = 8.5;
    public double Height { get; set; } = 5.5;
}

public sealed class TemplateLayoutField
{
    public string Type { get; set; } = "text";
    public string Source { get; set; } = string.Empty;
    public List<string> Sources { get; set; } = [];
    public string Separator { get; set; } = " ";
    public string Text { get; set; } = string.Empty;
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public string Fit { get; set; } = "stretch";
    public string FontFamily { get; set; } = "Arial";
    public double FontSize { get; set; } = 18;
    public double MaxFontSize { get; set; }
    public double MinFontSize { get; set; } = 18;
    public string FontWeight { get; set; } = "Regular";
    public string Color { get; set; } = "#000000";
    public string Align { get; set; } = "Left";
    public double CornerRadius { get; set; }
    public bool AutoFit { get; set; }
    public int MaxLines { get; set; }
    public bool Uppercase { get; set; }
    public bool TextShadow { get; set; }

    [JsonIgnore]
    public bool IsImage => string.Equals(Type, "image", StringComparison.OrdinalIgnoreCase);
}
