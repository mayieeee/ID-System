using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class DashboardView : UserControl
{
    public DashboardView(Action<string> navigate)
    {
        InitializeComponent();
        DataContext = new DashboardViewModel(navigate);
    }
}
