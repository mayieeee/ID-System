using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class IdPreviewPrintingView : UserControl
{
    private readonly HashSet<SelectableStudent> _dragTouchedStudents = [];
    private bool _isStudentDragSelecting;
    private bool _studentDragSelectionValue;
    private PrintPreviewWindow? _previewWindow;

    public IdPreviewPrintingView(Action<string>? navigateTo = null)
    {
        InitializeComponent();
        var viewModel = new IdPreviewPrintingViewModel(navigateTo);
        viewModel.PreviewGenerated += (_, _) => OpenPreviewWindow(viewModel);
        DataContext = viewModel;
    }

    private void StudentRow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not IdPreviewPrintingViewModel viewModel ||
            sender is not DataGridRow row ||
            row.Item is not SelectableStudent student ||
            FindParent<CheckBox>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        StudentSelectionGrid.SelectedItem = student;
        _isStudentDragSelecting = true;
        _studentDragSelectionValue = !student.IsSelected;
        _dragTouchedStudents.Clear();
        _dragTouchedStudents.Add(student);

        viewModel.SetStudentPrintSelection(student, _studentDragSelectionValue);
        e.Handled = true;
    }

    private void StudentRow_MouseEnter(object sender, MouseEventArgs e)
    {
        if (!_isStudentDragSelecting ||
            e.LeftButton != MouseButtonState.Pressed ||
            DataContext is not IdPreviewPrintingViewModel viewModel ||
            sender is not DataGridRow row ||
            row.Item is not SelectableStudent student ||
            _dragTouchedStudents.Contains(student))
        {
            return;
        }

        _dragTouchedStudents.Add(student);
        StudentSelectionGrid.SelectedItem = student;
        viewModel.SetStudentPrintSelection(student, _studentDragSelectionValue);
    }

    private void StudentRow_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        EndStudentDragSelection();
    }

    private void EndStudentDragSelection()
    {
        _isStudentDragSelecting = false;
        _dragTouchedStudents.Clear();
    }

    private void OpenPreviewWindow(IdPreviewPrintingViewModel viewModel)
    {
        if (_previewWindow is { IsVisible: true })
        {
            _previewWindow.Activate();
            return;
        }

        _previewWindow = new PrintPreviewWindow(viewModel)
        {
            Owner = Window.GetWindow(this)
        };

        _previewWindow.Closed += (_, _) => _previewWindow = null;
        _previewWindow.Show();
    }

    private static T? FindParent<T>(DependencyObject? child)
        where T : DependencyObject
    {
        while (child is not null)
        {
            if (child is T match)
            {
                return match;
            }

            child = VisualTreeHelper.GetParent(child);
        }

        return null;
    }
}
