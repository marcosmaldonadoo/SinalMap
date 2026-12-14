using System.Net;
using System.Text.Json;
using SinalMap.Application;
using SinalMap.Domain;
using SinalMap.Infrastructure.Windows;
using SinalMap.Presentation;
using SinalMap.Tests.Fakes;

namespace SinalMap.Tests;

public sealed class SpeedHistoryTests
{
    internal static SpeedTestResult Result(SpeedTestOutcome outcome = SpeedTestOutcome.Completed) =>
        new(SpeedTestResult.FormatName, 1, Guid.NewGuid(), TestData.InterfaceId, "Adaptador fictício", SpeedTestResult.ServerOrigin,
            SpeedTestResult.MethodName, new(DateTimeOffset.UnixEpoch, 0), new(DateTimeOffset.UnixEpoch.AddSeconds(10), 100000000),
            TimeSpan.TicksPerSecond, outcome, [10, 30, 20, 40, 50],
            [new(SpeedStage.Download, 1000000, 1000), new(SpeedStage.Download, 4000000, 2000), new(SpeedStage.Upload, 1000000, 2000)],
            [new(TimeSpan.Zero, TestData.Wifi(new ManualClock()))], []);

    [Fact]
    public void Metrics_use_bytes_and_elapsed_time_and_invalidate_changed_connections()
    {
        var result = Result();
        Assert.Equal(13.333333, SpeedTestMetrics.MegabitsPerSecond(result, SpeedStage.Download)!.Value, 5);
        Assert.Equal(4, SpeedTestMetrics.MegabitsPerSecond(result, SpeedStage.Upload));
        Assert.Equal(30, SpeedTestMetrics.Latency(result));
        Assert.Equal(20, SpeedTestMetrics.Latency(result with { LatencyMilliseconds = [10, 30] }));
        Assert.Equal(15, SpeedTestMetrics.Jitter(result));
        Assert.Null(SpeedTestMetrics.MegabitsPerSecond(result with { Transfers = [] }, SpeedStage.Download));
        Assert.Null(SpeedTestMetrics.MegabitsPerSecond(result with { Transfers = [new(SpeedStage.Download, 1000000, 100)] }, SpeedStage.Download));
        Assert.Null(SpeedTestMetrics.MegabitsPerSecond(Result(SpeedTestOutcome.ConnectionChanged), SpeedStage.Download));
        Assert.Null(SpeedTestMetrics.Latency(Result(SpeedTestOutcome.ConnectionChanged)));
    }

    [Fact]
    public async Task Reader_loads_historical_files_and_rejects_unrecognised_versions()
    {
        var folder = Directory.CreateTempSubdirectory("sinalmap-historico-");
        try
        {
            var reader = new JsonSpeedTestReader();
            var path = Path.Combine(folder.FullName, "historico-ficticio.json");
            var result = Result();
            var json = JsonSerializer.Serialize(result, JsonSpeedTestReader.Options());
            await File.WriteAllTextAsync(path, json);
            var loaded = await reader.TryReadAsync(path, default);
            Assert.Equal(result.SessionId, loaded!.SessionId);
            Assert.Equal(result.Transfers, loaded.Transfers);
            Assert.Equal(json, await File.ReadAllTextAsync(path));

            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(result with { SchemaVersion = 2 }, JsonSpeedTestReader.Options()));
            await Assert.ThrowsAsync<InvalidDataException>(() => reader.TryReadAsync(path, default));
            await File.WriteAllTextAsync(path, "{\"schemaVersion\":1}");
            Assert.Null(await reader.TryReadAsync(path, default));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task Desktop_opens_both_history_formats_with_active_collection_disabled()
    {
        var clock = new ManualClock();
        var wifi = new FakeWifi(clock);
        var icmp = new FakeIcmp(clock);
        var model = new ProbeViewModel(wifi, icmp, clock, new ForbiddenStore(),
            (_, _) => TestData.Session(), new Dialogs(), Path.GetTempPath(), allowLegacyCollection: false,
            readSpeedHistory: (path, _) => Task.FromResult<SpeedTestResult?>(path == "speed.json" ? Result() : null));
        await model.RefreshAsync();
        await model.StartAsync();
        Assert.False(model.StartCommand.CanExecute(null));
        Assert.Empty(icmp.Invocations);
        Assert.Equal(0, wifi.Calls);

        await model.OpenAsync("speed.json");
        Assert.True(model.HasSpeedResult);
        Assert.Equal(6, model.SelectedTabIndex);
        Assert.Equal("13,3", model.DownloadText);
        await model.OpenAsync("icmp.json");
        Assert.False(model.HasSpeedResult);
        Assert.True(model.HasLegacyResult);
        Assert.Empty(icmp.Invocations);
    }

    private sealed class Dialogs : IProbeDialogs
    {
        public string? ChooseOutputFolder(string currentFolder) => throw new InvalidOperationException("Nenhuma coleta deve pedir uma pasta.");
        public string? ChooseSessionFile() => null;
        public bool ConfirmDiscard() => false;
    }

    private sealed class ForbiddenStore : ISessionStore
    {
        public Task SaveAsync(ProbeSession session, string path, CancellationToken token) =>
            throw new InvalidOperationException("O histórico é consultado em modo leitura.");
    }
}
