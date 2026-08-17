using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace SchoolIdManagementSystem.Models;

public sealed class PrintPreviewPage : INotifyPropertyChanged
{
    private BitmapSource? _image;

    public int PageNumber { get; set; }
    public string SideLabel { get; init; } = string.Empty;
    public string PaperName { get; init; } = "A4";
    public double PageWidthDip { get; init; }
    public double PageHeightDip { get; init; }
    public string DebugInfo { get; init; } = string.Empty;
    public int StudentStartIndex { get; init; }
    public int StudentCount { get; init; }
    public PhysicalPageLayout? PhysicalLayout { get; init; }

    public BitmapSource? Image
    {
        get => _image;
        set
        {
            if (ReferenceEquals(_image, value))
            {
                return;
            }

            _image = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
