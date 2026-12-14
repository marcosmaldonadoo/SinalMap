using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using SinalMap.Application;
using SinalMap.Domain;

namespace SinalMap.Presentation;

public enum ProbeOperation { Idle, Listing, Collecting, Cancelling, Saving, Opening }

/// <summary>Operações iniciadas na thread da interface; as continuações preservam seu contexto.</summary>
public sealed partial class ProbeViewModel : ObservableObject
{
    private readonly IWifiMonitor wifi;
    private readonly bool allowLegacyCollection;
    private readonly Func<string, CancellationToken, Task<SpeedTestResult?>>? readSpeedHistory;
    private readonly ProbeRunner runner;
    private readonly ISessionStore store;
    private readonly Func<string, CancellationToken, Task<ProbeSession>> read;
    private readonly IProbeDialogs dialogs;
    private readonly Func<Exception, string>? describeError;
    private Task activeOperation = Task.CompletedTask;
    private CancellationTokenSource? operationCancellation;
    private ProbeSession? pendingSession;
    private bool closing;
    private ProbeOperation operation;
    private string status = "Atualize as interfaces para começar, ou abra um JSON salvo.";
    private string error = "";
    private string outputFolder;
    private string savedPath = "";
    private WifiInterfaceInfo? selectedInterface;
    private IReadOnlyList<WifiInterfaceInfo> interfaces = [];
    private SessionResultViewModel? result;
    private int selectedTabIndex;
    private bool monitoringRequested;
    private CancellationTokenSource? monitoringCancellation;
    private Task monitoringTask = Task.CompletedTask;
    private readonly IProbeClock clock;
    private readonly IWifiSignalRefresher? signalRefresher;
    private readonly INearbyWifiReader? nearbyReader;
    public NearbyNetworksViewModel Nearby { get; } = new();
    private WifiSnapshot? connectedNetwork;
    private bool hasNetworkObservation;
    private int connectedNetworkSequence = -1;

    public ProbeViewModel(IWifiMonitor wifi, IIcmpProbe icmp, IProbeClock clock, ISessionStore store,
        Func<string, CancellationToken, Task<ProbeSession>> read, IProbeDialogs dialogs,
        string outputFolder, Func<Exception, string>? describeError = null, IWifiSignalRefresher? signalRefresher = null,
        INearbyWifiReader? nearbyReader = null, bool allowLegacyCollection = true,
        Func<string, CancellationToken, Task<SpeedTestResult?>>? readSpeedHistory = null)
    {
        this.wifi = wifi;
        this.clock = clock;
        this.signalRefresher = signalRefresher;
        this.nearbyReader = nearbyReader;
        this.allowLegacyCollection = allowLegacyCollection;
        this.readSpeedHistory = readSpeedHistory;
        runner = new(wifi, icmp, clock);
        this.store = store;
        this.read = read;
        this.dialogs = dialogs;
        this.outputFolder = outputFolder;
        this.describeError = describeError;
        RefreshCommand = new(RefreshAsync, ShowError, () => CanReplaceSession);
        MonitorCommand = new(() => { StartMonitoring(); return Task.CompletedTask; }, ShowError,
            () => CanReplaceSession && SelectedInterface?.State == WifiConnectionState.Connected);
        StartCommand = new(StartAsync, ShowError, () => allowLegacyCollection && CanReplaceSession &&
            SelectedInterface?.State == WifiConnectionState.Connected && !string.IsNullOrWhiteSpace(TargetText) && !HasTargetError);
        OpenCommand = new(() => { var path = dialogs.ChooseSessionFile(); return path is null ? Task.CompletedTask : OpenAsync(path); }, ShowError, () => CanReplaceSession);
        CancelCommand = new(() => { Cancel(); return Task.CompletedTask; }, ShowError, () => Operation == ProbeOperation.Collecting && !closing);
        RetrySaveCommand = new(RetrySaveAsync, ShowError, () => !IsBusy && HasPendingSave && !closing);
        DiscardCommand = new(() =>
        {
            if (dialogs.ConfirmDiscard())
            {
                pendingSession = null;
                SetSpeedResult(null);
                Result = null;
                Signal = new();
                Notify(nameof(Signal));
                SavedPath = "";
                Status = "Sessão em memória descartada por solicitação do usuário.";
                Error = "";
                RefreshState();
            }
            return Task.CompletedTask;
        }, ShowError, () => !IsBusy && HasPendingSave && !closing);
    }

    public AsyncCommand RefreshCommand { get; }
    public event Action<ProbeSession, string>? SessionSaved;
    public AsyncCommand MonitorCommand { get; }
    public AsyncCommand StartCommand { get; }
    public AsyncCommand OpenCommand { get; }
    public AsyncCommand CancelCommand { get; }
    public AsyncCommand RetrySaveCommand { get; }
    public AsyncCommand DiscardCommand { get; }
    public SignalHistoryViewModel Signal { get; private set; } = new();
    public int SelectedTabIndex { get => selectedTabIndex; set => Set(ref selectedTabIndex, value); }
    public bool HasResult => Result is not null || HasSpeedResult;
    public bool HasLegacyResult => Result is not null;
    public bool HasError => !string.IsNullOrWhiteSpace(Error);
    public bool HasSavedPath => !string.IsNullOrWhiteSpace(SavedPath);
    public bool IsMonitoring => monitoringRequested && !IsBusy && !closing && SelectedInterface?.State == WifiConnectionState.Connected;
    public string ConnectedNetworkName
    {
        get
        {
            if (SelectedInterface?.State != WifiConnectionState.Connected) return "Selecione uma interface conectada";
            if (closing || !(IsMonitoring || Operation is ProbeOperation.Collecting or ProbeOperation.Cancelling)) return "Monitor pausado";
            return connectedNetwork switch
            {
                null => hasNetworkObservation ? "Rede indisponível" : "Consultando rede…",
                { State: WifiConnectionState.Connected, Ssid.Length: > 0 } snapshot => snapshot.Ssid,
                { State: WifiConnectionState.Connected } => "SSID indisponível",
                { State: WifiConnectionState.Disconnected } => "Wi-Fi desconectado",
                _ => "Rede indisponível"
            };
        }
    }
    public bool ShowOperationNotice => IsBusy || HasError || HasPendingSave || !HasResult && SelectedInterface?.State != WifiConnectionState.Connected;
    public string ActivityTitle => Operation switch
    {
        ProbeOperation.Listing => "Atualizando conexões", ProbeOperation.Collecting => "Coleta em andamento",
        ProbeOperation.Cancelling => "Encerrando a coleta", ProbeOperation.Saving => "Salvando resultado", ProbeOperation.Opening => "Abrindo uma coleta",
        _ => HasPendingSave ? "Salvamento pendente" : HasError ? "Confira os dados da operação" : HasSpeedResult ? "Histórico de internet" : HasResult ? "Resultado da coleta" :
            IsMonitoring ? "Acompanhando seu Wi-Fi" : "Monitor de Wi-Fi"
    };
    public string OperationLabel => Operation switch
    {
        ProbeOperation.Listing => "ATUALIZANDO", ProbeOperation.Collecting => "MEDINDO",
        ProbeOperation.Cancelling => "CANCELANDO", ProbeOperation.Saving => "SALVANDO", ProbeOperation.Opening => "ABRINDO",
        _ => HasPendingSave ? "NÃO SALVO" : HasError ? "VERIFICAR" : HasResult ? "HISTÓRICO" : IsMonitoring ? "AO VIVO" : "PRONTO"
    };
    public string ActivityDescription => IsBusy ? "Acompanhe o estado da operação abaixo" : HasPendingSave ? "Dados em memória aguardando salvamento" :
        HasResult ? "Análise de arquivo local" : IsMonitoring ? "Sem ICMP · sem gravação" : "Selecione uma interface Wi-Fi conectada";
    public ProbeOperation Operation { get => operation; private set { Set(ref operation, value); RefreshState(); } }
    public bool IsBusy => Operation != ProbeOperation.Idle;
    public bool HasPendingSave => pendingSession is not null;
    public bool CanReplaceSession => !IsBusy && !HasPendingSave && !closing;
    public string Status { get => status; private set => Set(ref status, value); }
    public string Error
    {
        get => error;
        private set
        {
            Set(ref error, value); Notify(nameof(HasError)); Notify(nameof(OperationLabel));
            Notify(nameof(ShowOperationNotice)); Notify(nameof(ActivityTitle));
            Notify(nameof(ActivityDescription));
        }
    }
    public string TargetText => SelectedInterface is { State: WifiConnectionState.Connected } ? SelectedInterface.Ipv4Gateway ?? "" : "";
    public string GatewayLabel => string.IsNullOrEmpty(TargetText) ? "Não disponível" : TargetText;
    public string TargetHint => "Gateway IPv4 da interface Wi-Fi, conforme a configuração do Windows.";
    public string TargetError
    {
        get
        {
            if (!allowLegacyCollection || SelectedInterface?.State != WifiConnectionState.Connected) return "";
            var text = TargetText.Trim();
            if (string.IsNullOrEmpty(text)) return "Nenhum gateway IPv4 único disponível. Confira a conexão e atualize as interfaces (F5).";
            if (!IPAddress.TryParse(text, out var address) || address.ToString() != text)
                return "O gateway informado pelo Windows não é um IPv4 válido. Atualize as interfaces (F5).";
            try { ProbeOptions.ValidateTarget(address); return ""; }
            catch (ArgumentException) { return "O gateway não é um destino IPv4 unicast válido. Confira a configuração do Wi-Fi."; }
        }
    }
    public bool HasTargetError => !string.IsNullOrEmpty(TargetError);
    public string OutputFolder { get => outputFolder; private set => Set(ref outputFolder, value); }
    public string SavedPath { get => savedPath; private set { Set(ref savedPath, value); Notify(nameof(HasSavedPath)); Notify(nameof(SavedFileName)); } }
    public string SavedFileName => Path.GetFileName(SavedPath);
    public WifiInterfaceInfo? SelectedInterface
    {
        get => selectedInterface;
        set
        {
            if (!Set(ref selectedInterface, value)) return;
            ClearConnectedNetwork();
            Notify(nameof(TargetText)); Notify(nameof(GatewayLabel)); Notify(nameof(TargetHint));
            Notify(nameof(TargetError)); Notify(nameof(HasTargetError));
            StartCommand.NotifyCanExecuteChanged();
            MonitorCommand.NotifyCanExecuteChanged();
            RestartMonitoring();
            Notify(nameof(IsMonitoring)); Notify(nameof(ActivityTitle)); Notify(nameof(OperationLabel)); Notify(nameof(ShowOperationNotice));
            Notify(nameof(ActivityDescription));
        }
    }
    public IReadOnlyList<WifiInterfaceInfo> Interfaces
    {
        get => interfaces;
        private set
        {
            if (!Set(ref interfaces, value)) return;
            ConnectedInterfaces = value.Where(i => i.State == WifiConnectionState.Connected).ToArray();
            Notify(nameof(ConnectedInterfaces));
        }
    }
    public IReadOnlyList<WifiInterfaceInfo> ConnectedInterfaces { get; private set; } = [];
    public SessionResultViewModel? Result { get => result; private set { Set(ref result, value); Notify(nameof(HasResult)); Notify(nameof(HasLegacyResult)); } }

    public Task RefreshAsync()
    {
        if (!CanReplaceSession) return Task.CompletedTask;
        return RunOperationAsync(ProbeOperation.Listing, async token =>
        {
            Status = "Consultando interfaces Wi-Fi…";
            var previous = SelectedInterface?.Id;
            Interfaces = await wifi.ListInterfacesAsync(token);
            var connected = ConnectedInterfaces;
            SelectedInterface = connected.SingleOrDefault(i => i.Id == previous) ?? (connected.Count == 1 ? connected[0] : null);
            Status = connected.Count switch
            {
                0 => "Nenhuma interface Wi-Fi conectada. Conecte pelo Windows e atualize a lista.",
                1 when !allowLegacyCollection => "Wi-Fi selecionado. Abra Site survey para medir na planta.",
                1 => "Interface conectada selecionada. O teste usará o gateway do Wi-Fi; a pasta será escolhida ao terminar.",
                _ => "Selecione explicitamente uma das interfaces Wi-Fi conectadas."
            };
        });
    }

    public Task StartAsync()
    {
        if (!allowLegacyCollection || !CanReplaceSession) return Task.CompletedTask;
        return RunOperationAsync(ProbeOperation.Collecting, async token =>
        {
            var selected = SelectedInterface;
            if (selected is null || selected.State != WifiConnectionState.Connected || selected.Id == Guid.Empty)
                throw new ArgumentException("Selecione uma interface Wi-Fi conectada.");
            // Reconsultar a configuração antes do teste evita usar o gateway de uma conexão anterior.
            Interfaces = await wifi.ListInterfacesAsync(token);
            SelectedInterface = Interfaces.SingleOrDefault(i => i.Id == selected.Id);
            selected = SelectedInterface;
            if (selected?.State != WifiConnectionState.Connected)
                throw new ArgumentException("A interface Wi-Fi não está mais conectada. Atualize as interfaces (F5).");
            if (HasTargetError) throw new ArgumentException(TargetError);
            var text = TargetText.Trim();
            if (!IPAddress.TryParse(text, out var target) || target.ToString() != text)
                throw new ArgumentException("Informe um IPv4 decimal completo, sem DNS, abreviações ou formato octal.");
            var options = new ProbeOptions(target, selected.Id, selected.Description);
            try { options.Validate(); }
            catch (ArgumentException) { throw new ArgumentException("Use um IPv4 unicast; loopback, multicast, broadcast e endereço zero não são aceitos."); }
            monitoringRequested = false;
            Result = null;
            SetSpeedResult(null);
            SavedPath = "";
            SelectedTabIndex = 1;
            Signal.Begin();
            Status = signalRefresher is null ?
                "Medindo por 60 segundos. O sinal em dBm é atualizado a cada leitura concluída; cancelar permite escolher onde salvar a sessão parcial." :
                "Medindo por 60 segundos com varredura Wi-Fi a cada 5 s. A varredura pode aumentar o RTT; isso será registrado no JSON.";
            var updates = Channel.CreateUnbounded<ProbeSample>(new UnboundedChannelOptions
            {
                SingleReader = true, SingleWriter = false, AllowSynchronousContinuations = false
            });
            var display = ReadSignalAsync(updates.Reader);
            var scans = new List<WifiScanObservation>();
            using var refreshCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            var refresh = RefreshSignalLoopAsync(selected.Id, refreshCancellation.Token, scans);
            // O coletor mantém a agenda e o controle de rota existentes, fora da thread gráfica.
            try { pendingSession = await Task.Run(() => runner.RunAsync(options, token, signalUpdates: updates.Writer)); }
            finally
            {
                refreshCancellation.Cancel();
                await refresh;
                updates.Writer.TryComplete();
                await display;
                Signal.End();
            }
            if (signalRefresher is not null)
                pendingSession = pendingSession with { ActiveWifiScanning = true, WifiScans = scans.ToArray(), CompletedAt = clock.Capture() };
            Signal.Load(pendingSession);
            RefreshState();
            Result = new(pendingSession);
            await SavePendingCoreAsync();
        });
    }

    public Task OpenAsync(string path)
    {
        if (!CanReplaceSession) return Task.CompletedTask;
        return RunOperationAsync(ProbeOperation.Opening, async token =>
        {
            Status = "Abrindo e analisando o JSON local…";
            if (readSpeedHistory is not null && await readSpeedHistory(path, token) is { } speed)
            {
                Result = null;
                SetSpeedResult(speed);
                monitoringRequested = false;
                Signal.Load(speed);
                SelectedTabIndex = 6;
                SavedPath = Path.GetFullPath(path);
                Status = "Resultado de velocidade aberto. O arquivo original foi preservado.";
                return;
            }
            var session = await read(path, token);
            var loaded = new SessionResultViewModel(session);
            SetSpeedResult(null);
            Result = loaded;
            monitoringRequested = false;
            Signal.Load(session);
            SelectedTabIndex = 1;
            SavedPath = Path.GetFullPath(path);
            Status = "JSON aberto para análise. O arquivo original foi preservado.";
        });
    }

    public Task RetrySaveAsync()
    {
        if (IsBusy || !HasPendingSave || closing) return Task.CompletedTask;
        return RunOperationAsync(ProbeOperation.Saving, _ => SavePendingCoreAsync());
    }

    private async Task ReadSignalAsync(ChannelReader<ProbeSample> reader)
    {
        // Retomar na thread gráfica; o produtor usa TryWrite e nunca espera a renderização.
        await foreach (var sample in reader.ReadAllAsync())
        {
            // Uma consulta atrasada não pode substituir a identidade de uma posição mais recente.
            if (sample.Disposition == SlotDisposition.Dispatched && sample.Sequence >= connectedNetworkSequence)
            {
                connectedNetworkSequence = sample.Sequence;
                UpdateConnectedNetwork(sample.Wifi);
            }
            Signal.Accept(sample);
        }
    }

    public void StartMonitoring()
    {
        if (!CanReplaceSession) return;
        monitoringRequested = true;
        ClearConnectedNetwork();
        Result = null;
        SetSpeedResult(null);
        SavedPath = "";
        SelectedTabIndex = 0;
        Status = SelectedInterface?.State == WifiConnectionState.Connected ?
            !allowLegacyCollection ? "Monitor local ativo. Abra a planta para medir nos pontos." :
            "Sinal da interface selecionada, sem ICMP e sem gravação. Inicie uma medição para salvar uma sessão de 60 s." :
            Interfaces.Any(i => i.State == WifiConnectionState.Connected) ? "Selecione uma interface Wi-Fi conectada." :
            "Nenhuma interface Wi-Fi conectada. Conecte pelo Windows e atualize a lista.";
        RestartMonitoring();
        RefreshState();
    }

    private void RestartMonitoring()
    {
        if (!monitoringRequested || !CanReplaceSession) return;
        monitoringCancellation?.Cancel();
        if (SelectedInterface is not { State: WifiConnectionState.Connected } selected)
        {
            Nearby.Pause();
            Signal.WaitForInterface();
            return;
        }
        Signal.BeginPreview();
        var cancellation = new CancellationTokenSource();
        monitoringCancellation = cancellation;
        monitoringTask = MonitorAfterAsync(monitoringTask, selected.Id, cancellation);
    }

    internal event Action<long, WifiSnapshot>? MonitorReading;
    internal event Action<NearbyWifiSnapshot>? NearbyReading;
    internal long ReadingSequence { get; private set; }
    internal long MonitorClockFrequency => clock.Frequency;

    private async Task MonitorAfterAsync(Task previous, Guid id, CancellationTokenSource cancellation)
    {
        using (cancellation)
        {
            var token = cancellation.Token;
            Task refreshTask = Task.CompletedTask;
            Task nearbyTask = Task.CompletedTask;
            try
            {
                await previous;
                token.ThrowIfCancellationRequested();
                refreshTask = RefreshSignalLoopAsync(id, token);
                if (nearbyReader is not null) { Nearby.Begin(id); nearbyTask = ReadNearbyLoopAsync(id, token); }
                var began = clock.Capture();
                while (true)
                {
                    var started = clock.Capture();
                    var sequence = ++ReadingSequence;
                    WifiSnapshot snapshot;
                    try { snapshot = await wifi.ReadAsync(id, token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        snapshot = WifiSnapshot.Unavailable(id, started, clock.Capture(),
                            new(IssueKind.AdapterError, "Wi-Fi", "Não foi possível consultar o adaptador."));
                    }
                    token.ThrowIfCancellationRequested();
                    UpdateConnectedNetwork(snapshot);
                    Nearby.DescribeConnection(snapshot);
                    Signal.AcceptPreview(snapshot, clock.ElapsedSince(began.MonotonicTicks));
                    MonitorReading?.Invoke(sequence, snapshot);
                    var remaining = ProbeOptions.Interval - clock.ElapsedSince(started.MonotonicTicks);
                    await Task.Delay(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                await refreshTask;
                await nearbyTask;
                if (ReferenceEquals(monitoringCancellation, cancellation)) { monitoringCancellation = null; Nearby.Pause(); }
            }
        }
    }

    private async Task ReadNearbyLoopAsync(Guid id, CancellationToken token)
    {
        try
        {
            while (true)
            {
                NearbyWifiSnapshot value;
                try { value = await nearbyReader!.ReadAsync(id, token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                { value = new(id, clock.Capture().Utc, [], [new(IssueKind.AdapterError, "Redes próximas", "Não foi possível consultar o cache BSS.")]); }
                token.ThrowIfCancellationRequested();
                Nearby.Accept(value);
                NearbyReading?.Invoke(value);
                await Task.Delay(TimeSpan.FromSeconds(5), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task RefreshSignalLoopAsync(Guid id, CancellationToken token, List<WifiScanObservation>? scans = null)
    {
        if (signalRefresher is null) return;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var started = clock.Capture();
                Signal.DescribeRefresh("Atualizando o sinal por varredura Wi-Fi… Pode elevar a latência.", "Varredura em andamento");
                var result = await signalRefresher.RefreshAsync(id, token);
                scans?.Add(result);
                token.ThrowIfCancellationRequested();
                Signal.DescribeRefresh(result.Completed ?
                    $"Varredura confirmada às {result.CompletedAt.Utc.ToLocalTime():HH:mm:ss} · atualização a cada 5 s" :
                    $"Varredura não confirmada: {result.Issue?.Kind} (código {result.Issue?.NativeCode?.ToString() ?? "n/a"}). O RSSI pode estar desatualizado.",
                    result.Completed ? $"Varredura às {result.CompletedAt.Utc.ToLocalTime():HH:mm:ss}" : "Atualização não confirmada");
                var remaining = TimeSpan.FromSeconds(5) - clock.ElapsedSince(started.MonotonicTicks);
                await Task.Delay(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!token.IsCancellationRequested)
                Signal.DescribeRefresh("Não foi possível atualizar por varredura. O RSSI pode estar desatualizado.", "Falha ao atualizar o sinal");
        }
    }

    public void Cancel()
    {
        if (Operation != ProbeOperation.Collecting) return;
        Operation = ProbeOperation.Cancelling;
        Status = "Cancelamento solicitado. Aguardando operações pendentes para escolher onde salvar a sessão parcial…";
        operationCancellation?.Cancel();
    }

    public async Task<bool> RequestCloseAsync()
    {
        Nearby.Pause();
        closing = true;
        monitoringCancellation?.Cancel();
        RefreshState();
        if (Operation == ProbeOperation.Collecting) Cancel();
        else operationCancellation?.Cancel();
        await activeOperation;
        await monitoringTask;
        if (!HasPendingSave) return true;
        closing = false;
        Status = "A janela permanece aberta: há uma sessão não salva. Escolha onde salvar ou descarte explicitamente.";
        RefreshState();
        return false;
    }

    private Task RunOperationAsync(ProbeOperation next, Func<CancellationToken, Task> action)
    {
        if (IsBusy || closing) return Task.CompletedTask;
        Operation = next;
        Nearby.Pause();
        ClearConnectedNetwork();
        monitoringCancellation?.Cancel();
        Error = "";
        activeOperation = CompleteAsync(action);
        return activeOperation;
    }

    private async Task CompleteAsync(Func<CancellationToken, Task> action)
    {
        using var cancellation = new CancellationTokenSource();
        operationCancellation = cancellation;
        try
        {
            if (!monitoringTask.IsCompleted) Status = "Aguardando a varredura em andamento antes de continuar…";
            await monitoringTask;
            await action(cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { Status = "Operação cancelada."; }
        catch (Exception ex) { ShowError(ex); }
        finally
        {
            operationCancellation = null;
            Operation = ProbeOperation.Idle;
            RestartMonitoring();
        }
    }

    private async Task SavePendingCoreAsync()
    {
        var session = pendingSession ?? throw new InvalidOperationException("Não há sessão pendente.");
        Operation = ProbeOperation.Saving;
        Status = "Coleta encerrada. Escolha uma pasta para salvar o resultado em JSON.";
        var chosenFolder = dialogs.ChooseOutputFolder(OutputFolder);
        if (chosenFolder is null)
        {
            Status = "Resultado não salvo. Os dados continuam em memória; use Escolher onde salvar para continuar.";
            RefreshState();
            return;
        }
        if (string.IsNullOrWhiteSpace(chosenFolder)) throw new ArgumentException("Escolha uma pasta local de resultados.");
        var folder = Path.GetFullPath(chosenFolder);
        OutputFolder = folder;
        var path = Path.Combine(folder, $"sinalmap-{session.StartedAt.Utc:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        Status = "Salvando o JSON local. Aguarde antes de fechar…";
        // A persistência é independente do cancelamento da aquisição e não sobrescreve arquivos.
        await Task.Run(() => store.SaveAsync(session, path, CancellationToken.None));
        pendingSession = null;
        SavedPath = path;
        SessionSaved?.Invoke(session, path);
        Status = session.Cancelled ? "Sessão parcial salva após cancelamento." : "Coleta concluída e salva. Examine as métricas e ocorrências abaixo.";
        RefreshState();
    }

    private void ShowError(Exception ex)
    {
        Error = ex switch
        {
            ArgumentException => ex.Message,
            UnauthorizedAccessException => "Acesso negado. Confira as permissões da pasta ou do arquivo.",
            InvalidDataException or JsonException => "JSON inválido, inconsistente ou de versão não suportada.",
            IOException => "Não foi possível ler ou salvar o arquivo. Confira a pasta, o espaço e as permissões.",
            TimeoutException => "A consulta excedeu o tempo de espera. Confira o Wi-Fi e tente atualizar novamente.",
            _ => describeError?.Invoke(ex) ?? "A operação falhou. Confira a interface Wi-Fi e tente novamente."
        };
        Status = HasPendingSave ? "Falha ao salvar. Os dados continuam em memória; escolha uma pasta e tente salvar novamente." : "A operação não foi concluída.";
    }

    private void RefreshState()
    {
        Notify(nameof(IsBusy)); Notify(nameof(HasPendingSave)); Notify(nameof(CanReplaceSession));
        Notify(nameof(OperationLabel));
        Notify(nameof(IsMonitoring)); Notify(nameof(ActivityTitle)); Notify(nameof(ShowOperationNotice));
        Notify(nameof(ActivityDescription));
        Notify(nameof(ConnectedNetworkName));
        RefreshCommand?.NotifyCanExecuteChanged(); StartCommand?.NotifyCanExecuteChanged(); OpenCommand?.NotifyCanExecuteChanged();
        MonitorCommand?.NotifyCanExecuteChanged();
        CancelCommand?.NotifyCanExecuteChanged(); RetrySaveCommand?.NotifyCanExecuteChanged();
        DiscardCommand?.NotifyCanExecuteChanged();
    }

    private void ClearConnectedNetwork()
    {
        connectedNetworkSequence = -1;
        connectedNetwork = null;
        hasNetworkObservation = false;
        Notify(nameof(ConnectedNetworkName));
    }

    private void UpdateConnectedNetwork(WifiSnapshot? snapshot)
    {
        hasNetworkObservation = true;
        connectedNetwork = snapshot?.InterfaceId == SelectedInterface?.Id ? snapshot : null;
        Notify(nameof(ConnectedNetworkName));
    }
}
