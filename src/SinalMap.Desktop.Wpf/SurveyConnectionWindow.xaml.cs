using System.Windows;

namespace SinalMap.Desktop.Wpf;

public partial class SurveyConnectionWindow : Window
{
    public SurveyConnectionWindow()
    {
        InitializeComponent();
        Services.DarkWindowTheme.Attach(this);
    }
}
