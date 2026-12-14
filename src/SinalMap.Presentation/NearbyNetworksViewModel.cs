using SinalMap.Application;
using SinalMap.Domain;

namespace SinalMap.Presentation;

public sealed record NearbyNetworkRow(NearbyWifiNetwork Network, bool IsCurrent, bool IsRecent)
{
    public string Name => string.IsNullOrEmpty(Network.Ssid) ? Network.SsidHex.Length == 0 ? "Rede oculta" : "SSID não textual" : Network.Ssid;
    public string BandLabel => Network.Band switch { WifiBand.Ghz24 => "2,4 GHz", WifiBand.Ghz5 => "5 GHz", _ => "—" };
    public string ChannelLabel => Network.Channel?.ToString() ?? "—";
    public string RssiLabel => Network.RssiDbm is { } value ? $"{value} dBm" : "—";
    public string WidthLabel => Network.WidthMhz is { } width ? $"{width} MHz" : "Não informada";
    public string DisplayName => Name + (IsCurrent ? " · conectada" : "");
    public string CacheLabel => IsRecent ? "Recente · cache" : "Antigo/sem horário";
    public string Detail => $"{Name} · {Network.Bssid} · canal {ChannelLabel} calculado pela frequência · {RssiLabel}\n{WidthLabel} · {(IsRecent ? "anúncio recente em cache" : "anúncio antigo ou sem horário válido")}" +
        (Network.Issues.Count == 0 ? "" : "\n" + string.Join("\n", Network.Issues.Select(i => i.Message)));
}

public sealed class NearbyNetworksViewModel : ObservableObject
{
    private NearbyWifiSnapshot? snapshot;
    private Guid interfaceId;
    private string? currentBssid;
    private uint? currentFrequency;
    private int? currentChannel;
    private int selectedBandIndex;
    private bool paused = true;
    private bool choseInitialBand;
    public IReadOnlyList<NearbyNetworkRow> Networks { get; private set; } = [];
    public string Status { get; private set; } = "Aguardando a consulta das redes próximas.";
    public string AdviceTitle { get; private set; } = "Aguardando dados";
    public string AdviceDetail { get; private set; } = "A sugestão não altera o roteador.";
    public string CoverageNote { get; private set; } = "RSSI em cache; canal calculado pela frequência informada pelo Windows.";
    public bool HasNetworks => Networks.Count > 0;
    public int SelectedBandIndex { get => selectedBandIndex; set { if (value is 0 or 1 && Set(ref selectedBandIndex, value)) Rebuild(); } }
    public WifiBand Band => SelectedBandIndex == 0 ? WifiBand.Ghz24 : WifiBand.Ghz5;
    public string NetworkCount => $"{Networks.Count} {(Networks.Count == 1 ? "anúncio" : "anúncios")} nesta banda";
    public string EmptyHint => paused ? "Use Ao vivo para acompanhar as redes próximas." : snapshot?.Issues.Count is > 0 ?
        "Consulta indisponível. Confira o erro acima; não é possível concluir que não existem redes próximas." :
        "Nenhum anúncio disponível nesta banda. Ausência na lista não comprova canal livre.";

    public void Begin(Guid id)
    {
        if (interfaceId != id) choseInitialBand = false;
        snapshot = null; currentBssid = null; currentFrequency = null; currentChannel = null;
        interfaceId = id; paused = false; Rebuild();
    }

    public void Pause()
    {
        paused = true; Rebuild();
    }

    public void DescribeConnection(WifiSnapshot connection)
    {
        if (connection.InterfaceId != interfaceId) return;
        var bssid = connection.State == WifiConnectionState.Connected ? connection.Bssid : null;
        var frequency = connection.State == WifiConnectionState.Connected ? connection.FrequencyKHz : null;
        var channel = connection.State == WifiConnectionState.Connected && connection.Channel is <= int.MaxValue ? (int?)connection.Channel : null;
        if (currentBssid == bssid && currentFrequency == frequency && currentChannel == channel) return;
        currentBssid = bssid; currentFrequency = frequency; currentChannel = channel;
        if (!choseInitialBand && WifiChannelLayout.FromFrequency(frequency).Band is { } band && band != WifiBand.Unknown)
        { selectedBandIndex = band == WifiBand.Ghz24 ? 0 : 1; choseInitialBand = true; Notify(nameof(SelectedBandIndex)); }
        Rebuild();
    }

    public void Accept(NearbyWifiSnapshot value)
    {
        if (paused || value.InterfaceId != interfaceId) return;
        snapshot = value; Rebuild();
    }

    private void Rebuild()
    {
        Networks = snapshot?.Networks.Where(n => n.Band == Band)
            .Select(n => new NearbyNetworkRow(n, string.Equals(n.Bssid, currentBssid, StringComparison.OrdinalIgnoreCase), WifiChannelAdvisor.IsRecent(n, snapshot.QueriedAt)))
            .OrderByDescending(n => n.IsCurrent).ThenByDescending(n => n.Network.RssiDbm).ToArray() ?? [];
        Status = paused ? "Consulta pausada · dados anteriores em cache" : snapshot is null ? "Consultando redes próximas…" :
            snapshot.Issues.Count == 0 ? $"Cache do Windows · consulta às {snapshot.QueriedAt.ToLocalTime():HH:mm:ss}" :
            string.Join(" · ", snapshot.Issues.Select(i => $"{i.Operation}: {i.Message} (código {i.NativeCode?.ToString() ?? "n/a"})"));
        var currentBand = WifiChannelLayout.FromFrequency(currentFrequency).Band;
        var advice = snapshot is null ? null : WifiChannelAdvisor.Analyze(snapshot, Band, currentBssid, currentBand == Band ? currentChannel : null);
        AdviceTitle = paused ? "Análise pausada" : advice is null || advice.Candidates.Count == 0 ? "Sem sugestão de canal" :
            advice.KeepCurrent ? $"Manter o canal {currentChannel}" : advice.Candidates.Count == 1 ? $"Avaliar o canal {advice.Candidates[0]}" :
            $"Avaliar canais {string.Join(", ", advice.Candidates)}";
        AdviceDetail = paused ? "Os dados anteriores não orientam uma troca durante a coleta ou análise de histórico." :
            (advice?.Reason ?? "Aguardando anúncios com RSSI, horário e largura válidos.") +
            " Comparação para 20 MHz. Confirme a disponibilidade no roteador; não há troca automática.";
        CoverageNote = "RSSI em cache · canal calculado pela frequência · contorno usa largura anunciada; traço indica largura desconhecida." +
            (snapshot?.Networks.Count(n => n.Band == WifiBand.Unknown) is > 0 ? " Há anúncios fora de 2,4/5 GHz, não exibidos." : "") +
            (Networks.Count > 128 ? " Gráfico: até 128 anúncios mais intensos; lista completa abaixo." : "");
        foreach (var property in new[] { nameof(Networks), nameof(Band), nameof(Status), nameof(AdviceTitle), nameof(AdviceDetail), nameof(CoverageNote), nameof(NetworkCount), nameof(EmptyHint), nameof(HasNetworks) }) Notify(property);
    }
}
