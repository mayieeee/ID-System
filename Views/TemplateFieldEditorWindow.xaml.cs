using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.ViewModels;

namespace SchoolIdManagementSystem.Views;

public partial class TemplateFieldEditorWindow : Window
{
    private TemplateEditorFieldViewModel? _activeField;
    private Point _startPoint;
    private double _startX;
    private double _startY;
    private double _startWidth;
    private double _startHeight;
    private bool _isDragging;
    private bool _isResizing;

    public TemplateFieldEditorWindow()
    {
        InitializeComponent();
    }

    public TemplateFieldEditorWindow(IdTemplate template) : this()
    {
        DataContext = new TemplateFieldEditorViewModel(template);
    }

    public TemplateFieldEditorWindow(string templateName, string? frontImagePath, string? backImagePath) : this()
    {
        DataContext = new TemplateFieldEditorViewModel(templateName, frontImagePath, backImagePath);
    }

    private TemplateFieldEditorViewModel? ViewModel => DataContext as TemplateFieldEditorViewModel;

    private void FieldBox_OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element ||
            element.DataContext is not TemplateEditorFieldViewModel field)
        {
            return;
        }

        BeginInteraction(field, element, e, resize: false);
    }

    private void ResizeHandle_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element ||
            element.DataContext is not TemplateEditorFieldViewModel field)
        {
            return;
        }

        BeginInteraction(field, element, e, resize: true);
    }

    private void BeginInteraction(TemplateEditorFieldViewModel field, FrameworkElement element, MouseButtonEventArgs e, bool resize)
    {
        ViewModel?.SelectField(field);
        _activeField = field;
        _startPoint = e.GetPosition(this);
        _startX = field.X;
        _startY = field.Y;
        _startWidth = field.Width;
        _startHeight = field.Height;
        _isDragging = !resize;
        _isResizing = resize;
        element.CaptureMouse();
        e.Handled = true;
    }

    private void FieldBox_OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_activeField is null || (!_isDragging && !_isResizing) || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = e.GetPosition(this);
        var deltaX = current.X - _startPoint.X;
        var deltaY = current.Y - _startPoint.Y;

        if (_isResizing)
        {
            _activeField.Width = _startWidth + deltaX;
            _activeField.Height = _startHeight + deltaY;
        }
        else
        {
            _activeField.X = _startX + deltaX;
            _activeField.Y = _startY + deltaY;
        }

        e.Handled = true;
    }

    private void FieldBox_OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            element.ReleaseMouseCapture();
        }

        _activeField = null;
        _isDragging = false;
        _isResizing = false;
        e.Handled = true;
    }
}
