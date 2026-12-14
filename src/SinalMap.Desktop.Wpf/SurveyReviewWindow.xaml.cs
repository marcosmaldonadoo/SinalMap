using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SinalMap.Presentation;

namespace SinalMap.Desktop.Wpf;

public partial class SurveyReviewWindow : Window
{
    public SurveyReviewWindow()
    {
        InitializeComponent();
        Services.DarkWindowTheme.Attach(this);
    }

    public Guid? ChosenPointId { get; private set; }

    private void OnLocatePoint(object sender, RoutedEventArgs e) => LocateSelectedPoint();

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject target &&
            ItemsControl.ContainerFromElement(ReviewGrid, target) is DataGridRow)
            LocateSelectedPoint();
    }

    private void LocateSelectedPoint()
    {
        if (ReviewGrid.SelectedItem is not SurveyReviewRow row) return;
        ChosenPointId = row.PointId;
        DialogResult = true;
    }
}
