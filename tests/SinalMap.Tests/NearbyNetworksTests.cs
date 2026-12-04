using SinalMap.Application;
using SinalMap.Domain;
using SinalMap.Infrastructure.Windows;
using SinalMap.Infrastructure.Windows.Native;
using SinalMap.Presentation;
using SinalMap.Tests.Fakes;

namespace SinalMap.Tests;

public sealed class NearbyNetworksTests
{
    [Fact]
    public async Task Native_cache_read_preserves_BSS_RSSI_timestamp_and_bounded_IEs_without_scanning()
    {
        var api = new FakeWlanApi { BssInformationElements = [WifiChannelTests.Ht(6)] };
        var reader = new WindowsNearbyWifiReader(api, new ManualClock());
        var snapshot = await reader.ReadAsync(TestData.InterfaceId, default);
        var network = Assert.Single(snapshot.Networks);
        Assert.Equal(-99, network.RssiDbm);
        Assert.Equal(6, network.Channel);
        Assert.Equal(20, network.WidthMhz);
        Assert.Equal(api.BssEntries[0].HostTimestamp, network.HostTimestamp);
        Assert.Equal(0, api.ScanCalls); Assert.Empty(api.Queries);
        Assert.Equal(api.AllocationCount, api.FreeCount); Assert.Equal(1, api.CloseCount);
    }

    [Fact]
    public async Task API_errors_and_malformed_buffers_keep_native_codes_and_release_resources()
    {
        var api = new FakeWlanApi { BssCode = 5 };
        var denied = await new WindowsNearbyWifiReader(api, new ManualClock()).ReadAsync(TestData.InterfaceId, default);
        Assert.Equal(5u, Assert.Single(denied.Issues).NativeCode);
        Assert.Empty(denied.Networks); Assert.Equal(api.AllocationCount, api.FreeCount);
        foreach (var invalid in new[] { new FakeWlanApi { BssDeclaredCount = 5000 }, new FakeWlanApi { BssDeclaredSize = 7 },
                     new FakeWlanApi { BssEntries = [FakeWlanApi.Bss() with { IeOffset = 1, IeSize = 22 }] } })
        {
            var result = await new WindowsNearbyWifiReader(invalid, new ManualClock()).ReadAsync(TestData.InterfaceId, default);
            Assert.Empty(result.Networks); Assert.Equal(IssueKind.InvalidData, Assert.Single(result.Issues).Kind);
            Assert.Equal(invalid.AllocationCount, invalid.FreeCount); Assert.Equal(1, invalid.CloseCount);
        }
    }

    [Fact]
    public async Task Duplicate_BSSIDs_keep_the_newest_advertisement_and_missing_width_stays_null()
    {
        var newest = FakeWlanApi.Bss();
        var api = new FakeWlanApi { BssEntries = [newest with { HostTimestamp = 1, Rssi = -30 }, newest] };
        var network = Assert.Single((await new WindowsNearbyWifiReader(api, new ManualClock()).ReadAsync(TestData.InterfaceId, default)).Networks);
        Assert.Equal(newest.Rssi, network.RssiDbm); Assert.Null(network.WidthMhz);
        Assert.Contains(network.Issues, issue => issue.Operation == "BSS width");
    }

    [Fact]
    public async Task Abandoned_native_work_retains_ownership_until_return_and_blocks_a_second_query()
    {
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new FakeWlanApi { BeforeAllBss = () => { started.SetResult(); release.Wait(); } };
        var reader = new WindowsNearbyWifiReader(api, new ManualClock());
        using var cancellation = new CancellationTokenSource();
        var reading = reader.ReadAsync(TestData.InterfaceId, cancellation.Token);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); cancellation.Cancel();
            try
            {
                // Em um executor ocupado, o limite pode vencer antes da continuação que cancela.
                var result = await reading;
                Assert.Equal(IssueKind.ObservationTimeout, Assert.Single(result.Issues).Kind);
            }
            catch (OperationCanceledException) { Assert.True(cancellation.IsCancellationRequested); }
            Assert.Equal(0, api.CloseCount);
            var busy = await reader.ReadAsync(TestData.InterfaceId, default);
            Assert.Equal(IssueKind.Busy, Assert.Single(busy.Issues).Kind);
        }
        finally
        {
            release.Set(); await api.Closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        Assert.Equal(api.AllocationCount, api.FreeCount);
    }

    [Fact]
    public async Task An_already_cancelled_query_never_starts_native_work()
    {
        var api = new FakeWlanApi();
        var reader = new WindowsNearbyWifiReader(api, new ManualClock());
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync(TestData.InterfaceId, cancellation.Token));
        Assert.Equal(0, api.AllBssCalls); Assert.Equal(0, api.AllocationCount); Assert.Equal(0, api.CloseCount);
    }

    [Fact]
    public void View_changes_band_preserves_unknowns_and_rejects_late_or_wrong_interface_results()
    {
        var id = Guid.NewGuid(); var model = new NearbyNetworksViewModel(); model.Begin(id);
        var own = WifiChannelTests.Network("02:00:00:00:00:01", 5180000);
        var stamp = new ClockStamp(WifiChannelTests.Now, 0);
        model.DescribeConnection(new(id, stamp, stamp, WifiConnectionState.Connected, "Rede fictícia", "74657374", own.Bssid,
            -50, 36, 5180000, own.HostTimestamp, "WlanQueryInterface:rssi", null, null, []));
        Assert.Equal(1, model.SelectedBandIndex);
        var result = new NearbyWifiSnapshot(id, WifiChannelTests.Now, [own, WifiChannelTests.Network()], []);
        model.Accept(result); Assert.True(Assert.Single(model.Networks).IsCurrent);
        model.SelectedBandIndex = 0; Assert.Equal(1, Assert.Single(model.Networks).Network.Channel);
        model.Pause(); model.Accept(result with { Networks = [] }); Assert.Single(model.Networks); Assert.Equal("Análise pausada", model.AdviceTitle);
        model.Begin(id); Assert.Empty(model.Networks); Assert.DoesNotContain("Avaliar", model.AdviceTitle);
        model.Accept(result with { InterfaceId = Guid.NewGuid() }); Assert.Empty(model.Networks);
    }
}
