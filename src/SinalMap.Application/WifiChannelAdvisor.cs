using SinalMap.Domain;

namespace SinalMap.Application;

public sealed record ChannelScore(int Channel, double Weight, int OverlappingNetworks);
public sealed record ChannelAdvice(IReadOnlyList<ChannelScore> Scores, IReadOnlyList<int> Candidates, bool KeepCurrent, string Reason);

/// <summary>Comparação heurística de anúncios recentes para um canal candidato de 20 MHz; não mede interferência.</summary>
public static class WifiChannelAdvisor
{
    public static bool IsRecent(NearbyWifiNetwork network, DateTimeOffset now)
    {
        try
        {
            var age = now - DateTimeOffset.FromFileTime(checked((long)network.HostTimestamp));
            return age >= TimeSpan.FromSeconds(-2) && age <= TimeSpan.FromSeconds(30);
        }
        catch (ArgumentOutOfRangeException) { return false; }
        catch (OverflowException) { return false; }
    }

    public static ChannelAdvice Analyze(NearbyWifiSnapshot snapshot, WifiBand band, string? connectedBssid, int? currentChannel)
    {
        ChannelAdvice Unavailable(string message) => new([], [], false, message);
        if (snapshot.Issues.Count > 0) return Unavailable("A consulta falhou; não há sugestão de canal.");
        if (string.IsNullOrEmpty(connectedBssid)) return Unavailable("Aguardando identificar o ponto de acesso conectado para não contá-lo como vizinho.");
        var observed = snapshot.Networks.Where(n => n.Band == band && IsRecent(n, snapshot.QueriedAt)).ToArray();
        if (observed.Length == 0) return Unavailable("Não há anúncios recentes suficientes nesta banda para sugerir um canal.");
        if (observed.Any(n => n.RssiDbm is null || n.FrequencyKHz is null || n.WidthMhz is null || n.OccupiedCenterKHz is null || !n.InRegDomain))
            return Unavailable("Dados de RSSI, largura ou domínio regulatório incompletos. Consulte as redes abaixo antes de escolher um canal.");
        var neighbors = observed.Where(n => !string.Equals(n.Bssid, connectedBssid, StringComparison.OrdinalIgnoreCase)).ToArray();
        var candidates = band == WifiBand.Ghz24 ? new[] { 1, 6, 11 } : band == WifiBand.Ghz5 ? new[] { 36, 40, 44, 48, 149, 153, 157, 161 } : [];
        var scores = candidates.Select(channel =>
        {
            var frequency = band == WifiBand.Ghz24 ? 2407 + channel * 5 : 5000 + channel * 5;
            var count = 0; var weight = 0d;
            foreach (var network in neighbors)
            {
                var center = network.OccupiedCenterKHz!.Value / 1000d;
                var halfWidth = network.WidthMhz!.Value / 2d;
                var overlap = Math.Max(0, Math.Min(frequency + 10, center + halfWidth) - Math.Max(frequency - 10, center - halfWidth));
                if (overlap <= 0) continue;
                count++;
                weight += Math.Pow(10, (network.RssiDbm!.Value + 100) / 10d) * overlap / 20d;
            }
            return new ChannelScore(channel, weight, count);
        }).OrderBy(s => s.Weight).ThenBy(s => s.Channel).ToArray();
        if (scores.Length == 0) return Unavailable("Banda fora da comparação suportada.");
        var minimum = scores[0].Weight;
        var tied = scores.Where(s => Math.Abs(s.Weight - minimum) <= Math.Max(1e-9, minimum * .05)).Select(s => s.Channel).ToArray();
        var current = scores.FirstOrDefault(s => s.Channel == currentChannel);
        var keep = current is not null && (current.Weight <= minimum * 1.25 || tied.Contains(current.Channel));
        return new(scores, tied, keep, neighbors.Length == 0 ?
            "Nenhuma outra rede recente detectada nesta banda. Isso não comprova que o canal esteja livre." :
            "Comparação de sobreposição e RSSI dos anúncios detectados, sem medir tráfego, ruído ou utilização do canal.");
    }
}
