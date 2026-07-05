using System.Windows;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Views;

namespace SchoolIdManagementSystem.Services;

public static class DialogService
{
    public static CustomDialogResult ShowConfirmation(
        string title,
        string mainMessage,
        string description,
        string confirmButtonText = "Continue",
        string cancelButtonText = "Cancel",
        DialogType dialogType = DialogType.Confirmation)
    {
        return Show(
            title,
            mainMessage,
            description,
            confirmButtonText,
            cancelButtonText,
            dialogType,
            safeDefaultFocus: dialogType is DialogType.Danger or DialogType.Warning);
    }

    public static CustomDialogResult ShowSuccess(string title, string mainMessage, string description = "")
    {
        return Show(title, mainMessage, description, "OK", null, DialogType.Success, safeDefaultFocus: false);
    }

    public static CustomDialogResult ShowError(string title, string mainMessage, string description = "")
    {
        return Show(title, mainMessage, description, "OK", null, DialogType.Error, safeDefaultFocus: false);
    }

    public static CustomDialogResult ShowInfo(string title, string mainMessage, string description = "")
    {
        return Show(title, mainMessage, description, "OK", null, DialogType.Info, safeDefaultFocus: false);
    }

    public static CustomDialogResult ShowWarning(string title, string mainMessage, string description = "")
    {
        return Show(title, mainMessage, description, "OK", null, DialogType.Warning, safeDefaultFocus: false);
    }

    private static CustomDialogResult Show(
        string title,
        string mainMessage,
        string description,
        string confirmButtonText,
        string? cancelButtonText,
        DialogType dialogType,
        bool safeDefaultFocus)
    {
        var dialog = new CustomDialogWindow(
            title,
            mainMessage,
            description,
            confirmButtonText,
            cancelButtonText,
            dialogType,
            safeDefaultFocus)
        {
            Owner = Application.Current?.MainWindow
        };

        dialog.ShowDialog();
        return new CustomDialogResult { Confirmed = dialog.Confirmed };
    }
}
