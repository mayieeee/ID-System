using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class SettingsView : UserControl
{
    public SettingsView(Action<string>? navigateTo = null)
    {
        InitializeComponent();
        DataContext = new SettingsViewModel(navigateTo);
    }
}
