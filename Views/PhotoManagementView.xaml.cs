using System.Windows;
using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class PhotoManagementView : UserControl
{
    public PhotoManagementView(Action<string>? navigateTo = null)
    {
        InitializeComponent();
        DataContext = new PhotoManagementViewModel(navigateTo);
        Unloaded += (_, _) =>
        {
            if (DataContext is PhotoManagementViewModel viewModel)
            {
                viewModel.OnViewUnloaded();
            }
        };
    }
}
