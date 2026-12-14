using SinalMap.Domain;
using SinalMap.Presentation;
using SinalMap.Tests.Fakes;

namespace SinalMap.Tests;

public sealed class SurveyRadioContextTests
{
    [Fact]
    public void Keeps_only_announcements_from_the_measurement_interface_and_time_window()
    {
        var clock = new ManualClock();
        var first = TestData.Wifi(clock);
        clock.Advance(TimeSpan.FromSeconds(9));
        var last = TestData.Wifi(clock);
        var queried = clock.Origin.AddSeconds(7);
        var own = Network(first.Bssid!, queried.AddSeconds(-1), -70);
        var neighbour = Network("02:00:00:00:00:02", queried.AddSeconds(-2), -40);
        var old = Network("02:00:00:00:00:03", clock.Origin.AddSeconds(-1), -50);
        var future = Network("02:00:00:00:00:04", queried.AddMilliseconds(500), -60);
        var unsupported = own with { Band = WifiBand.Unknown };

        var context = SurveyRadioContext.FromWindow(
            [
                new(first.InterfaceId, queried, [own, neighbour, old, future, unsupported], []),
                new(Guid.NewGuid(), queried.AddSeconds(1), [old], []),
                new(first.InterfaceId, queried.AddSeconds(3), [old], [])
            ], first, last, clock.Frequency);

        Assert.Equal(new[] { own.Bssid, neighbour.Bssid }, context.Announcements.Select(row => row.Network.Bssid));
        Assert.True(context.Announcements[0].IsCurrent);
        Assert.False(context.Announcements[1].IsCurrent);
    }

    [Fact]
    public void Preserves_unavailable_cache_reason_and_rejects_a_clock_discontinuity()
    {
        var clock = new ManualClock();
        var first = TestData.Wifi(clock);
        clock.Advance(TimeSpan.FromSeconds(9));
        var last = TestData.Wifi(clock);
        var failed = new NearbyWifiSnapshot(first.InterfaceId, clock.Origin.AddSeconds(7), [],
            [new(IssueKind.PermissionDenied, "WlanGetNetworkBssList", "Simulado", 5)]);
        var context = SurveyRadioContext.FromWindow([failed], first, last, clock.Frequency);
        Assert.Empty(context.Announcements);
        Assert.Contains("(5)", context.Status);

        var changedTime = last with
        {
            CompletedAt = last.CompletedAt with { Utc = last.CompletedAt.Utc.AddMinutes(5) }
        };
        context = SurveyRadioContext.FromWindow([failed], first, changedTime, clock.Frequency);
        Assert.Empty(context.Announcements);
        Assert.Contains("relógio", context.Status);
    }

    private static NearbyWifiNetwork Network(string bssid, DateTimeOffset timestamp, int signal) =>
        new("Rede fictícia", "74657374", bssid, signal, 2437000, 6, WifiBand.Ghz24,
            20, 2437000, (ulong)timestamp.ToFileTime(), true, []);
}
