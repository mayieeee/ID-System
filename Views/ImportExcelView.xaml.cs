using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class ImportExcelView : UserControl
{
    public ImportExcelView(Action<string>? navigateTo = null)
    {
        InitializeComponent();
        DataContext = new ImportExcelViewModel(navigateTo);
        Unloaded += (_, _) =>
        {
            if (DataContext is ImportExcelViewModel viewModel)
            {
                viewModel.OnViewUnloaded();
            }
        };
    }
}
