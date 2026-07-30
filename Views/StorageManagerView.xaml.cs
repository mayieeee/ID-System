using System.Windows.Input;
using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class StorageManagerView : UserControl
{
    public StorageManagerView()
    {
        InitializeComponent();
        DataContext = new StorageManagerViewModel();
    }

    private void StorageScrollViewer_OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta < 0)
        {
            StorageScrollViewer.LineDown();
            StorageScrollViewer.LineDown();
        }
        else
        {
            StorageScrollViewer.LineUp();
            StorageScrollViewer.LineUp();
        }

        e.Handled = true;
    }
}
