using System.Windows;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.Views;

public partial class CropEditorWindow : Window
{
    public CropEditorWindow(string lrn)
    {
        InitializeComponent();
        WindowIconService.ApplyIcon(this);
        EditorHost.Content = new CropEditorView(lrn);
    }

    public CropEditorResult? Result { get; private set; }

    public event EventHandler<CropEditorResult>? PhotoSaved;

    public void NotifyPhotoSaved(CropEditorResult result)
    {
        Result = result;
        PhotoSaved?.Invoke(this, result);
    }
}
