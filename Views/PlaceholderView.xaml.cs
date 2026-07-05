using System.Windows;
using System.Windows.Controls;

namespace SchoolIdManagementSystem.Views;

public partial class PlaceholderView : UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(PlaceholderView), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(PlaceholderView), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PrimaryCardTitleProperty =
        DependencyProperty.Register(nameof(PrimaryCardTitle), typeof(string), typeof(PlaceholderView), new PropertyMetadata("Next Step"));

    public static readonly DependencyProperty PrimaryCardTextProperty =
        DependencyProperty.Register(nameof(PrimaryCardText), typeof(string), typeof(PlaceholderView), new PropertyMetadata(string.Empty));

    public PlaceholderView()
    {
        InitializeComponent();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string PrimaryCardTitle
    {
        get => (string)GetValue(PrimaryCardTitleProperty);
        set => SetValue(PrimaryCardTitleProperty, value);
    }

    public string PrimaryCardText
    {
        get => (string)GetValue(PrimaryCardTextProperty);
        set => SetValue(PrimaryCardTextProperty, value);
    }
}
