using SinalMap.Domain;

namespace SinalMap.Application;

public static class SpeedTestMetrics
{
    public static double? MegabitsPerSecond(SpeedTestResult result, SpeedStage direction)
    {
        if (result.Outcome == SpeedTestOutcome.ConnectionChanged) return null;
        var points = result.Transfers.Where(t => t.Direction == direction).ToArray();
        var milliseconds = points.Sum(p => p.DurationMilliseconds);
        return milliseconds >= 250 ? points.Sum(p => p.Bytes) * 8d / milliseconds / 1000 : null;
    }

    public static double? Latency(SpeedTestResult result)
    {
        if (result.Outcome == SpeedTestOutcome.ConnectionChanged || result.LatencyMilliseconds.Count == 0) return null;
        var values = result.LatencyMilliseconds.Order().ToArray();
        return (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
    }

    public static double? Jitter(SpeedTestResult result) => result.Outcome == SpeedTestOutcome.ConnectionChanged || result.LatencyMilliseconds.Count < 2
        ? null : result.LatencyMilliseconds.Zip(result.LatencyMilliseconds.Skip(1), (a, b) => Math.Abs(a - b)).Average();
}
