using System.Windows.Input;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class AccessViewModel : ViewModelBase
{
    private readonly Action _onAccessGranted;
    private string _passcode = string.Empty;
    private string _message = "Enter the system passcode to continue.";

    public AccessViewModel(Action onAccessGranted)
    {
        _onAccessGranted = onAccessGranted;
        SignInCommand = new RelayCommand(_ => SignIn());
    }

    public ICommand SignInCommand { get; }

    public string Passcode
    {
        get => _passcode;
        set
        {
            _passcode = value;
            OnPropertyChanged();
        }
    }

    public string Message
    {
        get => _message;
        private set
        {
            _message = value;
            OnPropertyChanged();
        }
    }

    private void SignIn()
    {
        if (string.IsNullOrWhiteSpace(Passcode))
        {
            Message = "Please enter the system passcode.";
            return;
        }

        var savedPasscode = SettingsService.GetSetting("SystemPasscode");
        if (string.IsNullOrWhiteSpace(savedPasscode))
        {
            savedPasscode = "admin123";
            SettingsService.SetSetting("SystemPasscode", savedPasscode);
        }

        if (Passcode == savedPasscode)
        {
            Message = "Access granted. Opening dashboard...";
            _onAccessGranted();
            return;
        }

        Message = "Incorrect passcode. Please try again.";
    }
}
