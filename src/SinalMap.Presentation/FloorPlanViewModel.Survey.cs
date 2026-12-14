using System.Globalization;
using SinalMap.Domain;

namespace SinalMap.Presentation;

public sealed partial class FloorPlanViewModel
{
    private const int RequiredReadings = 10;
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private sealed record Survey(PlanPlacement Placement, WifiSnapshot Context, double Mean, int Min, int Max, double? Delta, IReadOnlyList<SignalPoint> Readings, SurveyRadioContext RadioContext);
    private readonly Dictionary<Guid, Survey> surveys = [];
    private CancellationTokenSource? surveyStop;
    private int? surveyLive;
    private int goalIndex = 1;

    public AsyncCommand SurveyCommand { get; }
    public AsyncCommand StopSurveyCommand { get; }
    public AsyncCommand ReviewCommand { get; }
    public AsyncCommand NextSurveyCommand { get; }
    public bool IsSurveying => surveyStop is not null;
    public int SurveyGoalIndex
    {
        get => goalIndex;
        set
        {
            if (value is < 0 or > 2 || !Set(ref goalIndex, value)) return;
            feedbackProject = null;
            Status = $"Meta de {SurveyGoal} dBm aplicada às médias desta sessão.";
            Refresh();
        }
    }
    private int SurveyGoal => goalIndex switch { 0 => -60, 1 => -67, _ => -70 };
    private bool HasSurvey(PlanPointFeedback point) => surveys.ContainsKey(point.PointId) && !point.HasPlacementMismatch;
    public int SurveyCount => PointFeedback.Count(HasSurvey);
    public double SurveyProgress => Points.Count == 0 ? 0 : 100d * (Points.Count - PendingVisitCount) / Points.Count;
    public string SurveySummary
    {
        get
        {
            var count = Points.Count - PendingVisitCount;
            var below = PointFeedback.Count(p => !NeedsVisit(p) && surveys[p.PointId].Mean < SurveyGoal);
            return $"{count}/{Points.Count} medidos · {count - below} na meta · {below} abaixo";
        }
    }
    private bool CanSurvey => CanEdit && !IsPlacing && Router is not null && SelectedPoint is not null &&
        Probe.SelectedInterface is { State: WifiConnectionState.Connected };
    public string SurveyHint => IsSurveying ? "Permaneça no ponto durante as leituras." :
        !HasProject ? "Importe a planta para começar." :
        Router is null ? "Marque o roteador na imagem." :
        IsPlacing ? "Conclua a marcação na planta." :
        SelectedPoint is null ? "Adicione e selecione um ponto na planta." :
        Probe.SelectedInterface?.State != WifiConnectionState.Connected ? "Abra Conexão para selecionar ou atualizar o adaptador Wi-Fi." :
        "Permaneça no ponto · resultado apenas nesta sessão";
    public string SurveyButtonLabel => SelectedPointFeedback is { } p && HasSurvey(p)
        ? "Repetir medição de sinal" : "Medir sinal · 10 leituras";

    private PlanPointFeedback? Weakest => PointFeedback.Where(p => !NeedsVisit(p)).MinBy(p => surveys[p.PointId].Mean);
    public bool HasBelowGoal => Weakest is { } point && surveys[point.PointId].Mean < SurveyGoal;
    public string ReviewLabel => Weakest is { } point ? $"Revisar #{point.Number:00} · {point.ValueLabel}" : "";

    private Task ReviewWeakestAsync()
    {
        if (!HasBelowGoal || Weakest is not { } point) return Task.CompletedTask;
        CancelPlacement();
        PointSearch = "";
        SortPointsByName = false;
        PointFilterIndex = 5;
        SelectPoint(point.PointId);
        Status = "Pontos abaixo da meta, do sinal mais fraco ao mais forte.";
        return Task.CompletedTask;
    }

    private void RefreshSurvey()
    {
        Notify(nameof(SurveyHint));
        Notify(nameof(SurveyCount)); Notify(nameof(SurveySummary)); Notify(nameof(SurveyProgress));
        Notify(nameof(SurveyButtonLabel)); Notify(nameof(IsSurveying));
        Notify(nameof(HasBelowGoal)); Notify(nameof(ReviewLabel));
        RefreshSurveyReview();
        ReviewCommand.NotifyCanExecuteChanged();
        SurveyCommand.NotifyCanExecuteChanged();
        StopSurveyCommand.NotifyCanExecuteChanged();
        NextSurveyCommand.NotifyCanExecuteChanged();
    }

    private void SelectSurveyPoint()
    {
        var start = PointFeedback.ToList().FindIndex(p => p.PointId == SelectedPointId) + 1;
        var next = PointFeedback.Skip(start).Concat(PointFeedback.Take(start)).FirstOrDefault(NeedsVisit);
        if (next is null) return;
        CancelPlacement();
        SelectPoint(next.PointId);
        Status = $"Ponto {next.Number:00} selecionado. Vá até o local antes de medir.";
    }

    private static bool SameLink(WifiSnapshot first, WifiSnapshot next) =>
        SignalHistoryViewModel.SameContext(first, next) && first.Channel == next.Channel && first.FrequencyKHz == next.FrequencyKHz;

    public async Task SurveyAsync()
    {
        if (!CanSurvey || project?.Router is not { } router || selectedPoint is not { } point ||
            Probe.SelectedInterface is not { } adapter) return;
        var location = new PlanPlacement(project.Id, point.Id, point.Name, point.Position, router);
        await RunAsync(async () =>
        {
            using var stop = new CancellationTokenSource();
            surveyStop = stop;
            var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var readings = new List<SignalPoint>(RequiredReadings);
            WifiSnapshot? first = null;
            WifiSnapshot? last = null;
            var nearby = new List<NearbyWifiSnapshot>();
            void AcceptNearby(NearbyWifiSnapshot snapshot)
            {
                if (!completion.Task.IsCompleted) nearby.Add(snapshot);
            }
            // Descarta inclusive consultas iniciadas antes do clique e ainda em andamento.
            var baseline = Probe.ReadingSequence;
            void Accept(long sequence, WifiSnapshot wifi)
            {
                if (sequence <= baseline || completion.Task.IsCompleted || stop.IsCancellationRequested) return;
                if (wifi.InterfaceId != adapter.Id || SignalHistoryViewModel.MeasuredRssi(wifi) is not { } value)
                {
                    var codes = wifi.Issues.Where(i => i.NativeCode.HasValue)
                        .Select(i => $"{i.Operation} {i.NativeCode}").Distinct().ToArray();
                    var diagnostic = codes.Length == 0 ? "" : $" Códigos do Windows: {string.Join(", ", codes)}.";
                    completion.TrySetResult("RSSI indisponível ou interface alterada. Confira o Wi-Fi e repita." + diagnostic);
                    return;
                }
                first ??= wifi;
                if (!SameLink(first, wifi))
                {
                    completion.TrySetResult("Rede, ponto de acesso, canal ou fonte de RSSI mudou ou está sem identificação. Repita a medição.");
                    return;
                }
                var seconds = (wifi.CompletedAt.MonotonicTicks - first.CompletedAt.MonotonicTicks) /
                    (double)Probe.MonitorClockFrequency;
                readings.Add(new(seconds, value, readings.Count == 0));
                last = wifi;
                surveyLive = value;
                Notify(nameof(LiveRssiDbm));
                Status = $"Permaneça no ponto · {readings.Count}/{RequiredReadings} leituras · {value} dBm";
                if (readings.Count == RequiredReadings) completion.TrySetResult(null);
            }
            try
            {
                Status = "Permaneça no ponto · aguardando a primeira leitura do Wi-Fi…";
                Refresh();
                Probe.MonitorReading += Accept;
                Probe.NearbyReading += AcceptNearby;
                if (!Probe.IsMonitoring) Probe.StartMonitoring();
                var failure = await completion.Task.WaitAsync(TimeSpan.FromSeconds(18), stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                if (failure is not null) { Status = failure; return; }
                var values = readings.Select(reading => reading.RssiDbm!.Value).ToArray();
                var mean = values.Average();
                double? delta = surveys.TryGetValue(point.Id, out var prior) &&
                    prior.Placement.PointPosition == location.PointPosition && prior.Placement.RouterPosition == router &&
                    SameLink(prior.Context, first!) ? mean - prior.Mean : null;
                var radio = SurveyRadioContext.FromWindow(nearby, first!, last!, Probe.MonitorClockFrequency);
                surveys[point.Id] = new(location, first!, mean, values.Min(), values.Max(), delta, readings.ToArray(), radio);
                feedbackProject = null;
                Status = PendingVisitCount > 0 ? "Medição concluída. Use Próximo para selecionar outro ponto." :
                    HasSurveyReference ? "Rodada concluída. Abra o resumo para comparar as médias." :
                    HasBelowGoal ? "Todos os pontos medidos. Revise os locais abaixo da meta." : "Todos os pontos medidos na meta atual.";
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { Status = "Medição cancelada. Nenhum valor foi substituído."; }
            catch (TimeoutException) { Status = "Tempo esgotado sem dez leituras. Confira a conexão e tente novamente."; }
            finally
            {
                Probe.MonitorReading -= Accept;
                Probe.NearbyReading -= AcceptNearby;
                surveyStop = null;
                surveyLive = null;
            }
        });
    }

    private PlanPointFeedback SurveyFeedback(PlanPointFeedback point, Survey survey)
    {
        var moved = point.Position != survey.Placement.PointPosition || Router != survey.Placement.RouterPosition;
        var value = FormatSurveyRssi(survey.Mean);
        var delta = survey.Delta is { } difference ? $" · {difference.ToString("+0.0;-0.0;0.0", Portuguese)} dB vs. anterior" : "";
        var channel = survey.Context is { Channel: > 0, ChannelSource: "WlanQueryInterface:channel_number" } ? $"canal {survey.Context.Channel}" : "canal indisponível";
        var goal = survey.Mean >= SurveyGoal ? "Na meta" : "Abaixo da meta";
        return point with
        {
            Origin = moved ? "Repetir" : goal,
            HasMeasurement = true, IsPartial = false, HasPlacementMismatch = moved,
            Band = moved ? SignalVisualBand.Unavailable : FloorPlanSignalFeedback.BandFor(survey.Mean, RequiredReadings),
            ValueLabel = moved ? "Anterior: " + value : value,
            Detail = moved ? "Posição alterada. Meça novamente." :
                $"{value} · {goal}{delta}\n{survey.Min} a {survey.Max} dBm\n{survey.Context.Ssid} · {channel}\nAP {survey.Context.Bssid}"
        };
    }
}
