using SinalMap.Domain;

namespace SinalMap.Presentation;

public sealed record SurveyReviewRow(Guid PointId, string PointLabel, double? ReferenceDbm, double? CurrentDbm,
    double? DifferenceDb, string Status, string ReferenceContext, string CurrentContext, string Range,
    IReadOnlyList<SignalPoint> ReferenceReadings, IReadOnlyList<SignalPoint> CurrentReadings, SurveyRadioContext RadioContext)
{
    public string ReferenceLabel => ReferenceDbm is { } value ? FloorPlanViewModel.FormatSurveyRssi(value) : "—";
    public string CurrentLabel => CurrentDbm is { } value ? FloorPlanViewModel.FormatSurveyRssi(value) : "—";
    public bool HasReadings => ReferenceReadings.Count > 0 || CurrentReadings.Count > 0;
    public string DifferenceLabel => DifferenceDb is { } value ? FloorPlanViewModel.FormatSurveyDifference(value) : "—";
}

public sealed partial class FloorPlanViewModel
{
    private readonly Dictionary<Guid, Survey> reference = [];

    public bool HasSurveyReference => reference.Count > 0;
    public AsyncCommand SetSurveyReferenceCommand { get; }
    public string SurveyReferenceButtonLabel => HasSurveyReference ? "Atualizar referência" : "Definir referência";
    public string SurveyReferenceHint => HasSurveyReference
        ? "Compare as médias e selecione um ponto para conferir as leituras e o AP."
        : "Defina as médias atuais como referência antes de ajustar a rede.";
    public string SurveyReferenceSummary => $"Referência · {reference.Count} {(reference.Count == 1 ? "ponto" : "pontos")}";

    private int PendingVisitCount => PointFeedback.Count(NeedsVisit);

    private bool NeedsVisit(PlanPointFeedback point) =>
        !HasSurvey(point) || (reference.TryGetValue(point.PointId, out var before) && ReferenceEquals(before, surveys[point.PointId]));

    public IReadOnlyList<SurveyReviewRow> SurveyReviewRows => PointFeedback.Select(CreateReviewRow).ToArray();

    private Task SetSurveyReferenceAsync()
    {
        reference.Clear();
        foreach (var point in PointFeedback.Where(HasSurvey))
            reference.Add(point.PointId, surveys[point.PointId]);

        mapSource = null;
        filteredSource = null;
        Status = $"Referência definida para {reference.Count} ponto(s). Use Próximo para revisitar os locais.";
        Refresh();
        return Task.CompletedTask;
    }

    private SurveyReviewRow CreateReviewRow(PlanPointFeedback point)
    {
        var before = reference.GetValueOrDefault(point.PointId);
        var current = HasSurvey(point) ? surveys[point.PointId] : null;
        if (ReferenceEquals(before, current)) current = null;

        double? difference = null;
        string status;
        if (current is null)
        {
            status = surveys.ContainsKey(point.PointId) && point.HasPlacementMismatch ? "Posição alterada" : before is not null ? "A revisitar" : "A medir";
        }
        else if (before is not null && before.Placement.PointPosition != current.Placement.PointPosition)
        {
            status = "Ponto deslocado";
        }
        else if (before is not null && !SameLink(before.Context, current.Context))
        {
            status = "Conexão diferente";
        }
        else
        {
            if (before is not null) difference = current.Mean - before.Mean;
            status = current.Mean >= SurveyGoal ? "Na meta" : "Abaixo da meta";
        }

        return new(point.PointId, $"{point.Number:00} · {point.Name}", before?.Mean, current?.Mean, difference,
            status, DescribeSurveyLink(before?.Context), DescribeSurveyLink(current?.Context),
            current is null ? "—" : $"{current.Min} a {current.Max} dBm", before?.Readings ?? [], current?.Readings ?? [],
            current?.RadioContext ?? SurveyRadioContext.Empty);
    }

    internal static string FormatSurveyRssi(double value) => value.ToString("0.0", Portuguese).Replace('-', '−') + " dBm";
    internal static string FormatSurveyDifference(double value) => value.ToString("+0.0;-0.0;0.0", Portuguese).Replace('-', '−') + " dB";

    private static string DescribeSurveyLink(WifiSnapshot? context)
    {
        if (context is null) return "—";
        var channel = context is { Channel: > 0, ChannelSource: "WlanQueryInterface:channel_number" }
            ? $"canal {context.Channel}" : "canal indisponível";
        var source = context.RssiSource == "WlanQueryInterface:rssi" ? "consulta compatível" : "consulta em tempo real";
        return $"{context.Ssid ?? "SSID não exibido"} · AP {context.Bssid} · {channel} · {source}";
    }

    private void RefreshSurveyReview()
    {
        if (!HasSurveyReference && MapModeIndex == DifferenceMap) MapModeIndex = SignalMap;
        Notify(nameof(MapPointFeedback));
        Notify(nameof(HasSurveyReference));
        Notify(nameof(SurveyReferenceButtonLabel));
        Notify(nameof(SurveyReferenceHint));
        Notify(nameof(SurveyReferenceSummary));
        Notify(nameof(SurveyReviewRows));
        SetSurveyReferenceCommand.NotifyCanExecuteChanged();
    }
}
