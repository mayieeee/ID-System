using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class CropEditorView : UserControl
{
    private const double CropRatio = 3.0 / 4.0;
    private readonly CropEditorViewModel _viewModel;
    private Rect _cropRect;

    public CropEditorView(string lrn)
    {
        InitializeComponent();
        _viewModel = new CropEditorViewModel(lrn);
        DataContext = _viewModel;
        Loaded += (_, _) => ResetCropRectangle();
    }

    private void ImageCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_cropRect == Rect.Empty)
        {
            ResetCropRectangle();
        }
    }

    private void MoveThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        SetCropRect(new Rect(
            _cropRect.X + e.HorizontalChange,
            _cropRect.Y + e.VerticalChange,
            _cropRect.Width,
            _cropRect.Height));
    }

    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var newWidth = Math.Max(90, _cropRect.Width + e.HorizontalChange);
        var newHeight = newWidth / CropRatio;

        if (_cropRect.X + newWidth > OverlayCanvas.ActualWidth)
        {
            newWidth = OverlayCanvas.ActualWidth - _cropRect.X;
            newHeight = newWidth / CropRatio;
        }

        if (_cropRect.Y + newHeight > OverlayCanvas.ActualHeight)
        {
            newHeight = OverlayCanvas.ActualHeight - _cropRect.Y;
            newWidth = newHeight * CropRatio;
        }

        SetCropRect(new Rect(_cropRect.X, _cropRect.Y, newWidth, newHeight));
    }

    private void SaveCrop_Click(object sender, RoutedEventArgs e)
    {
        SaveCrop("Manual");
    }

    private void ApprovePhoto_Click(object sender, RoutedEventArgs e)
    {
        SaveCrop("Manual");
    }

    private void ResetCrop_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ResetCommand.Execute(null);
        ResetCropRectangle();
    }

    private void ReCropFromOriginal_Click(object sender, RoutedEventArgs e)
    {
        ResetCropRectangle();
    }

    private void AdjustmentButton_Click(object sender, RoutedEventArgs e)
    {
        Dispatcher.BeginInvoke(UpdatePreview);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Window.GetWindow(this)?.Close();
    }

    private void ResetCropRectangle()
    {
        var canvasWidth = OverlayCanvas.ActualWidth > 0 ? OverlayCanvas.ActualWidth : ImageCanvas.Width;
        var canvasHeight = OverlayCanvas.ActualHeight > 0 ? OverlayCanvas.ActualHeight : ImageCanvas.Height;
        var cropHeight = canvasHeight * 0.76;
        var cropWidth = cropHeight * CropRatio;

        if (cropWidth > canvasWidth * 0.82)
        {
            cropWidth = canvasWidth * 0.82;
            cropHeight = cropWidth / CropRatio;
        }

        SetCropRect(new Rect(
            (canvasWidth - cropWidth) / 2,
            (canvasHeight - cropHeight) / 2,
            cropWidth,
            cropHeight));
    }

    private void SetCropRect(Rect rect)
    {
        var maxWidth = OverlayCanvas.ActualWidth > 0 ? OverlayCanvas.ActualWidth : ImageCanvas.Width;
        var maxHeight = OverlayCanvas.ActualHeight > 0 ? OverlayCanvas.ActualHeight : ImageCanvas.Height;

        var width = Math.Min(rect.Width, maxWidth);
        var height = width / CropRatio;
        if (height > maxHeight)
        {
            height = maxHeight;
            width = height * CropRatio;
        }

        var x = Math.Clamp(rect.X, 0, Math.Max(0, maxWidth - width));
        var y = Math.Clamp(rect.Y, 0, Math.Max(0, maxHeight - height));
        _cropRect = new Rect(x, y, width, height);

        Place(CropRectangle, _cropRect);
        Place(CropInnerRectangle, new Rect(_cropRect.X + 12, _cropRect.Y + 12, Math.Max(0, _cropRect.Width - 24), Math.Max(0, _cropRect.Height - 24)));
        Place(MoveThumb, _cropRect);
        Place(ResizeThumb, new Rect(_cropRect.Right - 9, _cropRect.Bottom - 9, 18, 18));

        var headWidth = _cropRect.Width * 0.42;
        var headHeight = _cropRect.Height * 0.34;
        Place(HeadGuide, new Rect(_cropRect.X + (_cropRect.Width - headWidth) / 2, _cropRect.Y + _cropRect.Height * 0.18, headWidth, headHeight));

        CenterGuide.X1 = _cropRect.X + _cropRect.Width / 2;
        CenterGuide.X2 = CenterGuide.X1;
        CenterGuide.Y1 = _cropRect.Y;
        CenterGuide.Y2 = _cropRect.Bottom;

        ShoulderGuide.X1 = _cropRect.X;
        ShoulderGuide.X2 = _cropRect.Right;
        ShoulderGuide.Y1 = _cropRect.Y + _cropRect.Height * 0.62;
        ShoulderGuide.Y2 = ShoulderGuide.Y1;

        UpdatePreview();
    }

    private static void Place(FrameworkElement element, Rect rect)
    {
        Canvas.SetLeft(element, rect.X);
        Canvas.SetTop(element, rect.Y);
        element.Width = rect.Width;
        element.Height = rect.Height;
    }

    private void SaveCrop(string status)
    {
        if (_viewModel.PhotoSource is null)
        {
            _viewModel.StatusMessage = "No photo is available to crop.";
            return;
        }

        var answer = DialogService.ShowConfirmation(
            "Save Manual Crop",
            "Save this crop as the student's processed ID photo?",
            "The original photo will be kept, and only the processed ID photo will be updated.",
            "Save Crop",
            "Cancel");

        if (!answer.Confirmed)
        {
            _viewModel.StatusMessage = "Crop save cancelled.";
            return;
        }

        var croppedBitmap = CreateOutputBitmap();
        var processedPath = _viewModel.SaveProcessedPhoto(croppedBitmap, status);
        PreviewImage.Source = croppedBitmap;

        if (Window.GetWindow(this) is CropEditorWindow cropWindow)
        {
            cropWindow.NotifyPhotoSaved(new CropEditorResult
            {
                WasSaved = true,
                StudentLrn = _viewModel.Student?.Lrn ?? string.Empty,
                NewProcessedPath = processedPath,
                NewPhotoStatus = status
            });
        }
    }

    private BitmapSource CreateOutputBitmap()
    {
        var cropVisual = CreateCropVisual();
        var output = new RenderTargetBitmap(600, 800, 96, 96, PixelFormats.Pbgra32);
        output.Render(cropVisual);
        output.Freeze();
        return output;
    }

    private DrawingVisual CreateCropVisual()
    {
        var imageRender = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Round(ImageCanvas.ActualWidth)),
            Math.Max(1, (int)Math.Round(ImageCanvas.ActualHeight)),
            96,
            96,
            PixelFormats.Pbgra32);

        ImageCanvas.Measure(new Size(ImageCanvas.ActualWidth, ImageCanvas.ActualHeight));
        ImageCanvas.Arrange(new Rect(0, 0, ImageCanvas.ActualWidth, ImageCanvas.ActualHeight));
        imageRender.Render(ImageCanvas);

        var cropBrush = new ImageBrush(imageRender)
        {
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = _cropRect,
            Stretch = Stretch.Fill
        };

        var visual = new DrawingVisual();
        using var context = visual.RenderOpen();
        context.DrawRectangle(cropBrush, null, new Rect(0, 0, 600, 800));
        return visual;
    }

    private void UpdatePreview()
    {
        if (!IsLoaded || _cropRect == Rect.Empty || _viewModel.PhotoSource is null)
        {
            return;
        }

        var preview = CreateOutputBitmap();
        PreviewImage.Source = preview;

        CropWarningText.Text = _cropRect.Width < 180 || _cropRect.Height < 240
            ? "Warning: this crop area is small and may look blurry when printed."
            : string.Empty;
    }
}
