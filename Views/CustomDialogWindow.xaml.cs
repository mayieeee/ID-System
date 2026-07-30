using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SchoolIdManagementSystem.Models;
using SchoolIdManagementSystem.Services;

namespace SchoolIdManagementSystem.Views;

public partial class CustomDialogWindow : Window
{
    public CustomDialogWindow(
        string title,
        string mainMessage,
        string description,
        string confirmButtonText,
        string? cancelButtonText,
        DialogType dialogType,
        bool safeDefaultFocus)
    {
        InitializeComponent();
        WindowIconService.ApplyIcon(this);

        DialogTitle = title;
        MainMessage = mainMessage;
        Description = description;
        ConfirmButtonText = confirmButtonText;
        CancelButtonText = cancelButtonText ?? string.Empty;

        var palette = DialogPalette.For(dialogType);
        IconGlyph = palette.IconGlyph;
        AccentBrush = palette.AccentBrush;
        IconBackground = palette.IconBackground;
        ConfirmButtonBrush = palette.ConfirmButtonBrush;

        DataContext = this;

        CancelButton.Visibility = string.IsNullOrWhiteSpace(cancelButtonText)
            ? Visibility.Collapsed
            : Visibility.Visible;
        ConfirmButton.IsDefault = !safeDefaultFocus;

        Loaded += (_, _) =>
        {
            if (safeDefaultFocus && CancelButton.Visibility == Visibility.Visible)
            {
                CancelButton.Focus();
            }
            else
            {
                ConfirmButton.Focus();
            }
        };
    }

    public string DialogTitle { get; }
    public string MainMessage { get; }
    public string Description { get; }
    public string ConfirmButtonText { get; }
    public string CancelButtonText { get; }
    public string IconGlyph { get; }
    public Brush AccentBrush { get; }
    public Brush IconBackground { get; }
    public Brush ConfirmButtonBrush { get; }
    public bool Confirmed { get; private set; }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        DialogResult = false;
        Close();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Confirmed = false;
            DialogResult = false;
            Close();
        }
    }

    private sealed class DialogPalette
    {
        private DialogPalette(string iconGlyph, Brush accentBrush, Brush iconBackground, Brush confirmButtonBrush)
        {
            IconGlyph = iconGlyph;
            AccentBrush = accentBrush;
            IconBackground = iconBackground;
            ConfirmButtonBrush = confirmButtonBrush;
        }

        public string IconGlyph { get; }
        public Brush AccentBrush { get; }
        public Brush IconBackground { get; }
        public Brush ConfirmButtonBrush { get; }

        public static DialogPalette For(DialogType dialogType)
        {
            return dialogType switch
            {
                DialogType.Success => new DialogPalette("\uE73E", Brush("#15803D"), Brush("#DCFCE7"), Brush("#16A34A")),
                DialogType.Warning => new DialogPalette("\uE7BA", Brush("#B45309"), Brush("#FEF3C7"), Brush("#D97706")),
                DialogType.Danger => new DialogPalette("\uE783", Brush("#B91C1C"), Brush("#FEE2E2"), Brush("#DC2626")),
                DialogType.Error => new DialogPalette("\uEA39", Brush("#B91C1C"), Brush("#FEE2E2"), Brush("#DC2626")),
                DialogType.Info => new DialogPalette("\uE946", Brush("#1D4ED8"), Brush("#DBEAFE"), Brush("#1D4ED8")),
                _ => new DialogPalette("\uE9CE", Brush("#1D4ED8"), Brush("#DBEAFE"), Brush("#1D4ED8"))
            };
        }

        private static SolidColorBrush Brush(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }
    }
}
