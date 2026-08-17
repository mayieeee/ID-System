using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class TemplateRendererService
{
    private const int DefaultWidth = 850;
    private const int DefaultHeight = 550;
    internal const int LayoutCacheLimit = 12;
    internal const int BackgroundCacheLimit = 12;
    private static readonly BoundedFileCache<TemplateLayout> LayoutCache = new(LayoutCacheLimit);
    private static readonly BoundedFileCache<BitmapSource> BackgroundCache = new(BackgroundCacheLimit);
    private static long _layoutFileReads;
    private static long _layoutDeserializations;
    private static long _backgroundFileReads;
    private static long _backgroundDecodes;
    private static readonly JsonSerializerOptions LayoutJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static RenderedTemplateResult RenderTemplate(IdTemplate template, Student student)
    {
        var warnings = new List<string>();
        var front = RenderSide(template.FrontImagePath, template.FrontLayoutJsonPath, student, warnings, $"{template.Id}:{template.TemplateName}:Front");
        var back = RenderSide(template.BackImagePath, template.BackLayoutJsonPath, student, warnings, $"{template.Id}:{template.TemplateName}:Back");

        return new RenderedTemplateResult
        {
            FrontImage = front,
            BackImage = back,
            WarningMessage = string.Join(" ", warnings.Distinct())
        };
    }

    public static RenderedTemplateResult RenderTemplateSide(IdTemplate template, Student student, string side)
    {
        return RenderTemplateSideCore(template, student, side, renderOptions: null);
    }

    public static RenderedTemplateResult RenderTemplateSide(
        IdTemplate template,
        Student student,
        string side,
        PrintRenderOptions renderOptions)
    {
        ArgumentNullException.ThrowIfNull(renderOptions);
        return RenderTemplateSideCore(template, student, side, renderOptions);
    }

    private static RenderedTemplateResult RenderTemplateSideCore(
        IdTemplate template,
        Student student,
        string side,
        PrintRenderOptions? renderOptions)
    {
        var warnings = new List<string>();
        BitmapSource? front = null;
        BitmapSource? back = null;

        if (string.Equals(side, "Front", StringComparison.OrdinalIgnoreCase))
        {
            front = RenderSideCore(template.FrontImagePath, template.FrontLayoutJsonPath, student, warnings, $"{template.Id}:{template.TemplateName}:Front", renderOptions);
        }
        else if (string.Equals(side, "Back", StringComparison.OrdinalIgnoreCase))
        {
            back = RenderSideCore(template.BackImagePath, template.BackLayoutJsonPath, student, warnings, $"{template.Id}:{template.TemplateName}:Back", renderOptions);
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(side), side, "Template side must be Front or Back.");
        }

        return new RenderedTemplateResult
        {
            FrontImage = front,
            BackImage = back,
            WarningMessage = string.Join(" ", warnings.Distinct())
        };
    }

    public static bool IsTemplateSidePortrait(IdTemplate template, string side)
    {
        var backgroundPath = string.Equals(side, "Back", StringComparison.OrdinalIgnoreCase)
            ? template.BackImagePath
            : template.FrontImagePath;
        var layoutPath = string.Equals(side, "Back", StringComparison.OrdinalIgnoreCase)
            ? template.BackLayoutJsonPath
            : template.FrontLayoutJsonPath;
        var resolvedPath = ResolvePath(backgroundPath, layoutPath);
        if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
        {
            return false;
        }

        var background = LoadBackgroundBitmap(resolvedPath);
        return background is not null && background.PixelHeight > background.PixelWidth;
    }

    public static TemplateValidationResult ValidateTemplate(IdTemplate template)
    {
        var result = new TemplateValidationResult();
        ValidateLayoutFile(template.FrontLayoutJsonPath, template.FrontImagePath, "Front", result);
        ValidateLayoutFile(template.BackLayoutJsonPath, template.BackImagePath, "Back", result);
        return result;
    }

    public static BitmapSource RenderSide(string backgroundPath, string layoutPath, Student student, List<string>? warnings = null, string debugLabel = "Template")
    {
        return RenderSideCore(backgroundPath, layoutPath, student, warnings, debugLabel, renderOptions: null);
    }

    private static BitmapSource RenderSideCore(
        string backgroundPath,
        string layoutPath,
        Student student,
        List<string>? warnings,
        string debugLabel,
        PrintRenderOptions? renderOptions)
    {
        var validation = new TemplateValidationResult();
        var layout = LoadLayout(layoutPath, validation, "Template");
        var resolvedBackgroundPath = ResolvePath(backgroundPath, layoutPath);
        var resolvedLayoutPath = ResolvePath(layoutPath, Environment.CurrentDirectory);
        if (string.IsNullOrWhiteSpace(resolvedBackgroundPath) || !File.Exists(resolvedBackgroundPath))
        {
            validation.AddError($"Template image was not found. Please check the template file path. Path: {backgroundPath}");
        }

        if (layout is not null)
        {
            ValidateLayout(layout, layoutPath, "Template", validation);
        }

        Debug.WriteLine(
            $"Template render [{debugLabel}] image='{resolvedBackgroundPath}' layout='{resolvedLayoutPath}' " +
            $"layoutModified='{(File.Exists(resolvedLayoutPath) ? File.GetLastWriteTime(resolvedLayoutPath).ToString("O") : "missing")}' " +
            $"fields='{layout?.Fields.Count ?? 0}' valid='{validation.IsValid}'");

        if (!validation.IsValid)
        {
            warnings?.Add(validation.Message);
            return RenderErrorImage(validation.Message);
        }

        foreach (var warning in validation.Warnings)
        {
            warnings?.Add(warning);
        }

        var background = LoadBackgroundBitmap(resolvedBackgroundPath);
        var designWidth = background?.PixelWidth ?? DefaultWidth;
        var designHeight = background?.PixelHeight ?? DefaultHeight;
        var renderGeometry = CreateRenderGeometry(designWidth, designHeight, renderOptions);

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(renderGeometry.ScaleX, renderGeometry.ScaleY));
            if (background is not null)
            {
                context.DrawImage(background, new Rect(0, 0, designWidth, designHeight));
            }
            else
            {
                context.DrawRectangle(Brushes.White, new Pen(Brushes.LightGray, 2), new Rect(0, 0, designWidth, designHeight));
            }

            foreach (var field in layout!.Fields.Values)
            {
                if (field.IsImage)
                {
                    DrawImageField(context, field, student, layoutPath, warnings);
                    continue;
                }

                DrawTextField(context, field, student);
            }

            context.Pop();
        }

        var bitmap = new RenderTargetBitmap(
            renderGeometry.PixelWidth,
            renderGeometry.PixelHeight,
            renderGeometry.Dpi,
            renderGeometry.Dpi,
            PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static TemplateRenderGeometry CreateRenderGeometry(
        int designWidth,
        int designHeight,
        PrintRenderOptions? renderOptions)
    {
        if (renderOptions is null)
        {
            return new TemplateRenderGeometry(
                designWidth,
                designHeight,
                PhysicalUnitConverter.DipsPerInch,
                1.0,
                1.0);
        }

        if (renderOptions.Dpi <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(renderOptions), "Render DPI must be greater than zero.");
        }

        var isPortrait = designHeight > designWidth;
        var widthMillimeters = isPortrait
            ? PrintLayoutService.CardShortEdgeMillimeters
            : PrintLayoutService.CardLongEdgeMillimeters;
        var heightMillimeters = isPortrait
            ? PrintLayoutService.CardLongEdgeMillimeters
            : PrintLayoutService.CardShortEdgeMillimeters;
        var widthDips = PhysicalUnitConverter.MillimetersToDips(widthMillimeters);
        var heightDips = PhysicalUnitConverter.MillimetersToDips(heightMillimeters);

        return new TemplateRenderGeometry(
            PhysicalUnitConverter.MillimetersToPixels(widthMillimeters, renderOptions.Dpi),
            PhysicalUnitConverter.MillimetersToPixels(heightMillimeters, renderOptions.Dpi),
            renderOptions.Dpi,
            widthDips / designWidth,
            heightDips / designHeight);
    }

    private static void ValidateLayoutFile(string layoutPath, string backgroundPath, string sideName, TemplateValidationResult result)
    {
        var layout = LoadLayout(layoutPath, result, sideName);
        var resolvedBackgroundPath = ResolvePath(backgroundPath, layoutPath);
        if (string.IsNullOrWhiteSpace(resolvedBackgroundPath) || !File.Exists(resolvedBackgroundPath))
        {
            result.AddError($"{sideName}: Template image was not found. Please check the template file path. Path: {backgroundPath}");
        }

        if (layout is not null)
        {
            ValidateLayout(layout, layoutPath, sideName, result);
        }
    }

    private static TemplateLayout? LoadLayout(string layoutPath, TemplateValidationResult result, string sideName)
    {
        var resolvedLayoutPath = ResolvePath(layoutPath, Environment.CurrentDirectory);
        if (string.IsNullOrWhiteSpace(resolvedLayoutPath) || !File.Exists(resolvedLayoutPath))
        {
            result.AddError($"{sideName}: Template layout JSON was not found. Please create or select a valid layout file. Path: {layoutPath}");
            return null;
        }

        try
        {
            return LayoutCache.GetOrLoad(resolvedLayoutPath, path =>
            {
                Interlocked.Increment(ref _layoutFileReads);
                var json = File.ReadAllText(path);
                Interlocked.Increment(ref _layoutDeserializations);
                return JsonSerializer.Deserialize<TemplateLayout>(json, LayoutJsonOptions)
                       ?? throw new JsonException("Layout JSON is empty or invalid.");
            });
        }
        catch (JsonException ex)
        {
            result.AddError($"{sideName}: layout JSON cannot be read. {ex.Message}");
            return null;
        }
        catch (IOException ex)
        {
            result.AddError($"{sideName}: layout JSON cannot be opened. {ex.Message}");
            return null;
        }
    }

    private static void ValidateLayout(TemplateLayout layout, string layoutPath, string sideName, TemplateValidationResult result)
    {
        if (layout.Fields.Count == 0)
        {
            result.AddError($"{sideName}: layout JSON has no fields.");
            return;
        }

        if (!string.IsNullOrWhiteSpace(layout.BackgroundImage))
        {
            var backgroundFromJson = ResolvePath(layout.BackgroundImage, layoutPath);
            if (string.IsNullOrWhiteSpace(backgroundFromJson) || !File.Exists(backgroundFromJson))
            {
                result.AddWarning($"{sideName}: JSON backgroundImage was not found. The template database image path will be used.");
            }
        }

        foreach (var (fieldName, field) in layout.Fields)
        {
            ValidateField(fieldName, field, sideName, result);
        }
    }

    private static void ValidateField(string fieldName, TemplateLayoutField field, string sideName, TemplateValidationResult result)
    {
        if (string.IsNullOrWhiteSpace(field.Type))
        {
            result.AddError($"{sideName}: field '{fieldName}' is missing type.");
        }
        else if (!field.IsImage && !string.Equals(field.Type, "text", StringComparison.OrdinalIgnoreCase))
        {
            result.AddError($"{sideName}: field '{fieldName}' has invalid type '{field.Type}'. Use 'text' or 'image'.");
        }

        if (string.IsNullOrWhiteSpace(field.Source) && field.Sources.Count == 0)
        {
            result.AddError($"{sideName}: field '{fieldName}' is missing source.");
        }
        else if (string.Equals(field.Source, "CustomText", StringComparison.OrdinalIgnoreCase))
        {
            // CustomText is supplied by the layout itself, not by the Student model.
        }
        else if (!string.IsNullOrWhiteSpace(field.Source) &&
                 typeof(Student).GetProperty(field.Source, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance) is null)
        {
            result.AddError($"{sideName}: field '{fieldName}' uses unknown student source '{field.Source}'.");
        }
        else
        {
            foreach (var source in field.Sources.Where(source => typeof(Student).GetProperty(source, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance) is null))
            {
                result.AddError($"{sideName}: field '{fieldName}' uses unknown student source '{source}'.");
            }
        }

        if (field.X < 0 || field.Y < 0)
        {
            result.AddError($"{sideName}: field '{fieldName}' has invalid x/y values. X and Y must be 0 or higher.");
        }

        if (field.Width <= 0 || field.Height <= 0)
        {
            result.AddError($"{sideName}: field '{fieldName}' must have width and height greater than 0.");
        }

        if (!field.IsImage && field.FontSize <= 0)
        {
            result.AddError($"{sideName}: text field '{fieldName}' must have fontSize greater than 0.");
        }

        if (!field.IsImage && field.MinFontSize < 0)
        {
            result.AddError($"{sideName}: text field '{fieldName}' must have minFontSize 0 or higher.");
        }
    }

    private static void DrawImageField(DrawingContext context, TemplateLayoutField field, Student student, string layoutPath, List<string>? warnings)
    {
        var imagePath = GetFieldValue(student, field.Source);
        if (string.Equals(field.Source, "PhotoProcessedPath", StringComparison.OrdinalIgnoreCase))
        {
            imagePath = !string.IsNullOrWhiteSpace(student.PhotoProcessedPath)
                ? student.PhotoProcessedPath
                : student.PhotoOriginalPath;

            if (string.IsNullOrWhiteSpace(student.PhotoProcessedPath) && !string.IsNullOrWhiteSpace(student.PhotoOriginalPath))
            {
                warnings?.Add("This student has no processed photo. Original photo is being used as fallback.");
            }
            else if (string.IsNullOrWhiteSpace(imagePath))
            {
                warnings?.Add("This student has no photo.");
            }
        }

        var bitmap = LoadDynamicBitmap(ResolvePath(imagePath, layoutPath));
        var rect = new Rect(field.X, field.Y, field.Width, field.Height);
        if (bitmap is not null)
        {
            context.PushClip(new RectangleGeometry(rect, field.CornerRadius, field.CornerRadius));
            DrawImageWithFit(context, bitmap, rect, field.Fit);
            context.Pop();
            return;
        }

        if (string.Equals(field.Source, "SignaturePath", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (string.Equals(field.Source, "PhotoProcessedPath", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        context.DrawRectangle(Brushes.WhiteSmoke, new Pen(Brushes.Gray, 1), rect);
        DrawCenteredText(context, "No Photo", rect, 16, Brushes.Gray);
    }

    private static void DrawTextField(DrawingContext context, TemplateLayoutField field, Student student)
    {
        var value = GetFieldValue(student, field);
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (field.Uppercase)
        {
            value = value.ToUpperInvariant();
        }

        var brush = new SolidColorBrush(ParseColor(field.Color));
        var typeface = new Typeface(
            new FontFamily(field.FontFamily),
            FontStyles.Normal,
            string.Equals(field.FontWeight, "Bold", StringComparison.OrdinalIgnoreCase) ? FontWeights.Bold : FontWeights.Regular,
            FontStretches.Normal);

        var maxFontSize = field.MaxFontSize > 0 ? field.MaxFontSize : field.FontSize;
        var minFontSize = field.MinFontSize > 0 ? Math.Min(field.MinFontSize, maxFontSize) : Math.Min(18, maxFontSize);
        var effectiveFontSize = maxFontSize;
        var text = CreateFormattedText(value, typeface, effectiveFontSize, brush, field);
        if (field.AutoFit)
        {
            while (!TextFits(value, typeface, effectiveFontSize, brush, field) && effectiveFontSize > minFontSize)
            {
                effectiveFontSize = Math.Max(minFontSize, effectiveFontSize - 1);
                text = CreateFormattedText(value, typeface, effectiveFontSize, brush, field);
            }
        }
        else
        {
            effectiveFontSize = field.FontSize;
            text = CreateFormattedText(value, typeface, effectiveFontSize, brush, field);
        }

        if (!TextFits(value, typeface, effectiveFontSize, brush, field))
        {
            text.Trimming = TextTrimming.CharacterEllipsis;
        }

        if (field.TextShadow)
        {
            var shadowBrush = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0));
            var shadowText = CreateFormattedText(value, typeface, effectiveFontSize, shadowBrush, field);
            context.DrawText(shadowText, new Point(field.X + 2, field.Y + 2));
        }

        context.DrawText(text, new Point(field.X, field.Y));
    }

    private static FormattedText CreateFormattedText(string value, Typeface typeface, double fontSize, Brush brush, TemplateLayoutField field)
    {
        var maxTextHeight = field.Height;
        if (field.MaxLines > 0)
        {
            maxTextHeight = Math.Min(field.Height, fontSize * 1.35 * field.MaxLines);
        }

        return new FormattedText(
            value,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            fontSize,
            brush,
            1.25)
        {
            MaxTextWidth = field.Width,
            MaxTextHeight = maxTextHeight,
            TextAlignment = ParseAlignment(field.Align)
        };
    }

    private static bool TextFits(string value, Typeface typeface, double fontSize, Brush brush, TemplateLayoutField field)
    {
        if (field.MaxLines == 1)
        {
            var singleLine = new FormattedText(
                value,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                brush,
                1.25);

            return singleLine.WidthIncludingTrailingWhitespace <= field.Width && singleLine.Height <= field.Height;
        }

        var text = CreateFormattedText(value, typeface, fontSize, brush, field);
        return text.Height <= field.Height && text.MinWidth <= field.Width;
    }

    private static void DrawCenteredText(DrawingContext context, string text, Rect rect, double fontSize, Brush brush)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Arial"),
            fontSize,
            brush,
            1.25)
        {
            TextAlignment = TextAlignment.Center,
            MaxTextWidth = rect.Width
        };

        context.DrawText(formatted, new Point(rect.X, rect.Y + (rect.Height - formatted.Height) / 2));
    }

    private static string? GetFieldValue(Student student, string source)
    {
        var property = typeof(Student).GetProperty(source, BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Instance);
        return property?.GetValue(student)?.ToString();
    }

    private static string? GetFieldValue(Student student, TemplateLayoutField field)
    {
        if (string.Equals(field.Source, "CustomText", StringComparison.OrdinalIgnoreCase))
        {
            return field.Text;
        }

        if (field.Sources.Count > 0)
        {
            var values = field.Sources
                .Select(source => GetFieldValue(student, source))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim())
                .ToList();

            return values.Count == 0 ? null : string.Join(field.Separator, values);
        }

        return GetFieldValue(student, field.Source);
    }

    private static void DrawImageWithFit(DrawingContext context, BitmapSource bitmap, Rect targetRect, string fit)
    {
        if (string.Equals(fit, "contain", StringComparison.OrdinalIgnoreCase))
        {
            var containScale = Math.Min(targetRect.Width / bitmap.PixelWidth, targetRect.Height / bitmap.PixelHeight);
            var containWidth = bitmap.PixelWidth * containScale;
            var containHeight = bitmap.PixelHeight * containScale;
            var containX = targetRect.X + ((targetRect.Width - containWidth) / 2);
            var containY = targetRect.Y + ((targetRect.Height - containHeight) / 2);
            context.DrawImage(bitmap, new Rect(containX, containY, containWidth, containHeight));
            return;
        }

        if (!string.Equals(fit, "cover", StringComparison.OrdinalIgnoreCase))
        {
            context.DrawImage(bitmap, targetRect);
            return;
        }

        var scale = Math.Max(targetRect.Width / bitmap.PixelWidth, targetRect.Height / bitmap.PixelHeight);
        var width = bitmap.PixelWidth * scale;
        var height = bitmap.PixelHeight * scale;
        var x = targetRect.X + ((targetRect.Width - width) / 2);
        var y = targetRect.Y + ((targetRect.Height - height) / 2);
        context.DrawImage(bitmap, new Rect(x, y, width, height));
    }

    private static BitmapSource? LoadBackgroundBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        return BackgroundCache.GetOrLoad(path, static canonicalPath =>
        {
            Interlocked.Increment(ref _backgroundFileReads);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            using var stream = File.Open(canonicalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            Interlocked.Increment(ref _backgroundDecodes);
            return image;
        });
    }

    private static BitmapImage? LoadDynamicBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static void InvalidateTemplateAssets(params string?[] paths)
    {
        foreach (var path in paths.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            foreach (var candidate in ResolveInvalidationCandidates(path!))
            {
                LayoutCache.Invalidate(candidate);
                BackgroundCache.Invalidate(candidate);
            }
        }
    }

    internal static TemplateRendererCacheMetrics GetCacheMetricsForTests()
    {
        return new TemplateRendererCacheMetrics(
            Interlocked.Read(ref _layoutFileReads),
            Interlocked.Read(ref _layoutDeserializations),
            Interlocked.Read(ref _backgroundFileReads),
            Interlocked.Read(ref _backgroundDecodes),
            LayoutCache.Count,
            BackgroundCache.Count);
    }

    internal static void ResetCachesForTests()
    {
        LayoutCache.Clear();
        BackgroundCache.Clear();
        Interlocked.Exchange(ref _layoutFileReads, 0);
        Interlocked.Exchange(ref _layoutDeserializations, 0);
        Interlocked.Exchange(ref _backgroundFileReads, 0);
        Interlocked.Exchange(ref _backgroundDecodes, 0);
    }

    internal static void ClearCacheEntriesForTests()
    {
        LayoutCache.Clear();
        BackgroundCache.Clear();
    }

    private static IEnumerable<string> ResolveInvalidationCandidates(string path)
    {
        if (Path.IsPathRooted(path))
        {
            yield return Path.GetFullPath(path);
            yield break;
        }

        yield return Path.GetFullPath(Path.Combine(DatabaseService.DatabaseDirectory, path));
        yield return Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, path));
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, path));
    }

    private static string? ResolvePath(string? path, string referencePath)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
        {
            return path;
        }

        var candidates = new List<string>();
        var layoutDirectory = Path.GetDirectoryName(referencePath);
        if (!string.IsNullOrWhiteSpace(layoutDirectory))
        {
            candidates.Add(Path.Combine(layoutDirectory, path));
        }

        candidates.Add(Path.Combine(DatabaseService.DatabaseDirectory, path));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, path));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, path));

        return candidates.FirstOrDefault(File.Exists) ?? candidates.FirstOrDefault();
    }

    private static Color ParseColor(string value)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }
        catch
        {
            return Colors.Black;
        }
    }

    private static TextAlignment ParseAlignment(string align)
    {
        return align.ToLowerInvariant() switch
        {
            "center" => TextAlignment.Center,
            "right" => TextAlignment.Right,
            _ => TextAlignment.Left
        };
    }

    private static BitmapSource RenderErrorImage(string message)
    {
        var width = DefaultWidth;
        var height = DefaultHeight;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, new Pen(Brushes.IndianRed, 3), new Rect(0, 0, width, height));
            var formatted = new FormattedText(
                $"Template layout error:\n{message}",
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface("Arial"),
                24,
                Brushes.DarkRed,
                1.25)
            {
                MaxTextWidth = width - 80,
                MaxTextHeight = height - 80
            };

            context.DrawText(formatted, new Point(40, 40));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}

internal sealed record TemplateRendererCacheMetrics(
    long LayoutFileReads,
    long LayoutDeserializations,
    long BackgroundFileReads,
    long BackgroundDecodes,
    int LayoutEntries,
    int BackgroundEntries);

internal sealed record TemplateRenderGeometry(
    int PixelWidth,
    int PixelHeight,
    double Dpi,
    double ScaleX,
    double ScaleY);
