using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class BackupRestoreView : UserControl
{
    public BackupRestoreView()
    {
        InitializeComponent();
        DataContext = new BackupRestoreViewModel();
        Unloaded += (_, _) =>
        {
            if (DataContext is BackupRestoreViewModel viewModel)
            {
                viewModel.OnViewUnloaded();
            }
        };
    }
}
