using SinalMap.Domain;

namespace SinalMap.Presentation;

public sealed record SurveyMapLegend(SignalVisualBand Color, string Text);

public sealed partial class FloorPlanViewModel
{
    private const int SignalMap = 0;
    private const int GoalMap = 1;
    private const int DifferenceMap = 2;

    private static readonly SurveyMapLegend[] signalLegend =
    [
        new(SignalVisualBand.Strong, "≥ −50"),
        new(SignalVisualBand.Good, "−60 a < −50"),
        new(SignalVisualBand.Moderate, "−70 a < −60"),
        new(SignalVisualBand.Weak, "−80 a < −70"),
        new(SignalVisualBand.VeryWeak, "< −80"),
        new(SignalVisualBand.Unavailable, "Sem valor atual")
    ];
    private static readonly SurveyMapLegend[] goalLegend =
    [
        new(SignalVisualBand.Strong, "Na meta"),
        new(SignalVisualBand.Weak, "Abaixo da meta"),
        new(SignalVisualBand.Unavailable, "Sem medição local atual")
    ];
    private static readonly SurveyMapLegend[] differenceLegend =
    [
        new(SignalVisualBand.Strong, "Aumento"),
        new(SignalVisualBand.Moderate, "Mesmo valor"),
        new(SignalVisualBand.Weak, "Queda"),
        new(SignalVisualBand.Unavailable, "Sem par comparável")
    ];

    private bool filterMap;
    private IReadOnlyList<PlanPointFeedback>? projectedVisibleSource;
    private Guid? projectedActivePoint;
    private IReadOnlyList<FloorPlanPoint> projectedVisiblePoints = [];
    private int mapModeIndex;

    public bool FilterMap
    {
        get => filterMap;
        set
        {
            if (Set(ref filterMap, value)) Notify(nameof(MapPoints));
        }
    }

    public IReadOnlyList<FloorPlanPoint> MapPoints
    {
        get
        {
            if (!FilterMap) return Points;
            var visible = VisiblePointFeedback;
            var active = CollectionPointId;
            if (!ReferenceEquals(visible, projectedVisibleSource) || projectedActivePoint != active)
            {
                projectedVisibleSource = visible;
                projectedActivePoint = active;
                var ids = visible.Select(p => p.PointId).ToHashSet();
                if (active is { } id) ids.Add(id);
                projectedVisiblePoints = Points.Where(p => ids.Contains(p.Id)).ToArray();
            }
            return projectedVisiblePoints;
        }
    }
    private IReadOnlyList<PlanPointFeedback>? mapSource;
    private IReadOnlyList<PlanPointFeedback> mapPoints = [];

    public int MapModeIndex
    {
        get => mapModeIndex;
        set
        {
            if (value is < SignalMap or > DifferenceMap || value == DifferenceMap && !HasSurveyReference ||
                !Set(ref mapModeIndex, value)) return;
            InvalidateMapProjection();
        }
    }

    public IReadOnlyList<SurveyMapLegend> MapLegend => MapModeIndex switch
    {
        GoalMap => goalLegend,
        DifferenceMap => differenceLegend,
        _ => signalLegend
    };

    public IReadOnlyList<PlanPointFeedback> MapPointFeedback
    {
        get
        {
            var source = PointFeedback;
            if (MapModeIndex == SignalMap) return source;
            if (!ReferenceEquals(source, mapSource))
            {
                mapPoints = source.Select(ProjectMapPoint).ToArray();
                mapSource = source;
            }
            return mapPoints;
        }
    }

    private void InvalidateMapProjection()
    {
        mapSource = null;
        Notify(nameof(MapPointFeedback));
        Notify(nameof(MapLegend));
        Notify(nameof(LegendCaption));
    }

    private PlanPointFeedback ProjectMapPoint(PlanPointFeedback point)
    {
        if (MapModeIndex == GoalMap && !NeedsVisit(point))
        {
            var meetsGoal = surveys[point.PointId].Mean >= SurveyGoal;
            return point with
            {
                Band = meetsGoal ? SignalVisualBand.Strong : SignalVisualBand.Weak,
                MapLabel = meetsGoal ? $"✓ {point.ValueLabel}" : $"↓ {point.ValueLabel}"
            };
        }

        var comparison = MapModeIndex == DifferenceMap ? CreateReviewRow(point) : null;
        if (comparison?.DifferenceDb is { } difference)
        {
            var band = difference switch
            {
                > 0 => SignalVisualBand.Strong,
                < 0 => SignalVisualBand.Weak,
                _ => SignalVisualBand.Moderate
            };
            return point with { Band = band, MapLabel = FormatSurveyDifference(difference) };
        }

        var reason = comparison is { ReferenceDbm: null, CurrentDbm: not null } ? "Sem referência" :
            comparison?.Status ?? (HasSurvey(point) ? "A revisitar" : "Sem medição local atual");
        return point with { Band = SignalVisualBand.Unavailable, MapLabel = reason, Detail = $"{reason}\n{point.Detail}" };
    }
}
