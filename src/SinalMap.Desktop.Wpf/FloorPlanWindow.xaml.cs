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
    public FloorPlanWindow() { InitializeComponent(); Services.DarkWindowTheme.Attach(this); }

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
        if (e.PropertyName == nameof(FloorPlanViewModel.SelectedPointId) && lastSelectedPointId != observedModel?.SelectedPointId)
        {
            lastSelectedPointId = observedModel?.SelectedPointId;
            Dispatcher.BeginInvoke(new Action(ScrollSelectedPointIntoView));
        }
    }

    private void ScrollSelectedPointIntoView()
    {
        if (PointList.SelectedItem is { } item) PointList.ScrollIntoView(item);
    }

    private void OnPointListSelectionChanged(object sender, SelectionChangedEventArgs e) => ScrollSelectedPointIntoView();
    private void OnZoomIn(object sender, RoutedEventArgs e) => PlanCanvas.ZoomIn();
    private void OnZoomOut(object sender, RoutedEventArgs e) => PlanCanvas.ZoomOut();
    private void OnFitImage(object sender, RoutedEventArgs e) => PlanCanvas.FitImage();
    private void OnFocusPoint(object sender, RoutedEventArgs e) => PlanCanvas.FocusSelectedPoint();
    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            PointSearchInput.Focus(); PointSearchInput.SelectAll(); e.Handled = true;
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
        if (vm.SelectedPointId is not null && vm.SelectedPointId != previousPointId)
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
        if (e.Key == Key.Escape && DataContext is FloorPlanViewModel vm) { vm.CancelPlacement(); e.Handled = true; }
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
