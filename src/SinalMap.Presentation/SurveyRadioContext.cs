using SinalMap.Application;
using SinalMap.Domain;

namespace SinalMap.Presentation;

public sealed record SurveyRadioContext(string Status, IReadOnlyList<NearbyNetworkRow> Announcements)
{
    public static SurveyRadioContext Empty { get; } = new("Selecione uma medição com dados de redes próximas.", []);

    public static SurveyRadioContext FromWindow(IReadOnlyList<NearbyWifiSnapshot> snapshots, WifiSnapshot first,
        WifiSnapshot last, long frequency)
    {
        var start = first.StartedAt.Utc;
        var end = last.CompletedAt.Utc;
        var monotonicSeconds = (last.CompletedAt.MonotonicTicks - first.StartedAt.MonotonicTicks) / (double)frequency;
        if (start < DateTimeOffset.FromFileTime(0) || end < start || monotonicSeconds < 0 || !double.IsFinite(monotonicSeconds) ||
            Math.Abs((end - start).TotalSeconds - monotonicSeconds) > 1)
            return new("O relógio mudou durante a medição. Horários do cache indisponíveis para este ponto.", []);

        var eligible = snapshots.Where(s => s.InterfaceId == first.InterfaceId &&
            s.QueriedAt >= start && s.QueriedAt <= end).ToArray();
        var snapshot = eligible.LastOrDefault(s => s.Issues.Count == 0);
        if (snapshot is null)
        {
            var failure = eligible.LastOrDefault();
            var details = failure is null ? "" : string.Join(" · ", failure.Issues
                .Select(i => $"{i.Operation} {i.Kind}" + (i.NativeCode is { } code ? $" ({code})" : "")));
            return new(details.Length == 0 ? "Nenhuma consulta ao cache neste intervalo." : "Cache indisponível · " + details, []);
        }

        var firstFileTime = (ulong)start.ToFileTime();
        var queryFileTime = (ulong)snapshot.QueriedAt.ToFileTime();
        var rows = snapshot.Networks
            .Where(network => network.Band is WifiBand.Ghz24 or WifiBand.Ghz5 && network.HostTimestamp > 0 &&
                network.HostTimestamp >= firstFileTime && network.HostTimestamp <= queryFileTime &&
                WifiChannelAdvisor.IsRecent(network, snapshot.QueriedAt))
            .Select(network => new NearbyNetworkRow(network,
                string.Equals(first.Bssid, network.Bssid, StringComparison.OrdinalIgnoreCase), true))
            .OrderByDescending(row => row.IsCurrent).ThenByDescending(row => row.Network.RssiDbm).ToArray();

        const int maximumDisplayed = 128;
        var status = rows.Length switch
        {
            0 => "O cache não retornou anúncios com horário dentro da medição.",
            > maximumDisplayed => $"Cache do Windows · {maximumDisplayed} de {rows.Length} anúncios do intervalo.",
            _ => $"Cache do Windows · {rows.Length} {(rows.Length == 1 ? "anúncio" : "anúncios")} do intervalo."
        };
        return new(status, rows.Take(maximumDisplayed).ToArray());
    }
}
