using System.Windows.Controls;
using System.Windows;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class TemplateManagementView : UserControl
{
    public TemplateManagementView()
    {
        InitializeComponent();
        DataContext = new TemplateManagementViewModel();
    }

    private void ChooseTemplateTab_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is TemplateManagementViewModel viewModel)
        {
            viewModel.ActiveSection = "Choose";
        }
    }

    private void AddTemplateTab_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is TemplateManagementViewModel viewModel)
        {
            viewModel.ActiveSection = "Add";
        }
    }
}
