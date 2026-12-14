using System.Collections.ObjectModel;
using System.ComponentModel;
using SinalMap.Domain;

namespace SinalMap.Presentation;

public enum AccessPointEventKind { Initial, AccessPointChanged, NetworkChanged, Disconnected, Unavailable, Recovered, ObservationGap }

public sealed record AccessPointEvent(AccessPointEventKind Kind, TimeSpan Offset, WifiSnapshot Snapshot)
{
    public string Label => Kind switch
    {
        AccessPointEventKind.Initial => "Conexão inicial",
        AccessPointEventKind.AccessPointChanged => "Troca de AP",
        AccessPointEventKind.NetworkChanged => "Rede alterada",
        AccessPointEventKind.Disconnected => "Wi-Fi desconectado",
        AccessPointEventKind.Unavailable => "Leitura indisponível",
        AccessPointEventKind.ObservationGap => "Intervalo sem leitura",
        _ => "Leitura retomada"
    };

    public string TimeLabel => $"{(int)Offset.TotalHours:00}:{Offset.Minutes:00}:{Offset.Seconds:00}";
    public string SsidLabel => Snapshot.Ssid ?? "—";
    public string BssidLabel => Snapshot.Bssid ?? "—";
    public string ChannelLabel => Snapshot is { Channel: > 0, ChannelSource: "WlanQueryInterface:channel_number" }
        ? Snapshot.Channel.Value.ToString() : "—";
    public string RssiLabel => SignalHistoryViewModel.MeasuredRssi(Snapshot) is { } rssi ? $"{rssi} dBm" : "—";
    public string Details => string.Join(" · ", Snapshot.Issues
        .Select(issue => $"{issue.Operation} · {issue.Kind}" + (issue.NativeCode is { } code ? $" ({code})" : "")));
}

public sealed class WifiWalkViewModel : ObservableObject
{
    private const int MaxEvents = 500;
    private readonly ProbeViewModel probe;
    private readonly ObservableCollection<AccessPointEvent> events = [];
    private Guid adapter;
    private long minimumSequence;
    private long? firstTick;
    private WifiSnapshot? previous;
    private AccessPointEventKind? gap;
    private int switches;
    private int discarded;
    private bool active;
    private string status = "Inicie o percurso e caminhe entre os locais da planta.";

    public WifiWalkViewModel(ProbeViewModel probe)
    {
        this.probe = probe;
        Events = new(events);
        StartCommand = new(StartAsync, _ => Stop("Não foi possível iniciar o percurso."),
            () => !IsActive && probe.CanReplaceSession && probe.SelectedInterface is { State: WifiConnectionState.Connected });
        StopCommand = new(() => { Stop(); return Task.CompletedTask; }, _ => { }, () => IsActive);
        probe.PropertyChanged += OnProbeChanged;
    }

    public ReadOnlyObservableCollection<AccessPointEvent> Events { get; }
    public AsyncCommand StartCommand { get; }
    public AsyncCommand StopCommand { get; }
    public bool IsActive { get => active; private set { if (Set(ref active, value)) RefreshCommands(); } }
    public string Status { get => status; private set => Set(ref status, value); }
    public string Summary => $"{switches} trocas de AP observadas" + (discarded > 0 ? $" · {discarded} eventos anteriores omitidos" : "");
    public string StartLabel => events.Count == 0 ? "Iniciar percurso" : "Iniciar novo percurso";

    private Task StartAsync()
    {
        if (probe.SelectedInterface is not { } selected) return Task.CompletedTask;

        Reset();
        adapter = selected.Id;
        minimumSequence = probe.ReadingSequence;
        Status = "Percurso em andamento. Aguardando a primeira leitura.";
        IsActive = true;
        probe.MonitorReading += OnReading;
        if (!probe.IsMonitoring) probe.StartMonitoring();
        return Task.CompletedTask;
    }

    public void Stop() => Stop("Percurso encerrado. Eventos disponíveis nesta sessão.");

    private void Stop(string message)
    {
        if (!IsActive) return;
        probe.MonitorReading -= OnReading;
        IsActive = false;
        Status = message;
    }

    internal void Reset()
    {
        Stop();
        events.Clear();
        firstTick = null;
        previous = null;
        gap = null;
        switches = 0;
        discarded = 0;
        Notify(nameof(Summary));
        Notify(nameof(StartLabel));
        Status = "Inicie o percurso e caminhe entre os locais da planta.";
    }

    private void OnReading(long sequence, WifiSnapshot snapshot)
    {
        if (!IsActive || sequence <= minimumSequence) return;
        if (snapshot.InterfaceId != adapter)
        {
            Stop("O adaptador mudou durante o percurso.");
            return;
        }

        firstTick ??= snapshot.CompletedAt.MonotonicTicks;
        var elapsed = TimeSpan.FromSeconds(Math.Max(0, snapshot.CompletedAt.MonotonicTicks - firstTick.Value) /
            (double)probe.MonitorClockFrequency);
        if (snapshot.State != WifiConnectionState.Connected || string.IsNullOrEmpty(snapshot.SsidHex) || string.IsNullOrEmpty(snapshot.Bssid))
        {
            var kind = snapshot.State == WifiConnectionState.Disconnected
                ? AccessPointEventKind.Disconnected : AccessPointEventKind.Unavailable;
            if (gap != kind) Add(kind, elapsed, snapshot);
            gap = kind;
            previous = null;
            Status = kind == AccessPointEventKind.Disconnected ? "Wi-Fi desconectado. Aguardando retorno." : "Identidade da conexão indisponível.";
            return;
        }

        if (previous is null)
            Add(gap is null ? AccessPointEventKind.Initial : AccessPointEventKind.Recovered, elapsed, snapshot);
        else if (snapshot.CompletedAt.MonotonicTicks - previous.CompletedAt.MonotonicTicks > 3d * probe.MonitorClockFrequency)
            Add(AccessPointEventKind.ObservationGap, elapsed, snapshot);
        else if (!string.Equals(previous.SsidHex, snapshot.SsidHex, StringComparison.OrdinalIgnoreCase))
            Add(AccessPointEventKind.NetworkChanged, elapsed, snapshot);
        else if (!string.Equals(previous.Bssid, snapshot.Bssid, StringComparison.OrdinalIgnoreCase))
            Add(AccessPointEventKind.AccessPointChanged, elapsed, snapshot);

        gap = null;
        previous = snapshot;
        var rssi = SignalHistoryViewModel.MeasuredRssi(snapshot) is { } value ? $"{value} dBm" : "RSSI indisponível";
        Status = $"Em percurso · {snapshot.Ssid ?? "SSID indisponível"} · AP {snapshot.Bssid} · {rssi}";
    }

    private void Add(AccessPointEventKind kind, TimeSpan offset, WifiSnapshot snapshot)
    {
        if (kind == AccessPointEventKind.AccessPointChanged) switches++;
        if (events.Count == MaxEvents)
        {
            events.RemoveAt(events.Count - 1);
            discarded++;
        }
        events.Insert(0, new(kind, offset, snapshot));
        Notify(nameof(Summary));
        Notify(nameof(StartLabel));
    }

    private void OnProbeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ProbeViewModel.IsMonitoring) or nameof(ProbeViewModel.SelectedInterface) or nameof(ProbeViewModel.CanReplaceSession))) return;

        if (IsActive && (probe.SelectedInterface?.Id != adapter || !probe.IsMonitoring))
            Stop("O monitor foi pausado ou o adaptador mudou. Percurso encerrado.");
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        StartCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }
}
