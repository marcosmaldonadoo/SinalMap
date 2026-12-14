using System.Globalization;
using SinalMap.Application;
using SinalMap.Domain;

namespace SinalMap.Presentation;

public sealed partial class ProbeViewModel
{
    private SpeedTestResult? speedResult;
    public bool HasSpeedResult => speedResult is not null;
    public string DownloadText => Metric(speedResult is not null ? SpeedTestMetrics.MegabitsPerSecond(speedResult, SpeedStage.Download) : null);
    public string UploadText => Metric(speedResult is not null ? SpeedTestMetrics.MegabitsPerSecond(speedResult, SpeedStage.Upload) : null);
    public string LatencyText => Metric(speedResult is null ? null : SpeedTestMetrics.Latency(speedResult));
    public string JitterText => Metric(speedResult is null ? null : SpeedTestMetrics.Jitter(speedResult));
    public string SpeedOutcomeLabel => speedResult?.Outcome switch
    {
        SpeedTestOutcome.Completed => "Teste concluído", SpeedTestOutcome.Cancelled => "Teste cancelado · resultado parcial",
        SpeedTestOutcome.ConnectionChanged => "Conexão alterada · taxas invalidadas", SpeedTestOutcome.Failed => "Teste incompleto",
        _ => "—"
    };
    public bool HasSpeedIssues => speedResult?.Issues.Count > 0;
    public string SpeedIssues => speedResult is null ? "" : string.Join("\n", speedResult.Issues.Select(i =>
        $"{i.Operation}: {i.Message}" + (i.NativeCode is { } code ? $" (código nativo {code})" : "")));
    private void SetSpeedResult(SpeedTestResult? value)
    {
        if (!Set(ref speedResult, value, nameof(HasSpeedResult))) return;
        Notify(nameof(HasResult));
        Notify(nameof(DownloadText));
        Notify(nameof(UploadText));
        Notify(nameof(LatencyText));
        Notify(nameof(JitterText));
        Notify(nameof(SpeedOutcomeLabel));
        Notify(nameof(SpeedIssues));
        Notify(nameof(HasSpeedIssues));
    }

    private static string Metric(double? value) => value is { } v && double.IsFinite(v) ? v.ToString("N1", CultureInfo.GetCultureInfo("pt-BR")) : "—";
}
