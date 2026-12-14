using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using SinalMap.Desktop.Wpf.Controls;
using SinalMap.Presentation;

namespace SinalMap.Desktop.Wpf;

public partial class FloorPlanWindow : Window
{
    private bool allowClose;
    private bool checkingClose;
    private FloorPlanViewModel? observedModel;
    private Guid? lastSelectedPointId;
    private IReadOnlyList<PlanPointFeedback>? lastList;
    public FloorPlanWindow() { InitializeComponent(); Services.DarkWindowTheme.Attach(this); }

    private void OnWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 968;
        PointPanelColumn.Width = new GridLength(compact ? 292 : 338);
        MapFilterToggle.Content = compact ? "Filtrar" : "Filtrar mapa";
        PanToggle.Content = compact ? "Mover" : "Arrastar";
        var shortWindow = e.NewSize.Height < 620;
        PointListRow.MinHeight = shortWindow ? 20 : 66;
        PointInspector.MaxHeight = shortWindow ? 84 : 140;
        SurveyActionHint.Margin = shortWindow ? new Thickness(0, 4, 0, 0) : new Thickness(0, 8, 0, 0);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (observedModel is not null) observedModel.PropertyChanged -= OnModelChanged;
        observedModel = DataContext as FloorPlanViewModel;
        if (observedModel is not null) observedModel.PropertyChanged += OnModelChanged;
        lastSelectedPointId = observedModel?.SelectedPointId;
        Dispatcher.BeginInvoke(new Action(ScrollSelectedPointIntoView));
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FloorPlanViewModel.VisiblePointFeedback) &&
            !ReferenceEquals(lastList, observedModel?.VisiblePointFeedback))
        {
            lastList = observedModel?.VisiblePointFeedback;
            Dispatcher.BeginInvoke(new Action(ScrollSelectedPointIntoView), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        if (e.PropertyName == nameof(FloorPlanViewModel.IsSurveying) && observedModel?.IsSurveying == true)
        {
            PointDetails.IsExpanded = false;
            PointInspector.ScrollToTop();
        }
        if (e.PropertyName == nameof(FloorPlanViewModel.SelectedPointId) && lastSelectedPointId != observedModel?.SelectedPointId)
        {
            lastSelectedPointId = observedModel?.SelectedPointId;
            Dispatcher.BeginInvoke(new Action(ScrollSelectedPointIntoView));
        }
    }

    private void ScrollSelectedPointIntoView()
    {
        if (observedModel?.SelectedPointId is { } id && observedModel.VisiblePointFeedback.Any(p => p.PointId == id))
            PointList.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedValueProperty, id);
        if (PointList.SelectedItem is { } item) PointList.ScrollIntoView(item);
    }

    private void OnPointListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PointList.SelectedItem is { } item) PointList.ScrollIntoView(item);
    }
    private void OnRemovePoint(object sender, RoutedEventArgs e)
    {
        if (observedModel is not { CanMovePoint: true, SelectedPoint: { } point } model) return;
        var dialog = new ConfirmationWindow("Remover ponto",
            $"Remover “{point.Name}” e suas medições temporárias da planta?", "Remover ponto") { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Choice == ConfirmationChoice.Confirm)
            model.RemoveSelectedPoint(point.Id);
    }

    private void OnOpenSurveyConnection(object sender, RoutedEventArgs e)
    {
        if (observedModel is not { CanEdit: true } model) return;
        var connection = new SurveyConnectionWindow { Owner = this, DataContext = model.Probe };
        connection.ShowDialog();
    }

    private void OnOpenWifiWalk(object sender, RoutedEventArgs e)
    {
        if (observedModel is not { CanEditProject: true } model) return;
        var walk = new WifiWalkWindow { Owner = this, DataContext = model.Walk };
        walk.ShowDialog();
    }

    private void OnOpenSurveyReview(object sender, RoutedEventArgs e)
    {
        if (observedModel is not { CanEditProject: true } model) return;
        var review = new SurveyReviewWindow { Owner = this, DataContext = model };
        if (review.ShowDialog() != true || review.ChosenPointId is not { } pointId) return;
        model.SelectPoint(pointId);
        PlanCanvas.FocusSelectedPoint();
        PlanCanvas.Focus();
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => PlanCanvas.ZoomIn();
    private void OnZoomOut(object sender, RoutedEventArgs e) => PlanCanvas.ZoomOut();
    private void OnRotateImage(object sender, RoutedEventArgs e) => PlanCanvas.RotateRight();
    private void OnFitImage(object sender, RoutedEventArgs e) => PlanCanvas.FitImage();
    private void OnFocusPoint(object sender, RoutedEventArgs e) => PlanCanvas.FocusSelectedPoint();
    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            PointSearchInput.Focus(); PointSearchInput.SelectAll(); e.Handled = true;
        }
        else if (e.Key == Key.F5 && observedModel is { CanEdit: true } model)
        {
            model.Probe.RefreshCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && observedModel?.IsSurveying == true)
        {
            observedModel.StopSurveyCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && observedModel?.IsPlacing == true)
        {
            observedModel.CancelPlacement(); e.Handled = true;
        }
    }
    private void OnViewChanged(object? sender, EventArgs e)
    {
        if (ZoomReadout is not null) ZoomReadout.Text = PlanCanvas.ZoomLabel;
    }

    private void OnPositionChosen(object? sender, PlanPositionEventArgs e)
    {
        if (DataContext is not FloorPlanViewModel vm) return;
        var previousPointId = vm.SelectedPointId;
        vm.Place(e.Position);
        if (!vm.IsPlacing && vm.SelectedPointId is not null && vm.SelectedPointId != previousPointId)
        {
            PointDetails.IsExpanded = true;
            Dispatcher.BeginInvoke(new Action(() => { PointNameInput.BringIntoView(); PointNameInput.Focus(); PointNameInput.SelectAll(); }));
        }
    }
    private void OnPointSelected(object? sender, PlanPointSelectedEventArgs e)
    {
        if (DataContext is FloorPlanViewModel vm) vm.SelectPoint(e.PointId);
    }
    private void OnCanvasKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && observedModel?.IsPlacing == true) { observedModel.CancelPlacement(); e.Handled = true; }
    }
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (allowClose || DataContext is not FloorPlanViewModel vm) return;
        e.Cancel = true;
        if (checkingClose) return;
        checkingClose = true;
        try
        {
            if (await vm.CanCloseAsync())
            {
                allowClose = true;
                if (observedModel is not null) observedModel.PropertyChanged -= OnModelChanged;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
        finally { checkingClose = false; }
    }
}
