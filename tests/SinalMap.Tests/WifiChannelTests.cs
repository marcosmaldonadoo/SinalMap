using SinalMap.Application;
using SinalMap.Domain;

namespace SinalMap.Tests;

public sealed class WifiChannelTests
{
    public static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    public static NearbyWifiNetwork Network(string bssid = "02:00:00:00:00:02", uint frequency = 2412000, int? rssi = -45, int? width = 20) =>
        new("Rede fictícia", "74657374", bssid, rssi, frequency, WifiChannelLayout.FromFrequency(frequency).Channel,
            WifiChannelLayout.FromFrequency(frequency).Band, width, width.HasValue ? frequency : null,
            (ulong)Now.ToFileTime(), true, []);
    public static byte[] Ht(byte channel, byte mode = 0) => [61, 22, channel, mode, .. new byte[20]];

    [Theory]
    [InlineData(2412000, WifiBand.Ghz24, 1)]
    [InlineData(2472000, WifiBand.Ghz24, 13)]
    [InlineData(2484000, WifiBand.Ghz24, 14)]
    [InlineData(5180000, WifiBand.Ghz5, 36)]
    [InlineData(5745000, WifiBand.Ghz5, 149)]
    public void Channel_number_is_calculated_only_for_supported_frequency_steps(uint frequency, WifiBand band, int channel)
    {
        Assert.Equal((band, (int?)channel), WifiChannelLayout.FromFrequency(frequency));
        Assert.Equal((WifiBand.Unknown, (int?)null), WifiChannelLayout.FromFrequency(frequency + 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5975000)]
    [InlineData(4910000)]
    public void Other_bands_do_not_become_24_or_5_GHz_channels(uint frequency) =>
        Assert.Equal((WifiBand.Unknown, (int?)null), WifiChannelLayout.FromFrequency(frequency));

    [Fact]
    public void Width_comes_from_a_valid_HT_or_VHT_announcement_and_is_never_assumed()
    {
        Assert.Equal((20, (uint?)2437000, (string?)null), WifiChannelLayout.ReadWidth(2437000, Ht(6)));
        Assert.Equal((40, (uint?)2447000, (string?)null), WifiChannelLayout.ReadWidth(2437000, Ht(6, 5)));
        Assert.Equal((80, (uint?)5210000, (string?)null), WifiChannelLayout.ReadWidth(5180000, [.. Ht(36, 5), 192, 5, 1, 42, 0, 0, 0]));
        Assert.Null(WifiChannelLayout.ReadWidth(2437000, []).WidthMhz);
        Assert.Null(WifiChannelLayout.ReadWidth(2437000, Ht(11)).WidthMhz);
        Assert.Null(WifiChannelLayout.ReadWidth(5180000, [192, 5, 1, 50, 58, 0, 0]).WidthMhz);
        Assert.Equal((160, (uint?)5250000, (string?)null), WifiChannelLayout.ReadWidth(5180000, [192, 5, 2, 50, 0, 0, 0]));
        Assert.Equal((160, (uint?)5250000, (string?)null), WifiChannelLayout.ReadWidth(5180000, [192, 5, 1, 42, 50, 0, 0]));
        Assert.Equal((160, (uint?)5250000, (string?)null), WifiChannelLayout.ReadWidth(5320000, [192, 5, 1, 58, 50, 0, 0]));
        Assert.Null(WifiChannelLayout.ReadWidth(5180000, [192, 5, 1, 42, 106, 0, 0]).WidthMhz);
        Assert.Null(WifiChannelLayout.ReadWidth(5180000, [192, 5, 1, 58, 50, 0, 0]).WidthMhz);
        Assert.Null(WifiChannelLayout.ReadWidth(5180000, [192, 5, 1, 43, 0, 0, 0]).WidthMhz);
    }

    [Fact]
    public void Truncated_duplicate_and_out_of_band_IEs_do_not_produce_widths()
    {
        foreach (var malformed in new byte[][] { [61], [61, 22, 1], [61, 1, 1], [.. Ht(6), .. Ht(6)], [192, 1, 1] })
            Assert.Null(WifiChannelLayout.ReadWidth(2437000, malformed).WidthMhz);
        Assert.Null(WifiChannelLayout.ReadWidth(2412000, Ht(1, 7)).WidthMhz);
        Assert.Null(WifiChannelLayout.ReadWidth(5180000, [192, 5, 1, 177, 0, 0, 0]).WidthMhz);
    }

    [Fact]
    public void Recommendation_excludes_the_connected_BSSID_and_compares_neighbors_by_power_and_overlap()
    {
        var own = Network("02:00:00:00:00:01", 2437000, -25);
        var neighbors = new[] { own, Network(frequency: 2412000, rssi: -35), Network("02:00:00:00:00:03", 2462000, -55) };
        var advice = WifiChannelAdvisor.Analyze(new(Guid.NewGuid(), Now, neighbors, []), WifiBand.Ghz24, own.Bssid, 1);
        Assert.Equal(6, Assert.Single(advice.Candidates));
        Assert.False(advice.KeepCurrent);
        Assert.Equal(0, advice.Scores.Single(s => s.Channel == 6).OverlappingNetworks);
        Assert.True(advice.Scores.Single(s => s.Channel == 1).Weight > advice.Scores.Single(s => s.Channel == 11).Weight);
        Assert.True(WifiChannelAdvisor.Analyze(new(Guid.NewGuid(), Now, neighbors, []), WifiBand.Ghz24, own.Bssid, 6).KeepCurrent);
    }

    [Fact]
    public void Stale_future_unknown_and_failed_observations_never_claim_a_free_channel()
    {
        var source = Network(); var id = Guid.NewGuid();
        Assert.Empty(WifiChannelAdvisor.Analyze(new(id, Now, [], []), WifiBand.Ghz24, "own", 1).Candidates);
        foreach (var incomplete in new[] { source with { WidthMhz = null }, source with { RssiDbm = null }, source with { InRegDomain = false },
                     source with { HostTimestamp = 0 }, source with { HostTimestamp = (ulong)Now.AddMinutes(-1).ToFileTime() },
                     source with { HostTimestamp = ulong.MaxValue }, source with { HostTimestamp = (ulong)Now.AddMinutes(1).ToFileTime() } })
            Assert.Empty(WifiChannelAdvisor.Analyze(new(id, Now, [incomplete], []), WifiBand.Ghz24, "own", 1).Candidates);
        Assert.Empty(WifiChannelAdvisor.Analyze(new(id, Now, [source], [new(IssueKind.PermissionDenied, "BSS", "Negado", 5)]), WifiBand.Ghz24, "own", 1).Candidates);
        Assert.Empty(WifiChannelAdvisor.Analyze(new(id, Now, [source], []), WifiBand.Ghz24, null, 1).Candidates);
    }

    [Fact]
    public void Five_GHz_comparison_respects_advertised_bonding_and_does_not_suggest_DFS_candidates()
    {
        var wide = Network(frequency: 5180000, width: 80) with { OccupiedCenterKHz = 5210000 };
        var advice = WifiChannelAdvisor.Analyze(new(Guid.NewGuid(), Now, [wide], []), WifiBand.Ghz5, "own", 36);
        Assert.All(advice.Scores.Where(s => s.Channel <= 48), score => Assert.Equal(1, score.OverlappingNetworks));
        Assert.All(advice.Candidates, channel => Assert.InRange(channel, 149, 161));
        Assert.DoesNotContain(advice.Candidates, channel => channel is >= 52 and <= 144);
    }
}
