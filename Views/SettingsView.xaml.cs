using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class SettingsView : UserControl
{
    private readonly SettingsViewModel _viewModel;

    public SettingsView(Action<string>? navigateTo = null)
    {
        InitializeComponent();
        _viewModel = new SettingsViewModel(navigateTo);
        DataContext = _viewModel;
    }

    private void CurrentPasscodeBox_PasswordChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel.CurrentPasscode = CurrentPasscodeBox.Password;
    }

    private void NewPasscodeBox_PasswordChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel.NewPasscode = NewPasscodeBox.Password;
    }

    private void ConfirmPasscodeBox_PasswordChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel.ConfirmPasscode = ConfirmPasscodeBox.Password;
    }
}
