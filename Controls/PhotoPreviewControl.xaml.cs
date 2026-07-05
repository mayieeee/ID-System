using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SchoolIdManagementSystem.Controls;

public partial class PhotoPreviewControl : UserControl
{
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

    public PhotoPreviewControl()
    {
        InitializeComponent();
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
        if (!string.IsNullOrWhiteSpace(ImagePath) && File.Exists(ImagePath))
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            using var stream = File.Open(ImagePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();

            PhotoBorder.Background = new ImageBrush(bitmap)
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
            PlaceholderTextBlock.Visibility = Visibility.Collapsed;
            return;
        }

        PhotoBorder.Background = Brushes.White;
        PlaceholderTextBlock.Visibility = Visibility.Visible;
    }
}
