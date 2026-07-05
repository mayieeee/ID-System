using System.Windows;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
    }
}
