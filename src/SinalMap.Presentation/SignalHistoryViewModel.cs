using System.Globalization;
using SinalMap.Application;
using SinalMap.Domain;

namespace SinalMap.Presentation;

public sealed record SignalPoint(double Seconds, int? RssiDbm, bool BreakBefore);

/// <summary>Histórico de RSSI registrado, sem preencher lacunas ou expor identidades de rede.</summary>
public sealed class SignalHistoryViewModel : ObservableObject
{
    private readonly SortedDictionary<int, ProbeSample> samples = [];
    private bool collecting;
    private bool preview;
    private bool timed;
    private int previewSequence;
    private int historyRevision;
    public int HistoryRevision => historyRevision;
    private string refreshNotice = "";
    public string RefreshNotice { get => refreshNotice; private set => Set(ref refreshNotice, value); }
    private string refreshSummary = "";
    public string RefreshSummary { get => refreshSummary; private set => Set(ref refreshSummary, value); }
    public void DescribeRefresh(string notice, string? summary = null)
    {
        RefreshNotice = notice;
        RefreshSummary = summary ?? notice;
    }
    private ProbeSample? latest;
    private IReadOnlyList<SignalPoint> points = [];
    public IReadOnlyList<SignalPoint> Points => points;
    public bool IsCollecting => collecting;
    public string HistoryTitle => preview ? "Último minuto" : collecting ? "Coleta em andamento" : points.Count > 0 ? "Histórico do sinal" : "Aguardando leituras";
    public string HistoryHint => preview ? "Acompanhamento ao vivo · não grava arquivo" : collecting ?
        "As posições são exibidas conforme a consulta Wi-Fi termina." : points.Count > 0 ? "Leituras preservadas no arquivo da coleta." :
        "Selecione uma interface conectada ou abra uma coleta salva.";
    public int ProcessedPositions => samples.Values.Count(s => s.Disposition != SlotDisposition.CancelledBeforeDispatch);
    public double ProgressValue => Math.Clamp(ProcessedPositions * 100d / ProbeOptions.SampleCount, 0, 100);
    public string ProgressLabel => $"{ProcessedPositions} de {ProbeOptions.SampleCount} posições processadas";
    public string TimeAxisLabel => preview ? "Janela recente (s)" : timed ? "Tempo decorrido (s)" : "Tempo planejado (s)";
    public string Heading => preview ? "Sinal da interface selecionada" : collecting ? "Sinal atual" : "Última leitura registrada";
    public string StateLabel => preview ? "MONITORANDO" : collecting ? "COLETANDO" : points.Count > 0 ? "HISTÓRICO" : "AGUARDANDO";
    public string Minimum => DescribeExtreme(minimum: true);
    public string Maximum => DescribeExtreme(minimum: false);
    public string Mean => points.Where(p => p.RssiDbm.HasValue).Select(p => p.RssiDbm!.Value).ToArray() is { Length: > 0 } values
        ? $"{values.Average().ToString("N1", CultureInfo.GetCultureInfo("pt-BR"))} dBm" : "—";
    public string Variation => points.Where(p => p.RssiDbm.HasValue).Select(p => p.RssiDbm!.Value).ToArray() is { Length: > 1 } values
        ? $"Variação observada de {values.Max() - values.Min()} dB" : "Aguardando mais leituras";
    public string ReadingsLabel => $"{points.Count(p => p.RssiDbm.HasValue)}/{points.Count} " +
        (preview ? "leituras recentes com RSSI · sem gravação" : "posições com RSSI");
    public bool HasIssues => !string.IsNullOrEmpty(LatestIssues);
    public string Value => Rssi(latest) is { } value ? $"{value} dBm" : "Indisponível";
    public int? CurrentRssiDbm => Rssi(latest);
    public string NumericValue => CurrentRssiDbm?.ToString(CultureInfo.InvariantCulture) ?? "—";
    public string Source => Rssi(latest) is null ? "Sem RSSI válido nesta posição" : latest!.Wifi!.RssiSource switch
    {
        "WlanQueryInterface:rssi" => "Fonte: consulta RSSI do Windows",
        _ => "Fonte: RSSI da consulta em tempo real · enlace único"
    };
    public string Position => latest is null ? "Aguardando a primeira leitura do adaptador" : preview ?
        $"Resposta do Windows às {latest.Wifi!.CompletedAt.Utc.ToLocalTime():HH:mm:ss}" :
        $"Posição {latest.Sequence} · {latest.PlannedOffset.TotalSeconds.ToString("N1", CultureInfo.GetCultureInfo("pt-BR"))} s {(timed ? "decorridos" : "planejados")}";
    public string ReadingStatus => Rssi(latest) is not null ?
        (latest!.Wifi!.RssiSource == "WlanQueryInterface:rssi" ? "Consulta RSSI do Windows · compatibilidade" : "RSSI da consulta em tempo real · enlace único") :
        latest is null ? "Atualização aproximadamente a cada segundo, conforme o driver." :
        latest.Wifi?.Issues.FirstOrDefault()?.Kind switch
        {
            IssueKind.Busy => "Consulta anterior ainda em andamento; esta leitura ficou sem sinal.",
            IssueKind.ObservationTimeout => "O adaptador excedeu o prazo da consulta; nenhum valor foi reaproveitado.",
            IssueKind.PermissionDenied => "O Windows negou acesso. Confira o consentimento de localização.",
            IssueKind.NotConnected => "A interface não está conectada ao Wi-Fi.",
            IssueKind.ConnectionChangedDuringRead => "A conexão mudou durante a consulta; a leitura foi descartada.",
            _ => "Sem RSSI válido nesta posição. Consulte os detalhes da medição."
        };
    public string Availability => $"{points.Count(p => p.RssiDbm.HasValue)} valores de RSSI em {points.Count} posições registradas";
    public string Range => points.Where(p => p.RssiDbm.HasValue).Select(p => p.RssiDbm!.Value).ToArray() is { Length: > 0 } values
        ? $"Mínimo {values.Min()} dBm · máximo {values.Max()} dBm" : "Sem valores para mínimo e máximo";
    public string LatestIssues => latest is null ? "" : string.Join(" · ", latest.Issues.Concat(latest.Wifi?.Issues ?? [])
        .DistinctBy(i => (i.Kind, i.NativeCode)).Select(i => $"{i.Kind} (código {i.NativeCode?.ToString() ?? "n/a"})"));

    public void Begin()
    {
        RefreshNotice = "";
        RefreshSummary = "";
        preview = false;
        timed = false;
        samples.Clear();
        collecting = true;
        Rebuild();
        RestartView();
    }

    public void BeginPreview()
    {
        RefreshNotice = "";
        RefreshSummary = "Aguardando a primeira varredura";
        samples.Clear();
        preview = true;
        timed = false;
        previewSequence = 0;
        collecting = false;
        Rebuild();
        RestartView();
    }

    public void WaitForInterface()
    {
        RefreshNotice = "";
        RefreshSummary = "";
        samples.Clear();
        preview = false;
        collecting = false;
        Rebuild();
        RestartView();
    }

    public void AcceptPreview(WifiSnapshot snapshot, TimeSpan elapsed)
    {
        if (!preview) return;
        var sample = new ProbeSample(previewSequence++, elapsed, snapshot.StartedAt.Utc,
            snapshot.StartedAt, null, SlotDisposition.Dispatched, snapshot, null, []);
        samples[sample.Sequence] = sample;
        while (samples.Count > 60) samples.Remove(samples.Keys.First());
        while (samples.Count > 1 && samples.Values.First().PlannedOffset < elapsed - TimeSpan.FromSeconds(59))
            samples.Remove(samples.Keys.First());
        Rebuild();
    }

    public void Accept(ProbeSample sample)
    {
        samples[sample.Sequence] = sample;
        Rebuild();
    }

    public void Load(ProbeSession session)
    {
        RefreshNotice = session.ActiveWifiScanning ? "Esta coleta usou varredura Wi-Fi; o RTT pode ter sido afetado." : "";
        RefreshSummary = session.ActiveWifiScanning ? "Coleta com varreduras Wi-Fi" : "Dados do arquivo";
        preview = false;
        timed = false;
        samples.Clear();
        foreach (var sample in session.Samples) samples[sample.Sequence] = sample;
        collecting = false;
        Rebuild();
        RestartView();
    }

    private void BeginTimed()
    {
        Begin();
        timed = true;
        Rebuild();
    }

    private void AcceptTimed(SpeedWifiObservation observation)
    {
        var snapshot = observation.Snapshot;
        Accept(new(samples.Count, observation.Offset, snapshot.StartedAt.Utc, snapshot.StartedAt, null,
            SlotDisposition.Dispatched, snapshot, null, []));
    }

    public void Load(SpeedTestResult result)
    {
        BeginTimed();
        foreach (var observation in result.Wifi)
        {
            var safe = observation.Snapshot.InterfaceId == result.InterfaceId ? observation : observation with
            {
                Snapshot = WifiSnapshot.Unavailable(result.InterfaceId, observation.Snapshot.StartedAt, observation.Snapshot.CompletedAt,
                    new(IssueKind.ConnectionChangedDuringRead, "Wi-Fi", "Observação de outra interface; RSSI não utilizado."))
            };
            AcceptTimed(safe);
        }
        End();
        DescribeRefresh("Varreduras pausadas durante o teste de velocidade.", "Arquivo de teste de velocidade");
    }

    private void RestartView()
    {
        historyRevision++;
        Notify(nameof(HistoryRevision));
    }

    public void End()
    {
        collecting = false;
        Notify(nameof(Heading)); Notify(nameof(StateLabel)); Notify(nameof(IsCollecting));
        Notify(nameof(HistoryTitle)); Notify(nameof(HistoryHint));
    }

    private void Rebuild()
    {
        var history = new List<SignalPoint>(samples.Count);
        ProbeSample? previous = null;
        latest = null;
        var origin = preview && samples.Count > 0 ? Math.Max(0, samples.Values.Last().PlannedOffset.TotalSeconds - 59) : 0;
        foreach (var sample in samples.Values)
        {
            if (sample.Disposition != SlotDisposition.CancelledBeforeDispatch) latest = sample;
            history.Add(new(Math.Max(0, sample.PlannedOffset.TotalSeconds - origin), Rssi(sample),
                previous is null || sample.Sequence != previous.Sequence + 1 ||
                Rssi(previous) is null || Rssi(sample) is null || !SameContext(previous.Wifi, sample.Wifi)));
            previous = sample;
        }
        points = history;
        Notify(nameof(Points)); Notify(nameof(Heading)); Notify(nameof(Value)); Notify(nameof(Source));
        Notify(nameof(CurrentRssiDbm)); Notify(nameof(NumericValue));
        Notify(nameof(Position)); Notify(nameof(Availability)); Notify(nameof(Range)); Notify(nameof(LatestIssues));
        Notify(nameof(StateLabel)); Notify(nameof(Minimum)); Notify(nameof(Maximum)); Notify(nameof(ReadingsLabel)); Notify(nameof(HasIssues));
        Notify(nameof(ReadingStatus));
        Notify(nameof(Mean)); Notify(nameof(Variation));
        Notify(nameof(TimeAxisLabel));
        Notify(nameof(IsCollecting)); Notify(nameof(HistoryTitle)); Notify(nameof(HistoryHint));
        Notify(nameof(ProcessedPositions)); Notify(nameof(ProgressValue)); Notify(nameof(ProgressLabel));
    }

    private string DescribeExtreme(bool minimum)
    {
        var values = points.Where(p => p.RssiDbm.HasValue).Select(p => p.RssiDbm!.Value).ToArray();
        return values.Length == 0 ? "—" : $"{(minimum ? values.Min() : values.Max())} dBm";
    }

    private static int? Rssi(ProbeSample? sample) => sample is { Disposition: SlotDisposition.Dispatched } ? MeasuredRssi(sample.Wifi) : null;

    internal static int? MeasuredRssi(WifiSnapshot? wifi) => wifi is { State: WifiConnectionState.Connected, RssiSource: "WlanQueryInterface:rssi" or
            "WlanQueryInterface:realtime_connection_quality.linksInfo[0].lRssi" } ? wifi.RssiDbm : null;

    internal static bool SameContext(WifiSnapshot? a, WifiSnapshot? b) => a is not null && b is not null &&
        a.InterfaceId != Guid.Empty && a.InterfaceId == b.InterfaceId &&
        !string.IsNullOrEmpty(a.SsidHex) && !string.IsNullOrEmpty(a.Bssid) &&
        string.Equals(a.SsidHex, b.SsidHex, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.Bssid, b.Bssid, StringComparison.OrdinalIgnoreCase) && a.RssiSource == b.RssiSource;
}
