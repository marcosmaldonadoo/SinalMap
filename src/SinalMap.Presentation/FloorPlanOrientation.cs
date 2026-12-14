using SinalMap.Domain;

namespace SinalMap.Presentation;

/// <summary>Converte entre a imagem original e sua visualização em quartos de volta.</summary>
public readonly record struct FloorPlanOrientation
{
    private FloorPlanOrientation(int turns) => QuarterTurns = turns;

    public int QuarterTurns { get; }
    public FloorPlanOrientation RotateRight() => new((QuarterTurns + 1) % 4);
    public PlanPosition ToView(PlanPosition position) => Rotate(position, QuarterTurns);
    public PlanPosition ToImage(PlanPosition position) => Rotate(position, (4 - QuarterTurns) % 4);

    private static PlanPosition Rotate(PlanPosition position, int turns) => turns switch
    {
        1 => new(1 - position.Y, position.X),
        2 => new(1 - position.X, 1 - position.Y),
        3 => new(position.Y, 1 - position.X),
        _ => position
    };
}
