using SinalMap.Application;
using SinalMap.Domain;
using SinalMap.Presentation;
using SinalMap.Tests.Fakes;

namespace SinalMap.Tests;

public sealed class FloorPlanViewModelTests
{
    [Fact]
    public async Task Survey_uses_only_fresh_samples_guides_revisits_and_never_saves_results()
    {
        var h = new Harness(allowLegacyCollection: false);
        h.Wifi.Gateway = null;
        await ConfigurePlanAsync(h, prepareProbe: true);
        Assert.False(h.Probe.StartCommand.CanExecute(null));
        Assert.False(h.Model.MeasureCommand.CanExecute(null));
        var vm = h.Model;
        var first = vm.SelectedPointId;
        var level = -95;
        h.Wifi.OnRead = async (_, id, token) =>
        {
            var sample = TestData.Wifi(h.Clock, id) with { RssiDbm = level, RssiSource = "WlanQueryInterface:rssi" };
            await Task.Delay(10, token);
            h.Clock.Advance(TimeSpan.FromSeconds(1));
            return sample;
        };
        try
        {
            h.Probe.StartMonitoring();
            level = -69;
            await vm.SurveyAsync();
            Assert.Equal(1, vm.SurveyCount);
            Assert.Contains("−69,0", vm.SelectedPointResult);
            Assert.Contains("Abaixo da meta", vm.SelectedPointResult);
            await vm.ReviewCommand.ExecuteAsync();
            Assert.Equal(5, vm.PointFilterIndex);
            Assert.Single(vm.VisiblePointFeedback);
            vm.FilterMap = true;
            Assert.Single(vm.MapPoints);
            vm.SurveyGoalIndex = 2;
            Assert.Empty(vm.VisiblePointFeedback);
            Assert.Empty(vm.MapPoints);
            Assert.Contains("Na meta", vm.SelectedPointResult);
            level = -61;
            await vm.SurveyAsync();
            Assert.Contains("+8,0 dB", vm.SelectedPointResult);
            var previous = vm.SelectedPointResult;
            var pending = vm.SurveyAsync();
            Assert.True(vm.IsSurveying);
            Assert.Single(vm.MapPoints);
            Assert.False(vm.CanEdit);
            await vm.StopSurveyCommand.ExecuteAsync();
            await pending;
            Assert.Equal(previous, vm.SelectedPointResult);
            Assert.Empty(h.Icmp.Invocations);
            Assert.Equal(0, h.Projects.SaveCalls);
            await vm.AddPointCommand.ExecuteAsync();
            vm.Place(new(.3, .7));
            var second = vm.SelectedPointId;
            vm.SelectedPointId = first;
            Assert.Equal(50, vm.SurveyProgress);
            await vm.NextSurveyCommand.ExecuteAsync();
            Assert.Equal(second, vm.SelectedPointId);
            await vm.MarkRouterCommand.ExecuteAsync();
            vm.Place(new(.1, .8));
            Assert.Equal(0, vm.SurveyCount);
            Assert.True(vm.PointFeedback[0].HasPlacementMismatch);
            Assert.True(await vm.SaveAsync());
            Assert.Empty(h.Projects.Saved[^1].Measurements);
            h.Dialogs.ProjectPath = h.Dialogs.SavePath;
            await vm.OpenAsync();
            Assert.DoesNotContain(vm.PointFeedback, p => p.HasMeasurement);
        }
        finally { await h.Probe.RequestCloseAsync(); }
    }

    [Fact]
    public async Task Reference_guides_revisits_and_explains_changes_in_network_or_point()
    {
        var h = new Harness(allowLegacyCollection: false);
        await ConfigurePlanAsync(h, prepareProbe: true);
        var vm = h.Model;
        var first = vm.SelectedPointId;
        var level = -72;
        var ap = "02:00:00:00:00:01";
        h.Wifi.OnRead = async (_, id, token) =>
        {
            await Task.Delay(5, token);
            h.Clock.Advance(TimeSpan.FromSeconds(1));
            return TestData.Wifi(h.Clock, id, bssid: ap) with
            {
                RssiDbm = level,
                RssiSource = "WlanQueryInterface:rssi"
            };
        };

        try
        {
            await vm.SurveyAsync();
            await vm.AddPointCommand.ExecuteAsync();
            vm.Place(new(.3, .7));
            var second = vm.SelectedPointId;
            await vm.SurveyAsync();
            await vm.SetSurveyReferenceCommand.ExecuteAsync();
            Assert.Equal("Referência · 2 pontos", vm.SurveyReferenceSummary);
            Assert.Equal(0, vm.SurveyProgress);
            vm.MapModeIndex = 1;
            Assert.All(vm.MapPointFeedback, p => Assert.Equal("A revisitar", p.MapLabel));
            vm.MapModeIndex = 2;
            Assert.All(vm.MapPointFeedback, p => Assert.Equal("A revisitar", p.MapLabel));
            Assert.All(vm.SurveyReviewRows, row =>
            {
                Assert.Equal(-72, row.ReferenceDbm);
                Assert.Null(row.CurrentDbm);
                Assert.Null(row.DifferenceDb);
                Assert.Equal("A revisitar", row.Status);
            });

            await vm.NextSurveyCommand.ExecuteAsync();
            Assert.Equal(first, vm.SelectedPointId);
            level = -64;
            await vm.SurveyAsync();
            var row = vm.SurveyReviewRows[0];
            Assert.Equal(8, row.DifferenceDb);
            Assert.Equal("+8,0 dB", vm.MapPointFeedback[0].MapLabel);
            Assert.Equal(50, vm.SurveyProgress);
            Assert.Equal(10, row.ReferenceReadings.Count);
            Assert.Equal(10, row.CurrentReadings.Count);
            Assert.All(row.CurrentReadings, reading => Assert.Equal(-64, reading.RssiDbm));
            Assert.Equal("Na meta", row.Status);
            await vm.NextSurveyCommand.ExecuteAsync();
            Assert.Equal(second, vm.SelectedPointId);
            ap = "02:00:00:00:00:02";
            await vm.SurveyAsync();
            row = vm.SurveyReviewRows[1];
            Assert.Null(row.DifferenceDb);
            Assert.Equal(-64, row.CurrentDbm);
            Assert.Equal("Conexão diferente", row.Status);
            Assert.Equal(SignalVisualBand.Unavailable, vm.MapPointFeedback[1].Band);
            Assert.False(vm.NextSurveyCommand.CanExecute(null));

            await vm.MovePointCommand.ExecuteAsync();
            vm.Place(new(.4, .8));
            Assert.Equal("Posição alterada", vm.SurveyReviewRows[1].Status);
            Assert.True(vm.NextSurveyCommand.CanExecute(null));
            await vm.SurveyAsync();
            Assert.Equal("Ponto deslocado", vm.SurveyReviewRows[1].Status);
            Assert.Null(vm.SurveyReviewRows[1].DifferenceDb);

            Assert.True(vm.RemoveSelectedPoint(second!.Value));
            Assert.Equal(first, vm.SelectedPointId);
            Assert.Single(vm.SurveyReviewRows);
            Assert.Equal(0, h.Projects.SaveCalls);
            await vm.SaveAsync();
            Assert.Empty(h.Projects.Saved[^1].Measurements);
            h.Dialogs.ProjectPath = h.Dialogs.SavePath;
            await vm.OpenAsync();
            Assert.False(vm.HasSurveyReference);
            Assert.Equal(0, vm.MapModeIndex);
            Assert.All(vm.SurveyReviewRows, row => Assert.Null(row.ReferenceDbm));
        }
        finally { await h.Probe.RequestCloseAsync(); }
    }

    [Theory]
    [InlineData("roaming")]
    [InlineData("source")]
    [InlineData("missing")]
    [InlineData("channel")]
    [InlineData("adapter")]
    public async Task Survey_rejects_inconsistent_or_unavailable_readings(string reason)
    {
        var h = new Harness(allowLegacyCollection: false);
        await ConfigurePlanAsync(h, prepareProbe: true);
        h.Wifi.OnRead = async (index, id, token) =>
        {
            await Task.Delay(10, token);
            h.Clock.Advance(TimeSpan.FromSeconds(1));
            var sample = TestData.Wifi(h.Clock, id) with { RssiSource = "WlanQueryInterface:rssi" };
            return index == 0 ? sample : reason switch
            {
                "roaming" => sample with { Bssid = "02:00:00:00:00:02" },
                "source" => sample with { RssiSource = "quality" },
                "channel" => sample with { Channel = 11 },
                "adapter" => sample with { InterfaceId = Guid.NewGuid() },
                _ => sample with { RssiDbm = null }
            };
        };
        try
        {
            await h.Model.SurveyAsync();
            Assert.Equal(0, h.Model.SurveyCount);
            Assert.False(h.Model.IsSurveying);
            Assert.False(Assert.Single(h.Model.PointFeedback).HasMeasurement);
            Assert.True(h.Probe.IsMonitoring);
            Assert.Contains("repita", h.Model.Status, StringComparison.OrdinalIgnoreCase);
        }
        finally { await h.Probe.RequestCloseAsync(); }
    }

    [Fact]
    public async Task Cancelled_result_folder_keeps_the_original_point_until_a_successful_save()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var point = h.Model.SelectedPointId;
        h.ProbeDialogs.CancelSave = true;
        await h.Model.MeasureAsync();
        Assert.True(h.Probe.HasPendingSave);
        Assert.Empty(h.Sessions.Saved);
        Assert.False(Assert.Single(h.Model.PointFeedback).HasMeasurement);
        Assert.False(await h.Model.CanCloseAsync());
        h.ProbeDialogs.CancelSave = false;
        await h.Model.RetrySessionSaveAsync();
        Assert.Single(h.Sessions.Saved);
        var measured = Assert.Single(h.Model.PointFeedback);
        Assert.True(measured.HasMeasurement);
        Assert.Equal(point, h.Model.SelectedPointId);
        Assert.False(h.Model.IsDirty);
        Assert.True(await h.Model.CanCloseAsync());
        await h.Model.RetrySessionSaveAsync();
        Assert.Single(h.Sessions.Saved);
    }

    [Fact]
    public async Task Point_feedback_updates_after_collection_and_is_restored_when_reopening_the_project()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var initial = h.Model.PointFeedback;
        Assert.Equal(SignalVisualBand.Unmeasured, Assert.Single(initial).Band);
        await h.Model.MeasureAsync();
        var measured = h.Model.PointFeedback;
        var feedback = Assert.Single(measured);
        Assert.NotSame(initial, measured);
        Assert.Equal(SignalVisualBand.Good, feedback.Band);
        Assert.Equal("−55,0 dBm", feedback.ValueLabel);
        Assert.True(feedback.HasMeasurement);
        Assert.Equal(feedback, h.Model.SelectedPointFeedback);
        Assert.Contains("1 de 1 com RSSI", h.Model.VisualSummary);
        h.Dialogs.ProjectPath = h.Dialogs.SavePath;
        await h.Model.OpenAsync();
        Assert.Equal(feedback, Assert.Single(h.Model.PointFeedback));
        Assert.Equal(feedback, h.Model.SelectedPointFeedback);
        Assert.False(h.Model.IsDirty);
        Assert.Single(h.Sessions.Saved);
    }

    [Fact]
    public async Task Feedback_projection_keeps_its_reference_during_non_observational_refreshes()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        await h.Model.AddPointCommand.ExecuteAsync();
        h.Model.Place(new(.4, .5));
        Assert.True(await h.Model.SaveAsync());
        var feedback = h.Model.PointFeedback;
        h.Probe.SelectedInterface = h.Probe.SelectedInterface! with { Ipv4Gateway = "192.0.2.2" };
        h.Model.SelectedPointId = h.Model.Points[0].Id;
        h.Model.CancelPlacement();
        Assert.Same(feedback, h.Model.PointFeedback);
        Assert.False(h.Model.IsDirty);
        Assert.Empty(h.Icmp.Invocations);
    }

    [Fact]
    public async Task Toggling_the_visual_layer_does_not_change_project_dirty_state_or_measurements()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h);
        Assert.True(h.Model.IsDirty);
        h.Model.ShowPointResults = false;
        Assert.True(h.Model.IsDirty);
        Assert.True(await h.Model.SaveAsync());
        var feedback = h.Model.PointFeedback;
        h.Model.ShowPointResults = true;
        h.Model.ShowPointResults = false;
        Assert.False(h.Model.IsDirty);
        Assert.Same(feedback, h.Model.PointFeedback);
        Assert.Empty(h.Model.SelectedMeasurements);
        Assert.Empty(h.Sessions.Saved);
    }

    [Fact]
    public async Task Selecting_a_point_by_id_survives_temporary_nulls_from_rebinding()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var first = h.Model.Points[0];
        await h.Model.AddPointCommand.ExecuteAsync();
        h.Model.Place(new(.5, .4));
        h.Model.SelectedPointId = first.Id;
        h.Model.SelectedPoint = null;
        h.Model.SelectedPointId = null;
        Assert.Equal(first.Id, h.Model.SelectedPointId);
        Assert.Equal(first, h.Model.SelectedPoint);
        Assert.Equal(first.Id, h.Model.SelectedPointFeedback!.PointId);
        Assert.True(h.Model.CanMeasure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Live_RSSI_belongs_only_to_the_point_being_collected_and_ends_with_saved_feedback(bool cancel)
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var first = h.Model.Points[0];
        await h.Model.AddPointCommand.ExecuteAsync();
        h.Model.Place(new(.4, .5));
        var other = h.Model.SelectedPoint!;
        h.Model.SelectedPointId = first.Id;
        var observed = Signal();
        var release = Signal();
        h.Wifi.OnRead = async (sequence, id, token) =>
        {
            if (sequence > 0) await release.Task.WaitAsync(token);
            return TestData.Wifi(new ManualClock(), id) with { RssiSource = "WlanQueryInterface:rssi", RssiDbm = -62 };
        };
        h.Model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FloorPlanViewModel.LiveRssiDbm) && h.Model.LiveRssiDbm == -62)
                observed.TrySetResult();
        };
        Assert.Null(h.Model.CollectionPointId);
        Assert.Null(h.Model.LiveRssiDbm);
        var collection = h.Model.MeasureAsync();
        try
        {
            await observed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(first.Id, h.Model.CollectionPointId);
            Assert.Equal(-62, h.Model.LiveRssiDbm);
            h.Model.SelectedPointId = other.Id;
            Assert.Equal(first.Id, h.Model.SelectedPointId);
            Assert.Equal(SignalVisualBand.Unmeasured, h.Model.PointFeedback.Single(p => p.PointId == other.Id).Band);
            Assert.Empty(h.Sessions.Saved);
            if (cancel) h.Probe.Cancel();
        }
        finally
        {
            release.TrySetResult();
            await collection.WaitAsync(TimeSpan.FromSeconds(5));
        }
        Assert.Null(h.Model.CollectionPointId);
        Assert.Null(h.Model.LiveRssiDbm);
        Assert.Equal(first.Id, h.Model.SelectedPointFeedback!.PointId);
        Assert.Equal(SignalVisualBand.Moderate, h.Model.SelectedPointFeedback.Band);
        Assert.Equal("−62,0 dBm", h.Model.SelectedPointFeedback.ValueLabel);
        Assert.Equal(cancel, h.Model.SelectedPointFeedback.IsPartial);
        Assert.Single(h.Sessions.Saved);
        Assert.False(h.Model.IsDirty);
    }

    [Fact]
    public async Task Sidebar_and_map_choose_the_same_last_link_when_completion_timestamps_are_equal()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h);
        Assert.True(await h.Model.SaveAsync());
        var project = h.Projects.Saved[^1];
        var point = project.Points[0];
        var first = new PlacedMeasurement(Guid.NewGuid(), point.Id, point.Name, point.Position, project.Router!,
            Path.GetFullPath(Path.Combine(Path.GetTempPath(), "coleta-anterior-ficticia.json")), DateTimeOffset.UtcNow,
            false, 60, -45, -45, -45);
        var last = first with { SessionId = Guid.NewGuid(), RssiMinimumDbm = -77, RssiMeanDbm = -77, RssiMaximumDbm = -77 };
        await h.Projects.SaveAsync(project with { Measurements = [first, last] }, h.Dialogs.SavePath!, default);
        h.Dialogs.ProjectPath = h.Dialogs.SavePath;
        await h.Model.OpenAsync();
        Assert.Equal(last, h.Model.SelectedMeasurements[0]);
        Assert.Contains("-77", h.Model.LatestRssi);
        Assert.Equal("−77,0 dBm", h.Model.SelectedPointFeedback!.ValueLabel);
        Assert.Equal(SignalVisualBand.Weak, h.Model.SelectedPointFeedback.Band);
        Assert.Empty(h.Sessions.Saved);
        Assert.Empty(h.Icmp.Invocations);
    }

    [Fact]
    public async Task Moving_the_router_preserves_the_saved_placement_and_identifies_the_difference()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        await h.Model.MeasureAsync();
        var original = Assert.Single(h.Model.SelectedMeasurements);
        await h.Model.MarkRouterCommand.ExecuteAsync();
        h.Model.Place(new(.9, .9));
        Assert.NotEqual(original.RouterPosition, h.Model.Router);
        Assert.Equal(original, Assert.Single(h.Model.SelectedMeasurements));
        Assert.Contains("marcações atuais diferem", h.Model.LatestRssiHint);
        Assert.True(h.Model.IsDirty);
    }

    [Fact]
    public async Task Renaming_a_point_preserves_its_selection_when_the_list_publishes_a_temporary_null()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var id = h.Model.SelectedPointId;
        h.Model.SelectedPointName = "Caixa renomeado";
        h.Model.SelectedPoint = null;
        Assert.Equal(id, h.Model.SelectedPointId);
        Assert.Equal("Caixa renomeado", h.Model.SelectedPointName);
        Assert.Equal(h.Model.SelectedPoint, Assert.Single(h.Model.Points));
        Assert.True(h.Model.CanMeasure);
    }

    [Fact]
    public async Task Multiple_marks_follow_the_saved_route_after_reordering()
    {
        var h = new Harness(allowLegacyCollection: false);
        await ConfigurePlanAsync(h);
        var vm = h.Model;
        var first = vm.SelectedPointId!.Value;

        await vm.AddRouteCommand.ExecuteAsync();
        vm.Place(new(.2, .6));
        Assert.True(vm.IsPlacing);
        var second = vm.SelectedPointId!.Value;
        vm.Place(new(.3, .6));
        var third = vm.SelectedPointId!.Value;
        vm.CancelPlacement();
        Assert.False(vm.IsPlacing);

        await vm.MoveEarlierCommand.ExecuteAsync();
        Assert.Equal(new[] { first, third, second }, vm.Points.Select(p => p.Id));
        Assert.Equal(2, vm.SelectedPointFeedback!.Number);
        await vm.NextSurveyCommand.ExecuteAsync();
        Assert.Equal(second, vm.SelectedPointId);
        Assert.False(vm.MoveLaterCommand.CanExecute(null));
        Assert.True(await vm.SaveAsync());
        h.Dialogs.ProjectPath = h.Dialogs.SavePath;
        await vm.OpenAsync();
        Assert.Equal(new[] { first, third, second }, vm.Points.Select(p => p.Id));
        Assert.Empty(h.Projects.Saved[^1].Measurements);
    }

    [Fact]
    public async Task Walk_records_observed_access_point_transitions_without_inferring_roaming_across_gaps()
    {
        var h = new Harness(allowLegacyCollection: false);
        await ConfigurePlanAsync(h, prepareProbe: true);
        var walk = h.Model.Walk;
        var observed = Signal();
        h.Wifi.OnRead = async (index, id, token) =>
        {
            if (index >= 8)
            {
                observed.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }

            await Task.Delay(5, token);
            h.Clock.Advance(TimeSpan.FromSeconds(index == 7 ? 5 : 1));
            var sample = TestData.Wifi(h.Clock, id) with { RssiSource = "WlanQueryInterface:rssi" };
            return index switch
            {
                2 => sample with { Bssid = "02:00:00:00:00:02" },
                3 => sample with { State = WifiConnectionState.Disconnected, Bssid = null },
                4 => sample with { State = WifiConnectionState.Unavailable, Bssid = null,
                    Issues = [new(IssueKind.NativeError, "Consulta", "Simulado", 5)] },
                5 => sample with { Bssid = "02:00:00:00:00:03" },
                6 => sample with { SsidHex = "616263" },
                7 => sample with { SsidHex = "616263", Bssid = "02:00:00:00:00:04" },
                _ => sample
            };
        };

        try
        {
            await walk.StartCommand.ExecuteAsync();
            await observed.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await walk.StopCommand.ExecuteAsync();

            Assert.Equal(new[]
            {
                AccessPointEventKind.Initial,
                AccessPointEventKind.AccessPointChanged,
                AccessPointEventKind.Disconnected,
                AccessPointEventKind.Unavailable,
                AccessPointEventKind.Recovered,
                AccessPointEventKind.NetworkChanged,
                AccessPointEventKind.ObservationGap
            }, walk.Events.Reverse().Select(e => e.Kind));
            Assert.Contains("(5)", walk.Events.Single(e => e.Kind == AccessPointEventKind.Unavailable).Details);
            Assert.False(walk.IsActive);
            Assert.Equal(0, h.Projects.SaveCalls);
            Assert.Empty(h.Icmp.Invocations);
            Assert.True(await h.Model.SaveAsync());
            h.Dialogs.ProjectPath = h.Dialogs.SavePath;
            await h.Model.OpenAsync();
            Assert.Empty(walk.Events);
        }
        finally { await h.Probe.RequestCloseAsync(); }
    }

    [Fact]
    public async Task Import_router_and_points_form_a_manual_placement_without_collecting()
    {
        var h = new Harness();
        await h.Model.ImportAsync();
        Assert.True(h.Model.HasProject);
        Assert.True(h.Model.IsDirty);
        Assert.Null(h.Model.Router);
        Assert.Equal(FloorPlanPlacementMode.Router, h.Model.PlacementMode);
        h.Model.Place(new(.2, .3));
        Assert.Equal(new PlanPosition(.2, .3), h.Model.Router);
        await h.Model.AddPointCommand.ExecuteAsync();
        h.Model.Place(new(.7, .8));
        Assert.Equal(new PlanPosition(.7, .8), Assert.Single(h.Model.Points).Position);
        h.Model.SelectedPointName = "Caixa de teste";
        Assert.Equal("Caixa de teste", h.Model.SelectedPoint!.Name);
        Assert.False(h.Model.CanMeasure);
        Assert.Empty(h.Icmp.Invocations);
        Assert.Empty(h.Sessions.Saved);
        Assert.Equal(0, h.Wifi.Calls);
        var point = h.Model.SelectedPoint;
        await h.Model.MovePointCommand.ExecuteAsync();
        h.Model.Place(new(2, .5));
        Assert.Equal(point, h.Model.SelectedPoint);
        h.Model.CancelPlacement();
        Assert.Equal(FloorPlanPlacementMode.Select, h.Model.PlacementMode);
    }

    [Fact]
    public async Task Cancelling_dialogs_preserves_the_current_project_and_does_not_start_acquisition()
    {
        var h = new Harness();
        h.Dialogs.ImagePath = null;
        await h.Model.ImportAsync();
        Assert.False(h.Model.HasProject);
        Assert.Equal(0, h.Images.ReadCalls);
        h.Dialogs.ImagePath = "planta.png";
        await h.Model.ImportAsync();
        h.Model.ProjectName = "Projeto preservado";
        h.Dialogs.UnsavedChoice = UnsavedProjectChoice.Cancel;
        await h.Model.ImportAsync();
        await h.Model.OpenAsync();
        Assert.Equal(1, h.Images.ReadCalls);
        Assert.Equal("Projeto preservado", h.Model.ProjectName);
        h.Dialogs.SavePath = null;
        Assert.False(await h.Model.SaveAsync());
        Assert.True(h.Model.IsDirty);
        Assert.Empty(h.Projects.Saved);
        Assert.Empty(h.Icmp.Invocations);
        Assert.Empty(h.Sessions.Saved);
    }

    [Fact]
    public async Task Failed_image_import_preserves_the_previous_image_and_markers()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h);
        var bytes = h.Model.ImageBytes;
        var router = h.Model.Router;
        var point = h.Model.SelectedPoint;
        h.Dialogs.UnsavedChoice = UnsavedProjectChoice.Discard;
        h.Images.Fail = true;
        await h.Model.ImportAsync();
        Assert.True(h.Model.HasError);
        Assert.Same(bytes, h.Model.ImageBytes);
        Assert.Equal(router, h.Model.Router);
        Assert.Equal(point, h.Model.SelectedPoint);
        Assert.True(h.Model.IsDirty);
        Assert.Empty(h.Sessions.Saved);
    }

    [Fact]
    public async Task Save_and_reopen_restore_the_plan_without_loading_or_creating_a_measurement()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h);
        h.Model.ProjectName = "Loja de teste salva";
        var router = h.Model.Router;
        var point = h.Model.SelectedPoint;
        Assert.True(await h.Model.SaveAsync());
        Assert.False(h.Model.IsDirty);
        h.Model.ProjectName = "Alteração em memória";
        h.Dialogs.UnsavedChoice = UnsavedProjectChoice.Discard;
        h.Dialogs.ProjectPath = h.Dialogs.SavePath;
        await h.Model.OpenAsync();
        Assert.Equal("Loja de teste salva", h.Model.ProjectName);
        Assert.Equal(router, h.Model.Router);
        Assert.Equal(point, h.Model.SelectedPoint);
        Assert.False(h.Model.IsDirty);
        Assert.Empty(h.Model.SelectedMeasurements);
        Assert.Equal(0, h.Wifi.Calls);
        Assert.Empty(h.Icmp.Invocations);
        Assert.Empty(h.Sessions.Saved);
    }

    [Fact]
    public async Task Measurement_saves_the_original_JSON_then_links_and_saves_the_project()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var point = h.Model.SelectedPoint!;
        var router = h.Model.Router!;
        await h.Model.MeasureAsync();
        var saved = Assert.Single(h.Sessions.Saved);
        var measurement = Assert.Single(h.Model.SelectedMeasurements);
        Assert.Equal(saved.Session.SessionId, measurement.SessionId);
        Assert.Equal(saved.Path, measurement.SessionPath);
        Assert.Equal(point.Id, measurement.PointId);
        Assert.Equal(point.Name, measurement.PointName);
        Assert.Equal(point.Position, measurement.PointPosition);
        Assert.Equal(router, measurement.RouterPosition);
        Assert.Equal(60, measurement.RssiCount);
        Assert.Equal(-55, measurement.RssiMinimumDbm);
        Assert.Equal(-55, measurement.RssiMeanDbm);
        Assert.Equal(-55, measurement.RssiMaximumDbm);
        Assert.False(measurement.Cancelled);
        Assert.Equal(2, h.Projects.SaveCalls);
        Assert.Empty(h.Projects.Saved[0].Measurements);
        Assert.Equal(measurement, Assert.Single(h.Projects.Saved[1].Measurements));
        Assert.False(h.Model.IsDirty);
        Assert.False(h.Model.HasError);
        Assert.False(h.Probe.HasPendingSave);
        Assert.Equal(60, h.Icmp.Invocations.Count);
        Assert.False(h.Model.CanMovePoint);
        Assert.False(h.Model.RemoveSelectedPoint(point.Id));
    }

    [Fact]
    public async Task Cancelling_a_collection_links_the_saved_partial_session_to_the_original_point()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var entered = Signal();
        h.Wifi.OnRead = async (_, _, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return null!;
        };
        var point = h.Model.SelectedPoint!;
        var collection = h.Model.MeasureAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        h.Probe.Cancel();
        await collection.WaitAsync(TimeSpan.FromSeconds(5));
        var saved = Assert.Single(h.Sessions.Saved);
        var measurement = Assert.Single(h.Model.SelectedMeasurements);
        Assert.True(saved.Session.Cancelled);
        Assert.True(measurement.Cancelled);
        Assert.Equal(point.Position, measurement.PointPosition);
        Assert.Equal(saved.Path, measurement.SessionPath);
        Assert.Equal(0, measurement.RssiCount);
        Assert.Null(measurement.RssiMeanDbm);
        Assert.False(h.Probe.HasPendingSave);
        Assert.False(h.Model.IsDirty);
    }

    [Fact]
    public async Task Project_save_failure_preserves_the_successful_JSON_and_retry_does_not_duplicate_it()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        h.Projects.FailAtSaveCall = 2;
        await h.Model.MeasureAsync();
        var saved = Assert.Single(h.Sessions.Saved);
        var measurement = Assert.Single(h.Model.SelectedMeasurements);
        Assert.Equal(saved.Path, measurement.SessionPath);
        Assert.True(h.Model.HasError);
        Assert.True(h.Model.IsDirty);
        Assert.False(h.Probe.HasPendingSave);
        Assert.Empty(Assert.Single(h.Projects.Saved).Measurements);
        h.Projects.FailAtSaveCall = null;
        Assert.True(await h.Model.SaveAsync());
        Assert.Single(h.Sessions.Saved);
        Assert.Equal(1, h.Sessions.SaveCalls);
        Assert.Equal(measurement, Assert.Single(h.Projects.Saved[^1].Measurements));
        Assert.False(h.Model.IsDirty);
        Assert.False(h.Model.HasError);
    }

    [Fact]
    public async Task JSON_save_failure_creates_no_link_and_successful_retry_creates_one_link_only()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var point = h.Model.SelectedPoint;
        var router = h.Model.Router;
        h.Sessions.Fail = true;
        await h.Model.MeasureAsync();
        Assert.True(h.Probe.HasPendingSave);
        Assert.Empty(h.Model.SelectedMeasurements);
        Assert.Empty(h.Sessions.Saved);
        Assert.False(h.Model.CanEdit);
        await h.Model.MarkRouterCommand.ExecuteAsync();
        h.Model.Place(new(.9, .9));
        h.Model.SelectedPointName = "Alteração bloqueada";
        Assert.Equal(router, h.Model.Router);
        Assert.Equal(point, h.Model.SelectedPoint);
        h.Sessions.Fail = false;
        await h.Model.RetrySessionSaveAsync();
        Assert.Single(h.Sessions.Saved);
        var measurement = Assert.Single(h.Model.SelectedMeasurements);
        Assert.Equal(point!.Name, measurement.PointName);
        Assert.Equal(point.Position, measurement.PointPosition);
        Assert.Equal(router, measurement.RouterPosition);
        Assert.False(h.Probe.HasPendingSave);
        Assert.False(h.Model.IsDirty);
        var calls = h.Sessions.SaveCalls;
        await h.Model.RetrySessionSaveAsync();
        Assert.Equal(calls, h.Sessions.SaveCalls);
        Assert.Single(h.Model.SelectedMeasurements);
    }

    [Fact]
    public async Task Editing_and_closing_are_blocked_while_collection_save_is_in_progress()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        var point = h.Model.SelectedPoint;
        var router = h.Model.Router;
        h.Sessions.Hold = Signal();
        var measurement = h.Model.MeasureAsync();
        await h.Sessions.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(h.Model.CanEdit);
        Assert.False(h.Model.CanMeasure);
        Assert.False(await h.Model.CanCloseAsync());
        h.Model.Place(new(.1, .9));
        h.Model.SelectedPointName = "Não aplicado";
        h.Model.ProjectName = "Não aplicado";
        h.Model.SelectedPoint = null;
        await h.Model.AddPointCommand.ExecuteAsync();
        Assert.Single(h.Model.Points);
        Assert.Equal(point, h.Model.SelectedPoint);
        Assert.Equal(router, h.Model.Router);
        h.Sessions.Hold.TrySetResult();
        await measurement.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(point!.Position, Assert.Single(h.Model.SelectedMeasurements).PointPosition);
        Assert.True(h.Model.CanEdit);
    }

    [Fact]
    public async Task Clean_plan_requires_close_review_while_its_presave_is_pending_before_probe_starts()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        Assert.True(await h.Model.SaveAsync());
        Assert.False(h.Model.IsDirty);
        Assert.False(h.Model.RequiresCloseReview);
        h.Projects.HoldAtSaveCall = 2;
        h.Projects.Hold = Signal();
        var measurement = h.Model.MeasureAsync();
        await h.Projects.Held.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(h.Model.IsDirty);
        Assert.False(h.Probe.IsBusy);
        Assert.True(h.Model.RequiresCloseReview);
        Assert.False(await h.Model.CanCloseAsync());
        Assert.Empty(h.Sessions.Saved);
        h.Projects.Hold.TrySetResult();
        await measurement.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(h.Model.SelectedMeasurements);
        Assert.False(h.Model.RequiresCloseReview);
        Assert.True(await h.Model.CanCloseAsync());
    }

    [Fact]
    public async Task Initial_project_save_failure_or_cancelled_save_dialog_prevents_a_collection()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        h.Dialogs.SavePath = null;
        await h.Model.MeasureAsync();
        Assert.Empty(h.Sessions.Saved);
        Assert.Empty(h.Icmp.Invocations);
        Assert.True(h.Model.IsDirty);
        h.Dialogs.SavePath = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "projeto-ficticio.sinalmap-planta.json"));
        h.Projects.FailAtSaveCall = 1;
        await h.Model.MeasureAsync();
        Assert.True(h.Model.HasError);
        Assert.Empty(h.Sessions.Saved);
        Assert.Empty(h.Icmp.Invocations);
        Assert.False(h.Probe.HasPendingSave);
    }

    [Fact]
    public async Task Cancelling_close_leaves_the_probe_and_plan_usable()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        h.Dialogs.UnsavedChoice = UnsavedProjectChoice.Cancel;
        Assert.False(await h.Model.CanCloseAsync());
        Assert.True(h.Model.CanEdit);
        Assert.True(h.Probe.CanReplaceSession);
        Assert.True(h.Probe.StartCommand.CanExecute(null));
        await h.Model.MeasureAsync();
        Assert.Single(h.Sessions.Saved);
        Assert.Single(h.Model.SelectedMeasurements);
    }

    [Fact]
    public async Task Opening_history_and_collecting_outside_the_plan_do_not_create_placement_links()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        await h.Probe.OpenAsync("coleta-ficticia.json");
        Assert.Empty(h.Model.SelectedMeasurements);
        await h.Probe.StartAsync();
        Assert.Single(h.Sessions.Saved);
        Assert.Empty(h.Model.SelectedMeasurements);
        Assert.True(h.Model.IsDirty);
    }

    [Fact]
    public async Task Unknown_RSSI_sources_are_not_projected_as_measured_values_on_the_plan()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        h.Wifi.OnRead = (_, id, _) => Task.FromResult(TestData.Wifi(new ManualClock(), id) with { RssiSource = "desconhecida" });
        await h.Model.MeasureAsync();
        var measurement = Assert.Single(h.Model.SelectedMeasurements);
        Assert.Equal(0, measurement.RssiCount);
        Assert.Null(measurement.RssiMinimumDbm);
        Assert.Null(measurement.RssiMeanDbm);
        Assert.Null(measurement.RssiMaximumDbm);
        Assert.Equal("—", h.Model.LatestRssi);
        Assert.Single(h.Sessions.Saved);
        Assert.False(h.Model.IsDirty);
    }

    [Fact]
    public async Task A_project_at_the_measurement_limit_cannot_start_another_collection()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h, prepareProbe: true);
        Assert.True(await h.Model.SaveAsync());
        var initial = h.Projects.Saved[^1];
        var point = Assert.Single(initial.Points);
        var template = new PlacedMeasurement(Guid.NewGuid(), point.Id, point.Name, point.Position, initial.Router!,
            Path.GetFullPath(Path.Combine(Path.GetTempPath(), "coleta-no-limite-ficticia.json")), DateTimeOffset.UtcNow,
            false, 0, null, null, null);
        var full = initial with
        {
            Measurements = Enumerable.Range(0, FloorPlanValidation.MaximumMeasurements)
                .Select(_ => template with { SessionId = Guid.NewGuid() }).ToArray()
        };
        await h.Projects.SaveAsync(full, h.Dialogs.SavePath!, default);
        h.Dialogs.ProjectPath = h.Dialogs.SavePath;
        await h.Model.OpenAsync();
        Assert.Equal(FloorPlanValidation.MaximumMeasurements, h.Model.SelectedMeasurements.Count);
        Assert.False(h.Model.CanMeasure);
        Assert.False(h.Model.MeasureCommand.CanExecute(null));
        await h.Model.MeasureAsync();
        Assert.Empty(h.Sessions.Saved);
        Assert.Empty(h.Icmp.Invocations);
    }

    [Fact]
    public async Task Search_sort_and_filter_preserve_point_numbers_positions_and_the_saved_project()
    {
        var h = new Harness();
        await ConfigurePlanAsync(h);
        h.Model.SelectedPointName = "Estoque";
        var stock = h.Model.SelectedPoint!;
        await h.Model.AddPointCommand.ExecuteAsync(); h.Model.Place(new(.3, .4)); h.Model.SelectedPointName = "Caixa";
        Assert.True(await h.Model.SaveAsync());
        h.Model.SortPointsByName = true;
        Assert.Equal(new[] { "Caixa", "Estoque" }, h.Model.VisiblePointFeedback.Select(p => p.Name));
        Assert.Equal(new[] { 2, 1 }, h.Model.VisiblePointFeedback.Select(p => p.Number));
        h.Model.PointSearch = "  ESTO  ";
        Assert.Equal(stock.Id, Assert.Single(h.Model.VisiblePointFeedback).PointId);
        h.Model.PointFilterIndex = 2;
        Assert.True(h.Model.HasNoVisiblePoints);
        Assert.Equal(stock.Position, h.Model.Points.Single(p => p.Id == stock.Id).Position);
        Assert.False(h.Model.IsDirty);
        Assert.Equal(1, h.Projects.SaveCalls);
    }

    [Fact]
    public async Task Choosing_a_hidden_point_reveals_it_and_null_list_selection_does_not_clear_the_target()
    {
        var h = new Harness(); await ConfigurePlanAsync(h);
        var first = h.Model.SelectedPoint!;
        await h.Model.AddPointCommand.ExecuteAsync(); h.Model.Place(new(.1, .1)); h.Model.SelectedPointName = "Caixa";
        h.Model.PointSearch = "Inexistente"; h.Model.PointFilterIndex = 2;
        h.Model.SelectPoint(first.Id);
        Assert.Equal("", h.Model.PointSearch);
        Assert.Equal(0, h.Model.PointFilterIndex);
        Assert.Contains(h.Model.VisiblePointFeedback, p => p.PointId == first.Id);
        h.Model.SelectedPointId = null;
        Assert.Equal(first.Id, h.Model.SelectedPointId);
        Assert.StartsWith("01 ·", h.Model.SelectedPointTitle);
    }

    [Fact]
    public async Task Next_unmeasured_uses_the_route_order_and_wraps_without_starting_a_measurement()
    {
        var h = new Harness(); await ConfigurePlanAsync(h, prepareProbe: true);
        var measured = h.Model.SelectedPoint!; await h.Model.MeasureAsync();
        await h.Model.AddPointCommand.ExecuteAsync(); h.Model.Place(new(.2, .2)); var second = h.Model.SelectedPoint!;
        await h.Model.AddPointCommand.ExecuteAsync(); h.Model.Place(new(.4, .4)); var third = h.Model.SelectedPoint!;
        await h.Model.SaveAsync();
        h.Model.SelectPoint(measured.Id); h.Model.PointFilterIndex = 2;
        await h.Model.NextUnmeasuredCommand.ExecuteAsync();
        Assert.Equal(second.Id, h.Model.SelectedPointId);
        Assert.Equal(0, h.Model.PointFilterIndex);
        await h.Model.NextUnmeasuredCommand.ExecuteAsync(); Assert.Equal(third.Id, h.Model.SelectedPointId);
        await h.Model.NextUnmeasuredCommand.ExecuteAsync(); Assert.Equal(second.Id, h.Model.SelectedPointId);
        Assert.Single(h.Sessions.Saved);
        Assert.False(h.Model.IsDirty);
    }

    [Fact]
    public async Task Review_filter_distinguishes_missing_RSSI_from_unmeasured_points_and_caches_monitor_updates()
    {
        var h = new Harness(); await ConfigurePlanAsync(h, prepareProbe: true);
        h.Wifi.OnRead = (_, id, _) => Task.FromResult(TestData.Wifi(new ManualClock(), id) with { RssiSource = "desconhecida" });
        await h.Model.MeasureAsync();
        h.Model.PointFilterIndex = 3;
        Assert.Equal(SignalVisualBand.Unavailable, Assert.Single(h.Model.VisiblePointFeedback).Band);
        h.Model.PointFilterIndex = 1;
        Assert.Empty(h.Model.VisiblePointFeedback);
        Assert.False(h.Model.NextUnmeasuredCommand.CanExecute(null));
        var list = h.Model.VisiblePointFeedback;
        h.Probe.SelectedInterface = h.Probe.SelectedInterface! with { Ipv4Gateway = "192.0.2.2" };
        Assert.Same(list, h.Model.VisiblePointFeedback);
        await h.Model.ClearPointFiltersCommand.ExecuteAsync();
        Assert.Single(h.Model.VisiblePointFeedback);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Review_filter_keeps_partial_or_stale_results_even_when_they_have_RSSI(bool partial)
    {
        var h = new Harness(); await ConfigurePlanAsync(h, prepareProbe: true);
        await h.Model.MeasureAsync();
        var saved = h.Projects.Saved[^1];
        var changed = partial ? saved with { Measurements = saved.Measurements.Select(m => m with { Cancelled = true }).ToArray() } :
            saved with { Router = new(.9, .9) };
        await h.Projects.SaveAsync(changed, h.Dialogs.SavePath!, default);
        h.Dialogs.ProjectPath = h.Dialogs.SavePath; await h.Model.OpenAsync();
        h.Model.PointFilterIndex = 3;
        var result = Assert.Single(h.Model.VisiblePointFeedback);
        Assert.True(result.IsPartial || result.HasPlacementMismatch);
        Assert.True(result.HasMeasurement);
        Assert.False(h.Model.IsDirty);
    }

    [Fact]
    public async Task Starting_and_cancelling_a_new_mark_clears_list_filters_without_creating_a_point()
    {
        var h = new Harness(); await ConfigurePlanAsync(h); await h.Model.SaveAsync();
        h.Model.PointSearch = "Inexistente"; h.Model.PointFilterIndex = 2;
        await h.Model.AddPointCommand.ExecuteAsync();
        Assert.True(h.Model.IsPlacing);
        Assert.Equal("", h.Model.PointSearch); Assert.Equal(0, h.Model.PointFilterIndex);
        await h.Model.CancelPlacementCommand.ExecuteAsync();
        Assert.False(h.Model.IsPlacing);
        Assert.Single(h.Model.Points);
        Assert.False(h.Model.IsDirty);
    }

    private static async Task ConfigurePlanAsync(Harness h, bool prepareProbe = false)
    {
        await h.Model.ImportAsync();
        h.Model.Place(new(.2, .3));
        await h.Model.AddPointCommand.ExecuteAsync();
        h.Model.Place(new(.7, .8));
        if (prepareProbe) await h.Probe.RefreshAsync();
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Harness
    {
        public ManualClock Clock { get; } = new();
        public FakeWifi Wifi { get; }
        public FakeIcmp Icmp { get; }
        public SessionStore Sessions { get; } = new();
        public ProjectStore Projects { get; } = new();
        public Dialogs Dialogs { get; } = new();
        public Images Images { get; } = new();
        public ProbeDialogs ProbeDialogs { get; } = new();
        public ProbeViewModel Probe { get; }
        public FloorPlanViewModel Model { get; }
        public Harness(bool allowLegacyCollection = true)
        {
            var clock = Clock;
            Wifi = new(clock);
            Wifi.OnRead = (_, id, _) => Task.FromResult(TestData.Wifi(clock, id) with { RssiSource = "WlanQueryInterface:rssi" });
            Icmp = new(clock);
            Probe = new(Wifi, Icmp, clock, Sessions, (_, _) => TestData.Session(), ProbeDialogs,
                Path.Combine(Path.GetTempPath(), "sinalmap-plan-simulated"), allowLegacyCollection: allowLegacyCollection);
            Model = new(Probe, Projects, Dialogs, Images);
        }
    }

    private sealed class Dialogs : IFloorPlanDialogs
    {
        public string? ImagePath { get; set; } = "planta.png";
        public string? ProjectPath { get; set; }
        public string? SavePath { get; set; } = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "loja-ficticia.sinalmap-planta.json"));
        public UnsavedProjectChoice UnsavedChoice { get; set; } = UnsavedProjectChoice.Cancel;
        public string? ChooseImage() => ImagePath;
        public string? ChooseProject() => ProjectPath;
        public string? ChooseSavePath(string? currentPath) => SavePath;
        public UnsavedProjectChoice ConfirmUnsavedChanges() => UnsavedChoice;
    }

    private sealed class Images : IFloorPlanImageLoader
    {
        public int ReadCalls { get; private set; }
        public bool Fail { get; set; }
        public Task<FloorPlanImage> ReadAsync(string path, CancellationToken cancellationToken)
        {
            ReadCalls++;
            if (Fail) throw new IOException("Falha simulada na importação.");
            return Task.FromResult(new FloorPlanImage("planta.png", Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+j0ioAAAAASUVORK5CYII="), 1, 1));
        }
        public void Validate(FloorPlanImage image) { }
    }

    private sealed class ProjectStore : IFloorPlanProjectStore
    {
        private readonly Dictionary<string, FloorPlanProject> files = new(StringComparer.Ordinal);
        public List<FloorPlanProject> Saved { get; } = [];
        public int SaveCalls { get; private set; }
        public int? FailAtSaveCall { get; set; }
        public int? HoldAtSaveCall { get; set; }
        public TaskCompletionSource? Hold { get; set; }
        public TaskCompletionSource Held { get; } = Signal();
        public Task<FloorPlanProject> ReadAsync(string path, CancellationToken cancellationToken) => Task.FromResult(files[path]);
        public async Task SaveAsync(FloorPlanProject project, string path, CancellationToken cancellationToken)
        {
            FloorPlanValidation.Validate(project);
            if (++SaveCalls == FailAtSaveCall) throw new IOException("Falha simulada no projeto.");
            if (SaveCalls == HoldAtSaveCall && Hold is not null)
            {
                Held.TrySetResult();
                await Hold.Task;
            }
            files[path] = project;
            Saved.Add(project);
        }
    }

    private sealed class SessionStore : ISessionStore
    {
        public List<(ProbeSession Session, string Path)> Saved { get; } = [];
        public int SaveCalls { get; private set; }
        public bool Fail { get; set; }
        public TaskCompletionSource Started { get; } = Signal();
        public TaskCompletionSource? Hold { get; set; }
        public async Task SaveAsync(ProbeSession session, string path, CancellationToken cancellationToken)
        {
            SaveCalls++;
            Started.TrySetResult();
            if (Hold is not null) await Hold.Task;
            if (Fail) throw new IOException("Falha simulada no JSON da coleta.");
            Saved.Add((session, path));
        }
    }

    private sealed class ProbeDialogs : IProbeDialogs
    {
        public bool CancelSave { get; set; }
        public string? ChooseOutputFolder(string currentFolder) => CancelSave ? null : currentFolder;
        public string? ChooseSessionFile() => null;
        public bool ConfirmDiscard() => false;
    }
}
