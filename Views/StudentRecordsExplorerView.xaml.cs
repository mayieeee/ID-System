using System.ComponentModel;
using System.Windows.Controls;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class StudentRecordsExplorerView : UserControl
{
    private StudentRecordsExplorerViewModel ViewModel => (StudentRecordsExplorerViewModel)DataContext;

    public StudentRecordsExplorerView(Action<string>? navigateTo = null)
    {
        InitializeComponent();
        DataContext = new StudentRecordsExplorerViewModel(navigateTo);
        ViewModel.PropertyChanged += ViewModel_PropertyChanged;
    }

    private void StudentsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: Student student } &&
            ViewModel.OpenStudentCommand.CanExecute(student))
        {
            ViewModel.OpenStudentCommand.Execute(student);
        }
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudentRecordsExplorerViewModel.HasSelectedStudent) &&
            !ViewModel.HasSelectedStudent)
        {
            StudentsGrid.SelectedItem = null;
        }
    }
}
