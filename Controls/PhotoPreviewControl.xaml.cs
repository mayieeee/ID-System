using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.Controls;

public partial class PhotoPreviewControl : UserControl
{
    private CancellationTokenSource? _previewCancellation;
    private int _previewRequestVersion;

    public static readonly DependencyProperty ImagePathProperty =
        DependencyProperty.Register(
            nameof(ImagePath),
            typeof(string),
            typeof(PhotoPreviewControl),
            new PropertyMetadata(null, OnImagePathChanged));

    public static readonly DependencyProperty PlaceholderTextProperty =
        DependencyProperty.Register(
            nameof(PlaceholderText),
            typeof(string),
            typeof(PhotoPreviewControl),
            new PropertyMetadata("No Photo"));

    public static readonly DependencyProperty RefreshKeyProperty =
        DependencyProperty.Register(
            nameof(RefreshKey),
            typeof(int),
            typeof(PhotoPreviewControl),
            new PropertyMetadata(0, OnRefreshKeyChanged));

    public static readonly DependencyProperty DecodePixelWidthProperty =
        DependencyProperty.Register(
            nameof(DecodePixelWidth),
            typeof(int),
            typeof(PhotoPreviewControl),
            new PropertyMetadata(320, OnImagePathChanged));

    public static readonly DependencyProperty StudentLrnProperty =
        DependencyProperty.Register(
            nameof(StudentLrn),
            typeof(string),
            typeof(PhotoPreviewControl),
            new PropertyMetadata(null, OnImagePathChanged));

    public PhotoPreviewControl()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateImage();
        Unloaded += (_, _) => CancelPreviewRequest();
    }

    public string? ImagePath
    {
        get => (string?)GetValue(ImagePathProperty);
        set => SetValue(ImagePathProperty, value);
    }

    public string PlaceholderText
    {
        get => (string)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public int RefreshKey
    {
        get => (int)GetValue(RefreshKeyProperty);
        set => SetValue(RefreshKeyProperty, value);
    }

    public int DecodePixelWidth
    {
        get => (int)GetValue(DecodePixelWidthProperty);
        set => SetValue(DecodePixelWidthProperty, value);
    }

    public string? StudentLrn
    {
        get => (string?)GetValue(StudentLrnProperty);
        set => SetValue(StudentLrnProperty, value);
    }

    private static void OnImagePathChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PhotoPreviewControl control)
        {
            control.UpdateImage();
        }
    }

    private static void OnRefreshKeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PhotoPreviewControl control)
        {
            control.UpdateImage();
        }
    }

    private void UpdateImage()
    {
        CancelPreviewRequest();
        var requestVersion = ++_previewRequestVersion;
        if (!string.IsNullOrWhiteSpace(ImagePath) && File.Exists(ImagePath))
        {
            ShowImage(ImagePath);
            return;
        }

        PhotoBorder.Background = Brushes.White;
        PlaceholderTextBlock.Visibility = Visibility.Visible;
        if (!IsLoaded || string.IsNullOrWhiteSpace(StudentLrn))
        {
            return;
        }

        _previewCancellation = new CancellationTokenSource();
        _ = RecoverMissingPreviewAsync(StudentLrn, requestVersion, _previewCancellation.Token);
    }

    private async Task RecoverMissingPreviewAsync(string studentLrn, int requestVersion, CancellationToken cancellationToken)
    {
        try
        {
            var previewPath = await LazyPhotoPreviewService.EnsurePreviewAsync(studentLrn, cancellationToken);
            if (cancellationToken.IsCancellationRequested || requestVersion != _previewRequestVersion || string.IsNullOrWhiteSpace(previewPath) || !File.Exists(previewPath))
            {
                return;
            }

            ShowImage(previewPath);
        }
        catch (OperationCanceledException)
        {
            // The control was unloaded or rebound before its queued preview was needed.
        }
    }

    private void ShowImage(string path)
    {
        try
        {
            var bitmap = LoadBitmapForDisplay(path, DecodePixelWidth);

            PhotoBorder.Background = new ImageBrush(bitmap)
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
            PlaceholderTextBlock.Visibility = Visibility.Collapsed;
        }
        catch
        {
            PhotoBorder.Background = Brushes.White;
            PlaceholderTextBlock.Visibility = Visibility.Visible;
        }
    }

    internal static Action<PhotoDecodeObservation>? DecodeObservedForTests { get; set; }

    internal static BitmapImage LoadBitmapForDisplay(string path, int decodePixelWidth)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (decodePixelWidth > 0)
        {
            bitmap.DecodePixelWidth = decodePixelWidth;
        }

        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        DecodeObservedForTests?.Invoke(new PhotoDecodeObservation(path, decodePixelWidth, bitmap.PixelWidth, bitmap.PixelHeight));
        return bitmap;
    }

    private void CancelPreviewRequest()
    {
        _previewCancellation?.Cancel();
        _previewCancellation?.Dispose();
        _previewCancellation = null;
    }
}

internal sealed record PhotoDecodeObservation(
    string Path,
    int RequestedPixelWidth,
    int PixelWidth,
    int PixelHeight);
