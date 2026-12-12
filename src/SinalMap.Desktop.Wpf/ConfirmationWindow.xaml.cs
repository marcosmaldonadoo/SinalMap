using System.Windows;
using SinalMap.Desktop.Wpf.Services;

namespace SinalMap.Desktop.Wpf;

public enum ConfirmationChoice { Cancel, Confirm, Alternate }

public partial class ConfirmationWindow : Window
{
    public ConfirmationChoice Choice { get; private set; }
    public ConfirmationWindow(string title, string message, string confirmLabel, bool showDiscard = false)
    {
        InitializeComponent(); DarkWindowTheme.Attach(this);
        Title = title; HeadingText.Text = title; MessageText.Text = message;
        ConfirmAction.Content = confirmLabel;
        AlternateAction.Visibility = showDiscard ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => CancelAction.Focus();
    }
    private void OnConfirm(object sender, RoutedEventArgs e) { Choice = ConfirmationChoice.Confirm; DialogResult = true; }
    private void OnAlternate(object sender, RoutedEventArgs e) { Choice = ConfirmationChoice.Alternate; DialogResult = true; }
}
