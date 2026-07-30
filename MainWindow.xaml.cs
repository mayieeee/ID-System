using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using SchoolIdManagementSystem.Services;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _inactivityTimer = new();
    private MainWindowViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        WindowIconService.ApplyIcon(this);
        _viewModel = new MainWindowViewModel();
        DataContext = _viewModel;

        _inactivityTimer.Tick += (_, _) => _viewModel?.TimeoutToAccessScreen();
        ResetInactivityTimer();
        PreviewMouseDown += OnUserActivity;
        PreviewKeyDown += OnUserActivity;
    }

    private void OnUserActivity(object sender, InputEventArgs e)
    {
        ResetInactivityTimer();
    }

    private void ResetInactivityTimer()
    {
        _inactivityTimer.Stop();
        _inactivityTimer.Interval = TimeSpan.FromMinutes(PasscodeService.GetInactivityTimeoutMinutes());
        _inactivityTimer.Start();
    }
}
