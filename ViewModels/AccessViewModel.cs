using System.Windows.Input;
using SchoolIdManagementSystem.Helpers;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.ViewModels;

public sealed class AccessViewModel : ViewModelBase
{
    private readonly Action _onAccessGranted;
    private string _passcode = string.Empty;
    private string _newPasscode = string.Empty;
    private string _confirmPasscode = string.Empty;
    private bool _isFirstRunSetup;
    private string _message = "Enter the system passcode to continue.";

    public AccessViewModel(Action onAccessGranted)
    {
        _onAccessGranted = onAccessGranted;
        _isFirstRunSetup = PasscodeService.RequiresFirstRunSetup();
        _message = _isFirstRunSetup
            ? $"Create an administrator passcode with at least {PasscodeService.MinimumPasscodeLength} characters."
            : "Enter the system passcode to continue.";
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

    public string NewPasscode
    {
        get => _newPasscode;
        set
        {
            _newPasscode = value;
            OnPropertyChanged();
        }
    }

    public string ConfirmPasscode
    {
        get => _confirmPasscode;
        set
        {
            _confirmPasscode = value;
            OnPropertyChanged();
        }
    }

    public bool IsFirstRunSetup
    {
        get => _isFirstRunSetup;
        private set
        {
            _isFirstRunSetup = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLoginMode));
            OnPropertyChanged(nameof(ActionButtonText));
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Description));
        }
    }

    public bool IsLoginMode => !IsFirstRunSetup;

    public string ActionButtonText => IsFirstRunSetup ? "Create Passcode" : "Open Dashboard";

    public string Title => IsFirstRunSetup ? "First Run Setup" : "Access Required";

    public string Description => IsFirstRunSetup
        ? "Create the administrator passcode for this computer before opening the School ID system."
        : "Enter the main system passcode before opening the School ID Management and Printing System.";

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
        if (IsFirstRunSetup)
        {
            SetupInitialPasscode();
            return;
        }

        if (string.IsNullOrWhiteSpace(Passcode))
        {
            Message = "Please enter the system passcode.";
            return;
        }

        var result = PasscodeService.VerifyForLogin(Passcode);
        if (result.Success)
        {
            AuditLogService.Record("LoginSuccess", "Security", AuditLogService.ResultSuccess, result.MigratedLegacyPasscode ? "Login succeeded and legacy passcode was migrated." : "Login succeeded.");
            Message = $"{result.Message} Opening dashboard...";
            _onAccessGranted();
            return;
        }

        AuditLogService.Record("LoginFailure", "Security", AuditLogService.ResultFailure, result.IsLockedOut ? "Login blocked by temporary lockout." : "Login failed.");
        Message = result.Message;
    }

    private void SetupInitialPasscode()
    {
        try
        {
            PasscodeService.SetInitialPasscode(NewPasscode, ConfirmPasscode);
            Message = "Passcode created. Opening dashboard...";
            IsFirstRunSetup = false;
            _onAccessGranted();
        }
        catch (Exception ex)
        {
            AuditLogService.Record("PasscodeSetup", "Security", AuditLogService.ResultFailure, "Initial passcode setup failed validation.");
            Message = ex.Message;
        }
    }
}
