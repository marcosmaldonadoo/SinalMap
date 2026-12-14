using System.ComponentModel;
using SinalMap.Application;
using SinalMap.Domain;

namespace SinalMap.Presentation;

/// <summary>Coordena anotações manuais da planta sem alterar a aquisição ou o JSON de coleta.</summary>
public sealed partial class FloorPlanViewModel : ObservableObject
{
    private readonly IFloorPlanProjectStore store;
    private readonly IFloorPlanDialogs dialogs;
    private readonly IFloorPlanImageLoader images;
    private FloorPlanProject? project;
    private FloorPlanProject? savedProject;
    private FloorPlanPoint? selectedPoint;
    private PlanPlacement? placement;
    private string? projectPath;
    private bool busy;
    private bool dirty;
    private bool movingPoint;
    private bool addingContinuous;
    private FloorPlanPlacementMode placementMode;
    private FloorPlanProject? feedbackProject;
    private IReadOnlyList<PlanPointFeedback> pointFeedback = [];
    private SignalHistoryViewModel observedSignal;
    private bool showPointResults = true;
    private string pointSearch = "";
    private int pointFilterIndex;
    private bool sortPointsByName;
    private IReadOnlyList<PlanPointFeedback>? filteredSource;
    private IReadOnlyList<PlanPointFeedback> visiblePointFeedback = [];
    private string error = "";
    private string status = "Importe uma foto ou imagem da planta para começar.";

    public FloorPlanViewModel(ProbeViewModel probe, IFloorPlanProjectStore store,
        IFloorPlanDialogs dialogs, IFloorPlanImageLoader images)
    {
        Probe = probe;
        Walk = new(probe);
        this.store = store;
        this.dialogs = dialogs;
        this.images = images;
        ImportCommand = new(ImportAsync, ShowError, () => CanEdit);
        OpenCommand = new(OpenAsync, ShowError, () => CanEdit);
        SaveCommand = new(() => SaveAsync(), ShowError, () => CanEdit && HasProject);
        SaveAsCommand = new(() => SaveAsync(choosePath: true), ShowError, () => CanEdit && HasProject);
        MarkRouterCommand = new(() => { SetMode(FloorPlanPlacementMode.Router); return Task.CompletedTask; }, ShowError, () => CanEdit && HasProject);
        AddPointCommand = new(() => BeginAddingPoints(false), ShowError, () => CanAddPoint);
        AddRouteCommand = new(() => BeginAddingPoints(true), ShowError, () => CanAddPoint);
        MoveEarlierCommand = new(() => ReorderPoint(-1), ShowError, () => CanReorderPoint(-1));
        MoveLaterCommand = new(() => ReorderPoint(1), ShowError, () => CanReorderPoint(1));
        MovePointCommand = new(() => { addingContinuous = false; movingPoint = true; SetMode(FloorPlanPlacementMode.Point); return Task.CompletedTask; }, ShowError, () => CanMovePoint);
        CancelPlacementCommand = new(() => { CancelPlacement(); return Task.CompletedTask; }, ShowError, () => CanEdit && IsPlacing);
        ReviewCommand = new(ReviewWeakestAsync, ShowError, () => CanEdit && HasBelowGoal);
        SetSurveyReferenceCommand = new(SetSurveyReferenceAsync, ShowError, () => CanEdit && SurveyCount > 0);
        SurveyCommand = new(SurveyAsync, ShowError, () => CanSurvey);
        StopSurveyCommand = new(() => { surveyStop?.Cancel(); return Task.CompletedTask; }, ShowError, () => IsSurveying);
        NextSurveyCommand = new(() => { SelectSurveyPoint(); return Task.CompletedTask; }, ShowError, () => CanEdit && PendingVisitCount > 0);
        MeasureCommand = new(MeasureAsync, ShowError, () => CanMeasure);
        RetrySessionSaveCommand = new(RetrySessionSaveAsync, ShowError, () => !busy && Probe.RetrySaveCommand.CanExecute(null));
        NextUnmeasuredCommand = new(() => { SelectNextUnmeasured(); return Task.CompletedTask; }, ShowError,
            () => CanEdit && PointFeedback.Any(p => !p.HasMeasurement));
        ClearPointFiltersCommand = new(() => { PointSearch = ""; PointFilterIndex = 0; return Task.CompletedTask; }, ShowError);
        Probe.PropertyChanged += OnProbeChanged;
        Probe.SessionSaved += OnSessionSaved;
        observedSignal = Probe.Signal;
        observedSignal.PropertyChanged += OnSignalChanged;
    }

    public ProbeViewModel Probe { get; }
    public WifiWalkViewModel Walk { get; }
    public AsyncCommand ImportCommand { get; }
    public AsyncCommand OpenCommand { get; }
    public AsyncCommand SaveCommand { get; }
    public AsyncCommand SaveAsCommand { get; }
    public AsyncCommand MarkRouterCommand { get; }
    public AsyncCommand AddPointCommand { get; }
    public AsyncCommand AddRouteCommand { get; }
    public AsyncCommand MoveEarlierCommand { get; }
    public AsyncCommand MoveLaterCommand { get; }
    public AsyncCommand MovePointCommand { get; }
    public AsyncCommand CancelPlacementCommand { get; }
    public AsyncCommand MeasureCommand { get; }
    public AsyncCommand RetrySessionSaveCommand { get; }
    public AsyncCommand NextUnmeasuredCommand { get; }
    public AsyncCommand ClearPointFiltersCommand { get; }
    public bool HasProject => project is not null;
    public bool IsDirty => dirty;
    public bool RequiresCloseReview => dirty || busy || placement is not null;
    public bool CanEdit => !busy && Probe.CanReplaceSession;
    public bool CanEditProject => CanEdit && HasProject;
    private bool CanAddPoint => CanEditProject && Points.Count < FloorPlanValidation.MaximumPoints;
    public bool CanMovePoint => CanEdit && SelectedPoint is not null && SelectedMeasurements.Count == 0;
    public bool CanMeasure => CanEdit && project?.Router is not null && project.Measurements.Count < FloorPlanValidation.MaximumMeasurements &&
        SelectedPoint is not null && Probe.StartCommand.CanExecute(null);
    public bool HasError => !string.IsNullOrEmpty(Error);
    public bool HasSelectedPoint => SelectedPoint is not null;
    public bool HasSelectedMeasurements => SelectedMeasurements.Count > 0;
    public string Error { get => error; private set { Set(ref error, value); Notify(nameof(HasError)); } }
    public string Status { get => status; private set => Set(ref status, value); }
    public string ProjectFileLabel => projectPath is null ? "Projeto ainda não salvo" : Path.GetFileName(projectPath);
    public string SaveState => (IsDirty ? "Alterações não salvas" : HasProject ? "Projeto salvo" : "Somente no seu computador") +
        (surveys.Count > 0 ? " · medições apenas nesta sessão" : "");
    public string ImageDescription => project is { } p ? $"{p.ImageFileName} · {p.ImagePixelWidth} × {p.ImagePixelHeight}" : "PNG ou JPEG · até 20 MB";
    public byte[]? ImageBytes => project?.ImageBytes;
    public PlanPosition? Router => project?.Router;
    public IReadOnlyList<FloorPlanPoint> Points => project?.Points ?? [];
    public IReadOnlyList<PlanPointFeedback> PointFeedback
    {
        get
        {
            if (!ReferenceEquals(feedbackProject, project))
            {
                feedbackProject = project;
                pointFeedback = FloorPlanSignalFeedback.Create(project).Select(WithLocalSurvey).ToArray();
            }
            return pointFeedback;
        }
    }
    public Guid? SelectedPointId { get => SelectedPoint?.Id; set { if (value is { } id) SelectPoint(id); } }
    public PlanPointFeedback? SelectedPointFeedback => PointFeedback.FirstOrDefault(p => p.PointId == SelectedPointId);
    public string SelectedPointTitle => SelectedPointFeedback is { } point ? $"{point.Number:00} · {point.Name}" : "Escolha um ponto";
    public string SelectedPointResult => SelectedPointFeedback is not { } point ? "Nenhum ponto selecionado" :
        surveys.ContainsKey(point.PointId) ? point.Detail.Split('\n')[0] :
        !point.HasMeasurement || point.Band == SignalVisualBand.Unavailable ? point.ValueLabel :
        $"{(point.IsPartial ? "Média parcial" : "Média salva")} · {point.ValueLabel}";
    public string PointSearch
    {
        get => pointSearch;
        set { if (Set(ref pointSearch, value ?? "")) RefreshPointList(); }
    }
    public int PointFilterIndex
    {
        get => pointFilterIndex;
        set { if (value is >= 0 and <= 5 && Set(ref pointFilterIndex, value)) RefreshPointList(); }
    }
    public bool SortPointsByName
    {
        get => sortPointsByName;
        set { if (Set(ref sortPointsByName, value)) RefreshPointList(); }
    }
    public IReadOnlyList<PlanPointFeedback> VisiblePointFeedback
    {
        get
        {
            var source = PointFeedback;
            if (!ReferenceEquals(filteredSource, source))
            {
                filteredSource = source;
                var query = source.Where(p => p.Name.Contains(PointSearch.Trim(), StringComparison.CurrentCultureIgnoreCase))
                    .Where(p => PointFilterIndex switch
                    {
                        1 => !p.HasMeasurement,
                        2 => p.HasMeasurement,
                        3 => p.HasMeasurement && (p.Band == SignalVisualBand.Unavailable || p.IsPartial),
                        4 => NeedsVisit(p),
                        5 => !NeedsVisit(p) && surveys[p.PointId].Mean < SurveyGoal,
                        _ => true
                    });
                if (PointFilterIndex == 5 && !SortPointsByName) query = query.OrderBy(p => surveys[p.PointId].Mean);
                visiblePointFeedback = (SortPointsByName ? query.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase) : query).ToArray();
            }
            return visiblePointFeedback;
        }
    }
    public string PointListSummary => $"{VisiblePointFeedback.Count} de {Points.Count} pontos";
    public bool HasNoVisiblePoints => VisiblePointFeedback.Count == 0;
    public string EmptyPointListHint => Points.Count == 0 ? "Crie o primeiro ponto na planta." : "Nenhum ponto corresponde à busca e ao filtro.";
    public bool ShowPointResults { get => showPointResults; set => Set(ref showPointResults, value); }
    public Guid? CollectionPointId => IsSurveying ? SelectedPointId : Probe.Signal.IsCollecting && Probe.Operation is ProbeOperation.Collecting or ProbeOperation.Cancelling ? placement?.PointId : null;
    public int? LiveRssiDbm => IsSurveying ? surveyLive : CollectionPointId is not null ? Probe.Signal.CurrentRssiDbm : null;
    public string LegendCaption => CollectionPointId is not null ?
        "Ponto ativo mostra o RSSI instantâneo." : MapModeIndex == GoalMap ?
        $"Meta de {SurveyGoal} dBm · RSSI médio da sessão" : MapModeIndex == DifferenceMap ?
        "Diferença em dB entre a média atual e a referência do ponto" : surveys.Count > 0 ?
        "RSSI médio em dBm · meta aplicada só às medições locais desta sessão" :
        "RSSI médio da última coleta salva · faixas em dBm";
    public string VisualSummary
    {
        get
        {
            var feedback = PointFeedback;
            var measured = feedback.Count(p => p.Band is not (SignalVisualBand.Unmeasured or SignalVisualBand.Unavailable));
            var pending = feedback.Count(p => !p.HasMeasurement);
            var unavailable = feedback.Count - measured - pending;
            return $"{measured} de {feedback.Count} com RSSI" +
                (pending > 0 ? $" · {pending} {(pending == 1 ? "não medido" : "não medidos")}" : "") +
                (unavailable > 0 ? $" · {unavailable} sem valor atual" : "");
        }
    }
    public FloorPlanPlacementMode PlacementMode => placementMode;
    public bool IsPlacing => PlacementMode != FloorPlanPlacementMode.Select;
    public string RouterStatus => Router is null ? "Ainda não marcado" : "Posição marcada por você";
    public string PlacementHint => PlacementMode switch
    {
        FloorPlanPlacementMode.Router => "Clique na imagem onde fica o roteador. Enter confirma a posição pelo teclado.",
        FloorPlanPlacementMode.Point when addingContinuous => "Marque os locais na ordem da visita. Esc termina a marcação.",
        FloorPlanPlacementMode.Point => movingPoint ? "Clique para ajustar este ponto sem coletas." : "Clique na imagem onde o notebook fará a medição.",
        _ => "Selecione um ponto na planta ou na lista. As marcações são manuais."
    };
    public string MeasurementHint => !HasProject ? "Importe a planta da loja." : Router is null ? "Marque onde fica o roteador." :
        SelectedPoint is null ? "Marque e selecione um ponto de medição." : Probe.HasPendingSave ? "Salve ou descarte a coleta pendente antes de continuar." :
        project!.Measurements.Count >= FloorPlanValidation.MaximumMeasurements ? "Este projeto atingiu o limite de coletas. Inicie outro projeto para continuar." :
        Probe.HasTargetError ? "Confira o gateway do Wi-Fi na janela principal." : !Probe.StartCommand.CanExecute(null) && !Probe.IsBusy ?
        "Confira a interface Wi-Fi na janela principal." :
        $"Vá com o notebook até {SelectedPoint.Name} e permaneça ali durante os 60 segundos.";
    public string ProjectName
    {
        get => project?.Name ?? "";
        set
        {
            if (!CanEdit || project is null || project.Name == value) return;
            project = project with { Name = value };
            MarkDirty(); Notify();
        }
    }
    public FloorPlanPoint? SelectedPoint
    {
        get => selectedPoint;
        set
        {
            // A ListBox publica null ao substituir sua lista. A seleção por ID continua válida.
            if (!CanEdit || value is null || !Points.Any(p => p.Id == value.Id)) return;
            if (!Set(ref selectedPoint, value)) return;
            movingPoint = false;
            SetMode(FloorPlanPlacementMode.Select);
            Refresh();
        }
    }
    public string SelectedPointName
    {
        get => SelectedPoint?.Name ?? "";
        set
        {
            if (!CanEdit || project is null || selectedPoint is null || selectedPoint.Name == value) return;
            var changed = selectedPoint with { Name = value };
            project = project with { Points = Points.Select(p => p.Id == changed.Id ? changed : p).ToArray() };
            selectedPoint = changed;
            MarkDirty(); Notify(nameof(Points)); Notify(nameof(SelectedPoint)); Refresh();
        }
    }
    public IReadOnlyList<PlacedMeasurement> SelectedMeasurements => selectedPoint is null ? [] :
        project!.Measurements.Where(m => m.PointId == selectedPoint.Id).Reverse().OrderByDescending(m => m.CompletedAt).ToArray();
    public string SelectedMeasurementSummary => SelectedPointFeedback is { } survey && surveys.ContainsKey(survey.PointId) ? "Levantamento apenas nesta sessão." :
        SelectedMeasurements.Count == 0 ? "Nenhuma coleta vinculada a este ponto." :
        $"{SelectedMeasurements.Count} coleta(s) vinculada(s). Posições anteriores ficam preservadas.";
    public string LatestRssi => SelectedPointFeedback is { } survey && surveys.ContainsKey(survey.PointId) ? survey.ValueLabel :
        SelectedMeasurements.FirstOrDefault() is { RssiCount: > 0, RssiMeanDbm: { } mean } ?
        $"{mean:0.0} dBm" : "—";
    public string LatestRssiHint => SelectedPointFeedback is { } survey && surveys.ContainsKey(survey.PointId) ? survey.Detail :
        SelectedMeasurements.FirstOrDefault() is { } m ?
        $"Média de {m.RssiCount} leituras · {(m.Cancelled ? "coleta parcial" : "coleta concluída")}" +
        (m.RouterPosition != Router || m.PointPosition != SelectedPoint?.Position ? "\nAs marcações atuais diferem das usadas nesta coleta." : "") : "Média da última coleta neste ponto";

    private Task BeginAddingPoints(bool continuous)
    {
        PointSearch = "";
        PointFilterIndex = 0;
        SortPointsByName = false;
        movingPoint = false;
        addingContinuous = continuous;
        SetMode(FloorPlanPlacementMode.Point);
        return Task.CompletedTask;
    }

    private int SelectedPointIndex => Points.ToList().FindIndex(p => p.Id == SelectedPointId);

    private bool CanReorderPoint(int offset)
    {
        if (!CanEditProject || IsPlacing || SelectedPoint is null) return false;
        var index = SelectedPointIndex;
        return index >= 0 && index + offset >= 0 && index + offset < Points.Count;
    }

    private Task ReorderPoint(int offset)
    {
        if (!CanReorderPoint(offset) || project is null) return Task.CompletedTask;
        var points = Points.ToArray();
        var index = SelectedPointIndex;
        (points[index], points[index + offset]) = (points[index + offset], points[index]);
        project = project with { Points = points };
        PointSearch = "";
        PointFilterIndex = 0;
        SortPointsByName = false;
        MarkDirty();
        Status = $"{SelectedPoint?.Name} passou para a posição {index + offset + 1} do roteiro.";
        Refresh();
        return Task.CompletedTask;
    }

    public void Place(PlanPosition position)
    {
        if (!CanEdit || project is null || !double.IsFinite(position.X) || !double.IsFinite(position.Y) ||
            position.X is < 0 or > 1 || position.Y is < 0 or > 1) return;
        if (PlacementMode == FloorPlanPlacementMode.Router)
            project = project with { Router = position };
        else if (PlacementMode == FloorPlanPlacementMode.Point)
        {
            if (movingPoint && selectedPoint is not null && SelectedMeasurements.Count == 0)
            {
                selectedPoint = selectedPoint with { Position = position };
                project = project with { Points = Points.Select(p => p.Id == selectedPoint.Id ? selectedPoint : p).ToArray() };
            }
            else
            {
                if (Points.Count >= FloorPlanValidation.MaximumPoints) return;
                var nextNumber = Points.Count + 1;
                while (Points.Any(p => string.Equals(p.Name, $"Ponto {nextNumber}", StringComparison.CurrentCultureIgnoreCase)))
                    nextNumber++;
                selectedPoint = new(Guid.NewGuid(), $"Ponto {nextNumber}", position);
                project = project with { Points = [.. Points, selectedPoint] };
            }
        }
        else return;
        movingPoint = false;
        var keepAdding = addingContinuous && Points.Count < FloorPlanValidation.MaximumPoints;
        if (!keepAdding) SetMode(FloorPlanPlacementMode.Select);
        MarkDirty(); Refresh();
        Status = keepAdding ? $"{SelectedPoint?.Name} marcado. Clique no próximo local ou pressione Esc." : Router is null ? "Marque o roteador para continuar." : SelectedPoint is null ? "Agora marque um ponto de medição." : "Posições prontas. Confira o nome do ponto antes de medir.";
    }

    public bool RemoveSelectedPoint(Guid id)
    {
        if (!CanMovePoint || SelectedPointId != id || project is null) return false;

        var index = SelectedPointIndex;
        if (index < 0) return false;
        var remaining = Points.Where(p => p.Id != id).ToArray();
        project = project with { Points = remaining };
        surveys.Remove(id);
        reference.Remove(id);
        selectedPoint = null;
        CancelPlacement();
        if (remaining.Length > 0) SelectPoint(remaining[Math.Min(index, remaining.Length - 1)].Id);
        MarkDirty();
        Status = "Ponto removido. Salve o projeto para aplicar a alteração.";
        Refresh();
        return true;
    }

    public void SelectPoint(Guid id)
    {
        if (!CanEdit || !Points.Any(p => p.Id == id)) return;
        if (!VisiblePointFeedback.Any(p => p.PointId == id)) { PointSearch = ""; PointFilterIndex = 0; }
        SelectedPoint = Points.First(p => p.Id == id);
    }

    private void SelectNextUnmeasured()
    {
        var current = PointFeedback.ToList().FindIndex(p => p.PointId == SelectedPointId);
        var next = PointFeedback.Skip(current + 1).Concat(PointFeedback.Take(current + 1)).FirstOrDefault(p => !p.HasMeasurement);
        if (next is not null) SelectPoint(next.PointId);
    }

    private void RefreshPointList()
    {
        filteredSource = null;
        Notify(nameof(VisiblePointFeedback)); Notify(nameof(PointListSummary));
        Notify(nameof(HasNoVisiblePoints)); Notify(nameof(EmptyPointListHint));
        Notify(nameof(MapPoints));
        Notify(nameof(SelectedPointId));
    }
    public void CancelPlacement() { if (CanEdit) SetMode(FloorPlanPlacementMode.Select); }

    public async Task ImportAsync()
    {
        if (!CanEdit || !await PrepareReplacementAsync()) return;
        var path = dialogs.ChooseImage();
        if (path is null) return;
        await RunAsync(async () =>
        {
            var image = await images.ReadAsync(path, CancellationToken.None);
            images.Validate(image);
            var candidate = new FloorPlanProject(1, Guid.NewGuid(), Path.GetFileNameWithoutExtension(image.FileName),
                image.FileName, image.Bytes, image.PixelWidth, image.PixelHeight, null, [], []);
            FloorPlanValidation.Validate(candidate);
            projectPath = null; savedProject = null;
            ReplaceProject(candidate, true);
            SetMode(FloorPlanPlacementMode.Router);
            Status = "Planta importada. Marque o roteador na imagem.";
        });
    }

    public async Task OpenAsync()
    {
        if (!CanEdit || !await PrepareReplacementAsync()) return;
        var path = dialogs.ChooseProject();
        if (path is null) return;
        await RunAsync(async () =>
        {
            var candidate = await store.ReadAsync(path, CancellationToken.None);
            FloorPlanValidation.Validate(candidate);
            images.Validate(new(candidate.ImageFileName, candidate.ImageBytes, candidate.ImagePixelWidth, candidate.ImagePixelHeight));
            projectPath = Path.GetFullPath(path); savedProject = candidate;
            ReplaceProject(candidate, false);
            Status = "Projeto aberto. A foto e as marcações foram restauradas; nenhuma coleta foi iniciada.";
        });
    }

    public async Task<bool> SaveAsync(bool choosePath = false)
    {
        if (!CanEdit || project is null) return false;
        var saved = false;
        await RunAsync(async () => saved = await SaveCoreAsync(choosePath));
        return saved;
    }

    public async Task MeasureAsync()
    {
        if (!CanMeasure || project?.Router is not { } router || selectedPoint is not { } point) return;
        await RunAsync(async () =>
        {
            // A cópia é anterior a qualquer espera por disco, varredura ou aquisição.
            var captured = new PlanPlacement(project.Id, point.Id, point.Name, point.Position, router);
            if (!await SaveCoreAsync(false)) return;
            placement = captured;
            await Probe.StartAsync();
            if (!Probe.HasPendingSave)
            {
                placement = null;
                if (IsDirty) await SaveCoreAsync(false);
            }
        });
    }

    public async Task RetrySessionSaveAsync()
    {
        if (busy || !Probe.RetrySaveCommand.CanExecute(null)) return;
        await RunAsync(async () =>
        {
            await Probe.RetrySaveAsync();
            if (!Probe.HasPendingSave && IsDirty) await SaveCoreAsync(false);
        });
    }

    public async Task<bool> CanCloseAsync()
    {
        if (busy || Probe.IsBusy || Probe.HasPendingSave)
        {
            Status = IsSurveying ? "Conclua ou cancele a medição antes de fechar." : "Finalize a operação ou use Parar e salvar parcial. Resolva o salvamento pendente antes de fechar a planta.";
            return false;
        }
        if (!dirty) return true;
        switch (dialogs.ConfirmUnsavedChanges())
        {
            case UnsavedProjectChoice.Save: return await SaveAsync();
            case UnsavedProjectChoice.Discard:
                ReplaceProject(savedProject, false);
                return true;
            default: return false;
        }
    }

    private async Task<bool> PrepareReplacementAsync()
    {
        if (!dirty) return true;
        return dialogs.ConfirmUnsavedChanges() switch
        {
            UnsavedProjectChoice.Save => await SaveAsync(),
            UnsavedProjectChoice.Discard => true,
            _ => false
        };
    }

    private async Task<bool> SaveCoreAsync(bool choosePath)
    {
        if (project is null) return false;
        FloorPlanValidation.Validate(project);
        var path = choosePath || projectPath is null ? dialogs.ChooseSavePath(projectPath) : projectPath;
        if (path is null) return false;
        await store.SaveAsync(project, path, CancellationToken.None);
        projectPath = Path.GetFullPath(path); savedProject = project;
        dirty = false;
        Status = "Projeto salvo com a foto, as marcações e os vínculos das coletas.";
        Refresh();
        return true;
    }

    private void OnSessionSaved(ProbeSession session, string path)
    {
        if (placement is not { } captured || project?.Id != captured.ProjectId) return;
        try
        {
            if (project.Measurements.Any(m => m.SessionId == session.SessionId)) return;
            _ = SessionAnalyzer.Analyze(session);
            var history = new SignalHistoryViewModel();
            history.Load(session);
            var values = history.Points.Where(p => p.RssiDbm.HasValue).Select(p => (double)p.RssiDbm!.Value).ToArray();
            var measurement = new PlacedMeasurement(session.SessionId, captured.PointId, captured.PointName,
                captured.PointPosition, captured.RouterPosition, Path.GetFullPath(path), session.CompletedAt.Utc, session.Cancelled,
                values.Length, values.Length == 0 ? null : values.Min(), values.Length == 0 ? null : values.Average(), values.Length == 0 ? null : values.Max());
            project = project with { Measurements = [.. project.Measurements, measurement] };
            placement = null;
            MarkDirty(); Refresh();
            Status = "Coleta salva e vinculada ao ponto. Salvando o projeto…";
        }
        catch (Exception ex)
        {
            // O JSON já está salvo. Uma falha de anotação nunca transforma isso em falha da aquisição.
            ShowError(ex);
        }
    }

    private PlanPointFeedback WithLocalSurvey(PlanPointFeedback point)
    {
        if (surveys.TryGetValue(point.PointId, out var survey)) return SurveyFeedback(point, survey);
        return point.HasMeasurement ? point with { Origin = "Histórico" } : point;
    }

    private void OnProbeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Probe.ConnectedNetworkName)) return;
        if (!ReferenceEquals(observedSignal, Probe.Signal))
        {
            observedSignal.PropertyChanged -= OnSignalChanged;
            observedSignal = Probe.Signal;
            observedSignal.PropertyChanged += OnSignalChanged;
        }
        if (!Probe.HasPendingSave && !Probe.HasResult && !Probe.IsBusy) placement = null;
        Refresh();
    }

    private void OnSignalChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SignalHistoryViewModel.CurrentRssiDbm) or nameof(SignalHistoryViewModel.IsCollecting))
        {
            Notify(nameof(CollectionPointId)); Notify(nameof(LiveRssiDbm)); Notify(nameof(LegendCaption)); Notify(nameof(MapPoints));
        }
    }

    private void ReplaceProject(FloorPlanProject? value, bool changed)
    {
        Walk.Reset();
        reference.Clear(); surveys.Clear(); feedbackProject = null; pointFeedback = [];
        project = value; selectedPoint = value?.Points.FirstOrDefault(); dirty = changed;
        PointSearch = ""; PointFilterIndex = 0;
        placement = null; movingPoint = false;
        SetMode(FloorPlanPlacementMode.Select);
        Notify(nameof(ImageBytes)); Notify(nameof(ProjectName));
        Refresh();
    }

    private void SetMode(FloorPlanPlacementMode value)
    {
        placementMode = value;
        if (value != FloorPlanPlacementMode.Point) addingContinuous = false;
        Notify(nameof(PlacementMode)); Notify(nameof(PlacementHint)); Notify(nameof(SurveyHint));
        SurveyCommand.NotifyCanExecuteChanged();
        MoveEarlierCommand.NotifyCanExecuteChanged(); MoveLaterCommand.NotifyCanExecuteChanged();
        Notify(nameof(IsPlacing)); CancelPlacementCommand?.NotifyCanExecuteChanged();
    }

    private void MarkDirty() { dirty = true; Notify(nameof(IsDirty)); Notify(nameof(SaveState)); }

    private async Task RunAsync(Func<Task> action)
    {
        busy = true; Error = ""; Refresh();
        try { await action(); }
        catch (Exception ex) { ShowError(ex); }
        finally { busy = false; Refresh(); }
    }

    private void ShowError(Exception ex)
    {
        Error = ex switch
        {
            InvalidDataException or ArgumentException => ex.Message,
            UnauthorizedAccessException => "Acesso negado. Escolha um arquivo ou pasta local com permissão.",
            IOException => "Não foi possível ler ou salvar o projeto. Os dados em memória foram preservados; tente Salvar como… em outra pasta.",
            _ => "Não foi possível concluir a operação da planta. Os dados anteriores foram preservados."
        };
    }

    private void Refresh()
    {
        RefreshSurvey();
        foreach (var property in new[] { nameof(HasProject), nameof(IsDirty), nameof(RequiresCloseReview), nameof(CanEdit), nameof(CanEditProject), nameof(CanMovePoint), nameof(CanMeasure),
            nameof(SaveState), nameof(ProjectFileLabel), nameof(ImageDescription), nameof(Router), nameof(RouterStatus), nameof(Points), nameof(PointFeedback),
            nameof(SelectedPoint), nameof(SelectedPointId), nameof(SelectedPointName), nameof(HasSelectedPoint), nameof(SelectedMeasurements),
            nameof(SelectedMeasurementSummary), nameof(HasSelectedMeasurements), nameof(MeasurementHint), nameof(LatestRssi), nameof(LatestRssiHint),
            nameof(SelectedPointFeedback), nameof(SelectedPointTitle), nameof(SelectedPointResult), nameof(VisiblePointFeedback), nameof(PointListSummary),
            nameof(HasNoVisiblePoints), nameof(EmptyPointListHint), nameof(VisualSummary), nameof(MapPoints), nameof(CollectionPointId), nameof(LiveRssiDbm), nameof(LegendCaption) }) Notify(property);
        foreach (var command in new[] { ImportCommand, OpenCommand, SaveCommand, SaveAsCommand, MarkRouterCommand,
            AddPointCommand, AddRouteCommand, MoveEarlierCommand, MoveLaterCommand, MovePointCommand, CancelPlacementCommand, MeasureCommand, RetrySessionSaveCommand, NextUnmeasuredCommand }) command?.NotifyCanExecuteChanged();
    }

    private sealed record PlanPlacement(Guid ProjectId, Guid PointId, string PointName, PlanPosition PointPosition, PlanPosition RouterPosition);
}
