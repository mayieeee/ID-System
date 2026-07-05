using System.Windows;
using SchoolIdManagementSystem.Models;

namespace SchoolIdManagementSystem.Views;

public partial class CropEditorWindow : Window
{
    public CropEditorWindow(string lrn)
    {
        InitializeComponent();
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
