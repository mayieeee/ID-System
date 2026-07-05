using System.IO;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class CropEditorViewModel : ViewModelBase
{
    private readonly string _lrn;
    private double _zoom = 1;
    private double _offsetX;
    private double _offsetY;
    private BitmapImage? _photoSource;
    private string? _sourcePath;
    private string _statusMessage = "Drag or resize the crop box. The original photo will not be overwritten.";

    public CropEditorViewModel(string lrn)
    {
        _lrn = lrn;
        Student = StudentService.GetStudentByLrn(lrn);
        LoadPreferredSource();

        ZoomInCommand = new RelayCommand(_ => Zoom += 0.1);
        ZoomOutCommand = new RelayCommand(_ => Zoom = Math.Max(0.25, Zoom - 0.1));
        MoveLeftCommand = new RelayCommand(_ => OffsetX -= 12);
        MoveRightCommand = new RelayCommand(_ => OffsetX += 12);
        MoveUpCommand = new RelayCommand(_ => OffsetY -= 12);
        MoveDownCommand = new RelayCommand(_ => OffsetY += 12);
        ResetCommand = new RelayCommand(_ => ResetImage());
        ReCropFromOriginalCommand = new RelayCommand(_ => ReCropFromOriginal());
        MarkNeedsReviewCommand = new RelayCommand(_ => MarkNeedsReview());
    }

    public Student? Student { get; }

    public BitmapImage? PhotoSource
    {
        get => _photoSource;
        private set
        {
            _photoSource = value;
            OnPropertyChanged();
        }
    }

    public string? SourcePath
    {
        get => _sourcePath;
        private set
        {
            _sourcePath = value;
            OnPropertyChanged();
        }
    }

    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand MoveLeftCommand { get; }
    public ICommand MoveRightCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand ReCropFromOriginalCommand { get; }
    public ICommand MarkNeedsReviewCommand { get; }

    public double Zoom
    {
        get => _zoom;
        set
        {
            _zoom = value;
            OnPropertyChanged();
        }
    }

    public double OffsetX
    {
        get => _offsetX;
        set
        {
            _offsetX = value;
            OnPropertyChanged();
        }
    }

    public double OffsetY
    {
        get => _offsetY;
        set
        {
            _offsetY = value;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public string SaveProcessedPhoto(BitmapSource croppedBitmap, string photoStatus)
    {
        AppStorageService.EnsureStorageFolders();
        var outputPath = Path.Combine(AppStorageService.PhotoProcessedDirectory, $"{_lrn}.jpg");

        var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
        encoder.Frames.Add(BitmapFrame.Create(croppedBitmap));

        using (var stream = File.Create(outputPath))
        {
            encoder.Save(stream);
        }

        StudentService.UpdateStudentProcessedPhoto(_lrn, outputPath, photoStatus);
        PhotoLogService.AddPhotoLog(new PhotoLog
        {
            StudentLrn = _lrn,
            OriginalFileName = Path.GetFileName(SourcePath),
            OriginalPath = SourcePath,
            ProcessedPath = outputPath,
            Status = photoStatus,
            WarningMessage = null,
            ApprovedAt = string.Equals(photoStatus, "Manual", StringComparison.OrdinalIgnoreCase)
                ? DateTime.UtcNow.ToString("O")
                : null
        });
        StatusMessage = $"Saved processed photo as {photoStatus}. Original photo was preserved.";
        return outputPath;
    }

    private void LoadPreferredSource()
    {
        if (Student is null)
        {
            StatusMessage = "Student was not found.";
            return;
        }

        var sourcePath = !string.IsNullOrWhiteSpace(Student.PhotoOriginalPath)
            ? Student.PhotoOriginalPath
            : Student.PhotoProcessedPath;

        LoadSource(sourcePath);
    }

    private void ReCropFromOriginal()
    {
        if (Student is null || string.IsNullOrWhiteSpace(Student.PhotoOriginalPath))
        {
            StatusMessage = "Original photo is missing, so re-crop from original is unavailable.";
            return;
        }

        LoadSource(Student.PhotoOriginalPath);
        ResetImage();
        StatusMessage = "Reloaded the original photo. No files were deleted or overwritten.";
    }

    private void LoadSource(string? sourcePath)
    {
        if (!string.IsNullOrWhiteSpace(sourcePath) && File.Exists(sourcePath))
        {
            SourcePath = sourcePath;
            PhotoSource = LoadBitmap(sourcePath);
            StatusMessage = PhotoSource.PixelWidth < 600 || PhotoSource.PixelHeight < 800
                ? "Warning: source photo is below 600 x 800 px. A tight crop may look blurry."
                : "Original photo loaded. Adjust the crop box before saving.";
            return;
        }

        StatusMessage = "No original or processed photo found for this student.";
    }

    private void ResetImage()
    {
        Zoom = 1;
        OffsetX = 0;
        OffsetY = 0;
    }

    private void MarkNeedsReview()
    {
        StudentService.UpdateStudentPhotoStatus(_lrn, "Needs Manual Fix");
        StatusMessage = "Photo marked as Needs Manual Fix.";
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
}
