using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Services;

public static class TemplateService
{
    public static void AddTemplate(
        string templateName,
        string? templateCategory,
        string frontImagePath,
        string backImagePath,
        string frontLayoutJsonPath,
        string backLayoutJsonPath,
        bool isDefault,
        string? createdAt = null)
    {
        var now = createdAt ?? DateTime.UtcNow.ToString("O");

        if (isDefault)
        {
            DatabaseService.ExecuteNonQuery("UPDATE Templates SET IsDefault = 0;");
        }

        DatabaseService.ExecuteNonQuery(
            """
            INSERT INTO Templates (
                TemplateName, TemplateCategory, FrontImagePath, BackImagePath,
                FrontLayoutJsonPath, BackLayoutJsonPath, IsDefault, IsActive, CreatedAt, UpdatedAt
            )
            VALUES (
                @TemplateName, @TemplateCategory, @FrontImagePath, @BackImagePath,
                @FrontLayoutJsonPath, @BackLayoutJsonPath, @IsDefault, 1, @CreatedAt, @UpdatedAt
            );
            """,
            DatabaseService.Parameter("@TemplateName", templateName),
            DatabaseService.Parameter("@TemplateCategory", templateCategory),
            DatabaseService.Parameter("@FrontImagePath", frontImagePath),
            DatabaseService.Parameter("@BackImagePath", backImagePath),
            DatabaseService.Parameter("@FrontLayoutJsonPath", frontLayoutJsonPath),
            DatabaseService.Parameter("@BackLayoutJsonPath", backLayoutJsonPath),
            DatabaseService.Parameter("@IsDefault", isDefault ? 1 : 0),
            DatabaseService.Parameter("@CreatedAt", now),
            DatabaseService.Parameter("@UpdatedAt", now));
        AuditLogService.Record("TemplateCreated", "Template", AuditLogService.ResultSuccess, "Template record created.", "Template", templateName);
    }

    public static void AddTemplate(IdTemplate template)
    {
        AddTemplate(
            template.TemplateName,
            template.TemplateCategory,
            template.FrontImagePath,
            template.BackImagePath,
            template.FrontLayoutJsonPath,
            template.BackLayoutJsonPath,
            template.IsDefault == 1);
    }

    public static IdTemplate AddFixedTemplateFromImages(
        string templateName,
        string frontImageSourcePath,
        string backImageSourcePath,
        string orientation,
        double idWidthCm,
        double idHeightCm,
        bool isDefault)
    {
        AppStorageService.EnsureStorageFolders();

        var safeName = SanitizeFileName(templateName.Trim().Replace(' ', '_').ToLowerInvariant());
        var frontImageFileName = $"{safeName}_front{Path.GetExtension(frontImageSourcePath).ToLowerInvariant()}";
        var backImageFileName = $"{safeName}_back{Path.GetExtension(backImageSourcePath).ToLowerInvariant()}";
        var frontLayoutFileName = $"{safeName}_front_layout.json";
        var backLayoutFileName = $"{safeName}_back_layout.json";

        var frontImagePath = Path.Combine(AppStorageService.TemplateDirectory, frontImageFileName);
        var backImagePath = Path.Combine(AppStorageService.TemplateDirectory, backImageFileName);
        var frontLayoutPath = Path.Combine(AppStorageService.TemplateLayoutDirectory, frontLayoutFileName);
        var backLayoutPath = Path.Combine(AppStorageService.TemplateLayoutDirectory, backLayoutFileName);

        File.Copy(frontImageSourcePath, frontImagePath, overwrite: true);
        File.Copy(backImageSourcePath, backImagePath, overwrite: true);

        var relativeFrontImage = $"Templates/{frontImageFileName}";
        var relativeBackImage = $"Templates/{backImageFileName}";
        var relativeFrontLayout = $"TemplateLayouts/{frontLayoutFileName}";
        var relativeBackLayout = $"TemplateLayouts/{backLayoutFileName}";

        WriteBlankLayout(frontLayoutPath, $"{templateName.Trim()} Front", "Front", orientation, idWidthCm, idHeightCm, relativeFrontImage);
        WriteBlankLayout(backLayoutPath, $"{templateName.Trim()} Back", "Back", orientation, idWidthCm, idHeightCm, relativeBackImage);
        TemplateRendererService.InvalidateTemplateAssets(frontImagePath, backImagePath, frontLayoutPath, backLayoutPath);

        var existing = GetAllTemplates()
            .FirstOrDefault(template => string.Equals(template.TemplateName, templateName.Trim(), StringComparison.OrdinalIgnoreCase));

        if (isDefault)
        {
            DatabaseService.ExecuteNonQuery("UPDATE Templates SET IsDefault = 0;");
        }

        var now = DateTime.UtcNow.ToString("O");
        if (existing is null)
        {
            AddTemplate(templateName.Trim(), "Student ID", relativeFrontImage, relativeBackImage, relativeFrontLayout, relativeBackLayout, isDefault, now);
        }
        else
        {
            DatabaseService.ExecuteNonQuery(
                """
                UPDATE Templates
                SET TemplateCategory = 'Student ID',
                    FrontImagePath = @FrontImagePath,
                    BackImagePath = @BackImagePath,
                    FrontLayoutJsonPath = @FrontLayoutJsonPath,
                    BackLayoutJsonPath = @BackLayoutJsonPath,
                    IsDefault = @IsDefault,
                    IsActive = 1,
                    UpdatedAt = @UpdatedAt
                WHERE Id = @Id;
                """,
                DatabaseService.Parameter("@FrontImagePath", relativeFrontImage),
                DatabaseService.Parameter("@BackImagePath", relativeBackImage),
                DatabaseService.Parameter("@FrontLayoutJsonPath", relativeFrontLayout),
                DatabaseService.Parameter("@BackLayoutJsonPath", relativeBackLayout),
                DatabaseService.Parameter("@IsDefault", isDefault ? 1 : existing.IsDefault),
                DatabaseService.Parameter("@UpdatedAt", now),
                DatabaseService.Parameter("@Id", existing.Id));
            AuditLogService.Record("TemplateEdited", "Template", AuditLogService.ResultSuccess, "Template image/layout files updated.", "Template", existing.Id.ToString());
        }

        return GetAllTemplates().First(template => string.Equals(template.TemplateName, templateName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static List<IdTemplate> GetActiveTemplates()
    {
        return QueryTemplates("SELECT * FROM Templates WHERE IsActive = 1 ORDER BY IsDefault DESC, TemplateName;");
    }

    public static List<IdTemplate> GetAllTemplates()
    {
        return QueryTemplates("SELECT * FROM Templates ORDER BY IsActive DESC, IsDefault DESC, TemplateName;");
    }

    public static IdTemplate? GetDefaultTemplate()
    {
        return QueryTemplates("SELECT * FROM Templates WHERE IsActive = 1 ORDER BY IsDefault DESC, TemplateName LIMIT 1;").FirstOrDefault();
    }

    public static void SetDefaultTemplate(int templateId)
    {
        DatabaseService.ExecuteNonQuery("UPDATE Templates SET IsDefault = 0;");
        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Templates
            SET IsDefault = 1,
                IsActive = 1,
                UpdatedAt = @UpdatedAt
            WHERE Id = @Id;
            """,
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Id", templateId));
        AuditLogService.Record("TemplateSetDefault", "Template", AuditLogService.ResultSuccess, "Template set as default.", "Template", templateId.ToString());
    }

    public static void ArchiveTemplate(int templateId)
    {
        DatabaseService.ExecuteNonQuery(
            """
            UPDATE Templates
            SET IsActive = 0,
                IsDefault = 0,
                UpdatedAt = @UpdatedAt
            WHERE Id = @Id;
            """,
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Id", templateId));
        AuditLogService.Record("TemplateArchived", "Template", AuditLogService.ResultSuccess, "Template archived.", "Template", templateId.ToString());
    }

    public static void UpsertTemplateSide(
        string templateName,
        string? templateCategory,
        string side,
        string imagePath,
        string layoutJsonPath,
        bool isDefault)
    {
        var existing = GetAllTemplates()
            .FirstOrDefault(template => string.Equals(template.TemplateName, templateName, StringComparison.OrdinalIgnoreCase));

        if (isDefault)
        {
            DatabaseService.ExecuteNonQuery("UPDATE Templates SET IsDefault = 0;");
        }

        var isFront = string.Equals(side, "Front", StringComparison.OrdinalIgnoreCase);
        var now = DateTime.UtcNow.ToString("O");

        if (existing is null)
        {
            AddTemplate(
                templateName,
                templateCategory,
                isFront ? imagePath : string.Empty,
                isFront ? string.Empty : imagePath,
                isFront ? layoutJsonPath : string.Empty,
                isFront ? string.Empty : layoutJsonPath,
                isDefault,
                now);
            return;
        }

        DatabaseService.ExecuteNonQuery(
            $"""
            UPDATE Templates
            SET TemplateCategory = @TemplateCategory,
                {(isFront ? "FrontImagePath" : "BackImagePath")} = @ImagePath,
                {(isFront ? "FrontLayoutJsonPath" : "BackLayoutJsonPath")} = @LayoutPath,
                IsDefault = @IsDefault,
                IsActive = 1,
                UpdatedAt = @UpdatedAt
            WHERE Id = @Id;
            """,
            DatabaseService.Parameter("@TemplateCategory", templateCategory),
            DatabaseService.Parameter("@ImagePath", imagePath),
            DatabaseService.Parameter("@LayoutPath", layoutJsonPath),
            DatabaseService.Parameter("@IsDefault", isDefault ? 1 : existing.IsDefault),
            DatabaseService.Parameter("@UpdatedAt", now),
            DatabaseService.Parameter("@Id", existing.Id));
        AuditLogService.Record("TemplateEdited", "Template", AuditLogService.ResultSuccess, $"{side} template side updated.", "Template", existing.Id.ToString());
    }

    public static void UpdateTemplateSideById(
        int templateId,
        string? templateCategory,
        string side,
        string imagePath,
        string layoutJsonPath,
        bool isDefault)
    {
        if (isDefault)
        {
            DatabaseService.ExecuteNonQuery("UPDATE Templates SET IsDefault = 0;");
        }

        var isFront = string.Equals(side, "Front", StringComparison.OrdinalIgnoreCase);
        DatabaseService.ExecuteNonQuery(
            $"""
            UPDATE Templates
            SET TemplateCategory = @TemplateCategory,
                {(isFront ? "FrontImagePath" : "BackImagePath")} = @ImagePath,
                {(isFront ? "FrontLayoutJsonPath" : "BackLayoutJsonPath")} = @LayoutPath,
                IsDefault = @IsDefault,
                IsActive = 1,
                UpdatedAt = @UpdatedAt
            WHERE Id = @Id;
            """,
            DatabaseService.Parameter("@TemplateCategory", templateCategory),
            DatabaseService.Parameter("@ImagePath", imagePath),
            DatabaseService.Parameter("@LayoutPath", layoutJsonPath),
            DatabaseService.Parameter("@IsDefault", isDefault ? 1 : GetTemplateById(templateId)?.IsDefault ?? 0),
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@Id", templateId));
        AuditLogService.Record("TemplateEdited", "Template", AuditLogService.ResultSuccess, $"{side} template side updated.", "Template", templateId.ToString());
    }

    public static IdTemplate? GetTemplateByName(string templateName)
    {
        return GetAllTemplates()
            .FirstOrDefault(template => string.Equals(template.TemplateName, templateName, StringComparison.OrdinalIgnoreCase));
    }

    public static IdTemplate? GetTemplateById(int templateId)
    {
        return QueryTemplates("SELECT * FROM Templates WHERE Id = @Id LIMIT 1;", DatabaseService.Parameter("@Id", templateId)).FirstOrDefault();
    }

    public static string ImportTemplateAsset(string sourcePath, string destinationDirectory, string preferredFileName)
    {
        AppStorageService.EnsureStorageFolders();
        Directory.CreateDirectory(destinationDirectory);
        var extension = Path.GetExtension(sourcePath);
        var cleanFileName = SanitizeFileName(Path.GetFileNameWithoutExtension(preferredFileName)) + extension.ToLowerInvariant();
        var destinationPath = Path.Combine(destinationDirectory, cleanFileName);
        File.Copy(sourcePath, destinationPath, overwrite: true);
        TemplateRendererService.InvalidateTemplateAssets(destinationPath);
        return destinationPath;
    }

    public static void EnsureBuiltInTemplateFiles()
    {
        AppStorageService.EnsureStorageFolders();

        SyncProjectTemplateAsset(Path.Combine("Templates", "proposed_front.png"), AppStorageService.TemplateDirectory, "proposed_front.png", overwrite: false);
        SyncProjectTemplateAsset(Path.Combine("Templates", "proposed_back.png"), AppStorageService.TemplateDirectory, "proposed_back.png", overwrite: false);
        SyncProjectTemplateAsset(Path.Combine("TemplateLayouts", "proposed_front_layout.json"), AppStorageService.TemplateLayoutDirectory, "proposed_front_layout.json", overwrite: false);
        SyncProjectTemplateAsset(Path.Combine("TemplateLayouts", "proposed_back_layout.json"), AppStorageService.TemplateLayoutDirectory, "proposed_back_layout.json", overwrite: false);

        CreateTemplateImage(Path.Combine(AppStorageService.TemplateDirectory, "current_front.png"), "TEMPLATE FRONT", "#EAF4FF");
        CreateTemplateImage(Path.Combine(AppStorageService.TemplateDirectory, "current_back.png"), "CURRENT BACK", "#F7FBFF");

        CreateLayout(Path.Combine(AppStorageService.TemplateLayoutDirectory, "current_front_layout.json"), "Current Front Template");
        CreateLayout(Path.Combine(AppStorageService.TemplateLayoutDirectory, "current_back_layout.json"), "Current Back Template", back: true);

        var hasDefaultTemplate = HasDefaultTemplate();
        RepairBuiltInTemplateRecord("Current Template", "current", isDefault: false);
        RepairBuiltInTemplateRecord("Proposed Template", "proposed", isDefault: !hasDefaultTemplate);

        var proposedTemplate = GetAllTemplates()
            .FirstOrDefault(template => string.Equals(template.TemplateName, "Proposed Template", StringComparison.OrdinalIgnoreCase));
        if (proposedTemplate is not null && string.IsNullOrWhiteSpace(SettingsService.GetSetting("DefaultTemplateId")))
        {
            SettingsService.SetSetting("DefaultTemplateId", proposedTemplate.Id.ToString());
        }
    }

    public static IdTemplate CreateBuiltInTemplate(string templateName, string category, bool isDefault)
    {
        var prefix = templateName.StartsWith("Current", StringComparison.OrdinalIgnoreCase) ? "current" : "proposed";
        return new IdTemplate
        {
            TemplateName = templateName,
            TemplateCategory = category,
            FrontImagePath = $"Templates/{prefix}_front.png",
            BackImagePath = $"Templates/{prefix}_back.png",
            FrontLayoutJsonPath = $"TemplateLayouts/{prefix}_front_layout.json",
            BackLayoutJsonPath = $"TemplateLayouts/{prefix}_back_layout.json",
            IsDefault = isDefault ? 1 : 0,
            IsActive = 1
        };
    }

    private static List<IdTemplate> QueryTemplates(string sql, params Microsoft.Data.Sqlite.SqliteParameter[] parameters)
    {
        var templates = new List<IdTemplate>();

        using var connection = DatabaseService.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parameters);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            templates.Add(new IdTemplate
            {
                Id = reader.GetInt32(reader.GetOrdinal("Id")),
                TemplateName = ReadString(reader, "TemplateName") ?? string.Empty,
                TemplateCategory = ReadString(reader, "TemplateCategory"),
                FrontImagePath = ReadString(reader, "FrontImagePath") ?? string.Empty,
                BackImagePath = ReadString(reader, "BackImagePath") ?? string.Empty,
                FrontLayoutJsonPath = ReadString(reader, "FrontLayoutJsonPath") ?? string.Empty,
                BackLayoutJsonPath = ReadString(reader, "BackLayoutJsonPath") ?? string.Empty,
                IsDefault = reader.GetInt32(reader.GetOrdinal("IsDefault")),
                IsActive = reader.GetInt32(reader.GetOrdinal("IsActive")),
                CreatedAt = ReadString(reader, "CreatedAt"),
                UpdatedAt = ReadString(reader, "UpdatedAt")
            });
        }

        return templates;
    }

    private static void CreateTemplateImage(string path, string label, string backgroundColor)
    {
        if (File.Exists(path))
        {
            return;
        }

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var background = (Color)ColorConverter.ConvertFromString(backgroundColor);
            context.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, 850, 550));
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(37, 99, 235)), 8), new Rect(12, 12, 826, 526));
            context.DrawText(
                new FormattedText(
                    label,
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Arial"),
                    42,
                    Brushes.DarkBlue,
                    1.25),
                new Point(270, 48));
        }

        var bitmap = new RenderTargetBitmap(850, 550, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void RepairBuiltInTemplateRecord(string templateName, string prefix, bool isDefault)
    {
        var existingTemplate = GetTemplateByName(templateName);
        var updated = DatabaseService.ExecuteNonQuery(
            """
            UPDATE Templates
            SET TemplateCategory = @TemplateCategory,
                FrontImagePath = @FrontImagePath,
                BackImagePath = @BackImagePath,
                FrontLayoutJsonPath = @FrontLayoutJsonPath,
                BackLayoutJsonPath = @BackLayoutJsonPath,
                IsDefault = @IsDefault,
                IsActive = 1,
                UpdatedAt = @UpdatedAt
            WHERE TemplateName = @TemplateName;
            """,
            DatabaseService.Parameter("@TemplateCategory", prefix.Equals("proposed", StringComparison.OrdinalIgnoreCase) ? "Student ID" : "Built-in Fixed Template"),
            DatabaseService.Parameter("@FrontImagePath", $"Templates/{prefix}_front.png"),
            DatabaseService.Parameter("@BackImagePath", $"Templates/{prefix}_back.png"),
            DatabaseService.Parameter("@FrontLayoutJsonPath", $"TemplateLayouts/{prefix}_front_layout.json"),
            DatabaseService.Parameter("@BackLayoutJsonPath", $"TemplateLayouts/{prefix}_back_layout.json"),
            DatabaseService.Parameter("@IsDefault", isDefault ? 1 : existingTemplate?.IsDefault ?? 0),
            DatabaseService.Parameter("@UpdatedAt", DateTime.UtcNow.ToString("O")),
            DatabaseService.Parameter("@TemplateName", templateName));

        if (updated > 0)
        {
            return;
        }

        AddTemplate(
            templateName,
            prefix.Equals("proposed", StringComparison.OrdinalIgnoreCase) ? "Student ID" : "Built-in Fixed Template",
            $"Templates/{prefix}_front.png",
            $"Templates/{prefix}_back.png",
            $"TemplateLayouts/{prefix}_front_layout.json",
            $"TemplateLayouts/{prefix}_back_layout.json",
            isDefault);
    }

    private static void SyncProjectTemplateAsset(string relativeSourcePath, string destinationDirectory, string destinationFileName, bool overwrite)
    {
        var sourcePath = Path.Combine(Environment.CurrentDirectory, relativeSourcePath);
        if (!File.Exists(sourcePath))
        {
            sourcePath = Path.Combine(AppContext.BaseDirectory, relativeSourcePath);
        }

        if (!File.Exists(sourcePath))
        {
            return;
        }

        Directory.CreateDirectory(destinationDirectory);
        var destinationPath = Path.Combine(destinationDirectory, destinationFileName);
        if (!overwrite && File.Exists(destinationPath))
        {
            return;
        }

        File.Copy(sourcePath, destinationPath, overwrite: true);
    }

    private static void CreateLayout(string path, string name, bool back = false)
    {
        if (File.Exists(path))
        {
            return;
        }

        var layout = back ? CreateBackLayout(name) : CreateFrontLayout(name);
        var json = JsonSerializer.Serialize(layout, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    private static void WriteBlankLayout(
        string path,
        string templateName,
        string side,
        string orientation,
        double widthCm,
        double heightCm,
        string backgroundImage)
    {
        var layout = new TemplateLayout
        {
            TemplateName = templateName,
            Side = side,
            Orientation = orientation,
            IdSizeCm = new IdSizeCm { Width = widthCm, Height = heightCm },
            BackgroundImage = backgroundImage,
            Fields = new Dictionary<string, TemplateLayoutField>(StringComparer.OrdinalIgnoreCase)
        };

        var json = JsonSerializer.Serialize(layout, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    private static TemplateLayout CreateFrontLayout(string name)
    {
        return new TemplateLayout
        {
            TemplateName = name,
            Fields = new Dictionary<string, TemplateLayoutField>(StringComparer.OrdinalIgnoreCase)
            {
                ["photo"] = new() { Type = "image", Source = "PhotoProcessedPath", X = 60, Y = 120, Width = 220, Height = 290 },
                ["fullname"] = new() { Type = "text", Source = "Fullname", X = 320, Y = 150, Width = 460, Height = 48, FontSize = 28, FontWeight = "Bold" },
                ["lrn"] = new() { Type = "text", Source = "Lrn", X = 320, Y = 210, Width = 300, Height = 32, FontSize = 18 },
                ["trackCode"] = new() { Type = "text", Source = "TrackCode", X = 320, Y = 250, Width = 360, Height = 32, FontSize = 18 },
                ["schoolYear"] = new() { Type = "text", Source = "SchoolYear", X = 320, Y = 290, Width = 360, Height = 32, FontSize = 18 }
            }
        };
    }

    private static TemplateLayout CreateBackLayout(string name)
    {
        return new TemplateLayout
        {
            TemplateName = name,
            Fields = new Dictionary<string, TemplateLayoutField>(StringComparer.OrdinalIgnoreCase)
            {
                ["address"] = new() { Type = "text", Source = "Address", X = 80, Y = 120, Width = 680, Height = 52, FontSize = 18 },
                ["guardian"] = new() { Type = "text", Source = "Guardian", X = 80, Y = 190, Width = 680, Height = 36, FontSize = 18 },
                ["birthDate"] = new() { Type = "text", Source = "BirthDate", X = 80, Y = 240, Width = 280, Height = 34, FontSize = 18 },
                ["signature"] = new() { Type = "image", Source = "SignaturePath", X = 520, Y = 350, Width = 220, Height = 90 }
            }
        };
    }

    private static string? ReadString(Microsoft.Data.Sqlite.SqliteDataReader reader, string columnName)
    {
        var ordinal = reader.GetOrdinal(columnName);
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static bool HasDefaultTemplate()
    {
        return Convert.ToInt32(DatabaseService.ExecuteScalar("SELECT COUNT(*) FROM Templates WHERE IsDefault = 1 AND IsActive = 1;")) > 0;
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalidChar, '_');
        }

        return value;
    }
}
