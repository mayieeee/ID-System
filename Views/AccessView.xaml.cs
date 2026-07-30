using System.Windows.Controls;
using System.Windows.Input;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class AccessView : UserControl
{
    private readonly AccessViewModel _viewModel;

    public AccessView(Action onAccessGranted)
    {
        InitializeComponent();
        _viewModel = new AccessViewModel(onAccessGranted);
        DataContext = _viewModel;
    }

    private void PasscodeBox_PasswordChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel.Passcode = PasscodeBox.Password;
    }

    private void NewPasscodeBox_PasswordChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel.NewPasscode = NewPasscodeBox.Password;
    }

    private void ConfirmPasscodeBox_PasswordChanged(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel.ConfirmPasscode = ConfirmPasscodeBox.Password;
    }

    private void PasscodeBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel.SignInCommand.CanExecute(null))
        {
            _viewModel.SignInCommand.Execute(null);
        }
    }
}
