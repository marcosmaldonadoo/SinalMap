using System.Windows;
using SinalMap.Presentation;

namespace SinalMap.Desktop.Wpf;

public partial class WifiWalkWindow : Window
{
    public WifiWalkWindow()
    {
        InitializeComponent();
        Services.DarkWindowTheme.Attach(this);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (DataContext is WifiWalkViewModel walk) walk.Stop();
    }
}
