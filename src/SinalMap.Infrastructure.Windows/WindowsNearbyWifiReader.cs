using System.Text;
using SinalMap.Application;
using SinalMap.Domain;
using SinalMap.Infrastructure.Windows.Native;

namespace SinalMap.Infrastructure.Windows;

/// <summary>Consulta o cache BSS sem solicitar varreduras ou modificar a conexão.</summary>
public sealed class WindowsNearbyWifiReader : INearbyWifiReader
{
    private readonly IWlanApi api;
    private readonly IProbeClock clock;
    private readonly SemaphoreSlim gate = new(1, 1);

    public WindowsNearbyWifiReader(IProbeClock clock)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("A consulta BSS exige Windows.");
        api = new WlanApi(); this.clock = clock;
    }

    internal WindowsNearbyWifiReader(IWlanApi api, IProbeClock clock) { this.api = api; this.clock = clock; }

    public async Task<NearbyWifiSnapshot> ReadAsync(Guid interfaceId, CancellationToken cancellationToken)
    {
        if (!await gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            return Failure(new(IssueKind.Busy, "WlanGetNetworkBssList:all", "A consulta anterior ainda está em andamento."));
        var work = Task.Run(() =>
        {
            try
            {
                using var client = new WlanClient(api);
                var networks = client.ReadAllBss(interfaceId).Where(item => item.Entry.BssType == Dot11BssType.Infrastructure)
                    .Select(item => Convert(item.Entry, item.Ies)).GroupBy(n => n.Bssid, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.OrderByDescending(n => n.HostTimestamp).First()).ToArray();
                return new NearbyWifiSnapshot(interfaceId, clock.Capture().Utc, networks, []);
            }
            catch (NativeWifiException ex) { return Failure(ex.Issue); }
            finally { gate.Release(); }
        }, CancellationToken.None);
        _ = work.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        try { return await work.WaitAsync(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false); }
        catch (TimeoutException) { return Failure(new(IssueKind.ObservationTimeout, "WlanGetNetworkBssList:all", "Consulta excedeu 1 s; resultado tardio descartado.")); }

        NearbyWifiSnapshot Failure(ProbeIssue issue) => new(interfaceId, clock.Capture().Utc, [], [issue]);
    }

    private static NearbyWifiNetwork Convert(WlanBssEntry entry, byte[] ies)
    {
        var issues = new List<ProbeIssue>();
        if (entry.Bssid.ToText() == "00:00:00:00:00:00") throw NativeWifiException.InvalidData("WlanGetNetworkBssList:all", "O driver retornou BSSID zero.");
        var bytes = entry.Ssid.ToBytes(); string? name = null;
        try { name = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { issues.Add(new(IssueKind.NotSupported, "SSID encoding", "SSID não UTF-8; bytes preservados.")); }
        uint? frequency = entry.PhyType != 1 && entry.CenterFrequencyKHz != 0 ? entry.CenterFrequencyKHz : null;
        var (band, channel) = WifiChannelLayout.FromFrequency(frequency);
        if (channel is null) issues.Add(new(IssueKind.NotSupported, "BSS frequency", "Frequência indisponível ou fora de 2,4/5 GHz; canal não calculado."));
        var (width, center, reason) = WifiChannelLayout.ReadWidth(frequency, ies);
        if (reason is not null) issues.Add(new(IssueKind.NotSupported, "BSS width", reason));
        int? rssi = entry.Rssi is >= -127 and <= 0 ? entry.Rssi : null;
        if (rssi is null) issues.Add(new(IssueKind.InvalidData, "BSS RSSI", "RSSI fora da faixa representável; valor descartado."));
        return new(name, System.Convert.ToHexString(bytes), entry.Bssid.ToText(), rssi, frequency, channel, band,
            width, center, entry.HostTimestamp, entry.InRegDomain != 0, issues);
    }
}
