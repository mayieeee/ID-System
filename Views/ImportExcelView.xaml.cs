using System.Windows.Controls;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class ImportExcelView : UserControl
{
    public ImportExcelView()
    {
        InitializeComponent();
        DataContext = new ImportExcelViewModel();
    }
}
