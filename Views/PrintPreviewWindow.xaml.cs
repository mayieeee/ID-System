using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class PrintPreviewWindow : Window
{
    public PrintPreviewWindow(IdPreviewPrintingViewModel viewModel)
    {
        InitializeComponent();
        WindowIconService.ApplyIcon(this);
        DataContext = viewModel;
    }

    private void PreviewPage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not IdPreviewPrintingViewModel viewModel || PreviewPageImage.Source is null)
        {
            return;
        }

        var clickedPoint = e.GetPosition(PreviewPageImage);
        ZoomAroundPoint(clickedPoint, viewModel.PreviewZoom + 0.25);
        e.Handled = true;
    }

    private void PreviewScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control ||
            DataContext is not IdPreviewPrintingViewModel viewModel ||
            PreviewPageImage.Source is null)
        {
            return;
        }

        var clickedPoint = e.GetPosition(PreviewPageImage);
        var nextZoom = e.Delta > 0
            ? viewModel.PreviewZoom + 0.1
            : viewModel.PreviewZoom - 0.1;

        ZoomAroundPoint(clickedPoint, nextZoom);
        e.Handled = true;
    }

    private void ResetZoomButton_Click(object sender, RoutedEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            PreviewScrollViewer.ScrollToHorizontalOffset(0);
            PreviewScrollViewer.ScrollToVerticalOffset(0);
        }, DispatcherPriority.Background);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ZoomAroundPoint(Point imagePoint, double requestedZoom)
    {
        if (DataContext is not IdPreviewPrintingViewModel viewModel)
        {
            return;
        }

        var nextZoom = Math.Clamp(requestedZoom, 0.25, 3.0);
        viewModel.PreviewZoom = nextZoom;

        Dispatcher.BeginInvoke(() =>
        {
            PreviewPageImage.UpdateLayout();
            PreviewScrollViewer.UpdateLayout();

            var horizontalOffset = (imagePoint.X * nextZoom) - (PreviewScrollViewer.ViewportWidth / 2);
            var verticalOffset = (imagePoint.Y * nextZoom) - (PreviewScrollViewer.ViewportHeight / 2);

            PreviewScrollViewer.ScrollToHorizontalOffset(Math.Max(0, horizontalOffset));
            PreviewScrollViewer.ScrollToVerticalOffset(Math.Max(0, verticalOffset));
        }, DispatcherPriority.Background);
    }
}
