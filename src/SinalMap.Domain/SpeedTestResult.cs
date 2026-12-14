namespace SinalMap.Domain;

public enum SpeedTestOutcome { Completed, Cancelled, Failed, ConnectionChanged }
public enum SpeedStage { Latency, Download, Upload }

public sealed record SpeedTransfer(SpeedStage Direction, long Bytes, double DurationMilliseconds);
public sealed record SpeedWifiObservation(TimeSpan Offset, WifiSnapshot Snapshot);

/// <summary>Formato próprio de velocidade; não altera nem se apresenta como uma sessão ICMP.</summary>
public sealed record SpeedTestResult(string Format, int SchemaVersion, Guid SessionId, Guid InterfaceId,
    string? InterfaceDescription, string Server, string Method, ClockStamp StartedAt, ClockStamp CompletedAt,
    long MonotonicFrequency, SpeedTestOutcome Outcome, IReadOnlyList<double> LatencyMilliseconds,
    IReadOnlyList<SpeedTransfer> Transfers, IReadOnlyList<SpeedWifiObservation> Wifi, IReadOnlyList<ProbeIssue> Issues)
{
    public const string FormatName = "SinalMap.SpeedTest";
    public const string ServerOrigin = "https://speed.cloudflare.com";
    public const string MethodName = "SinalMap-HTTPS-sequencial-v1";
}
