using SinalMap.Domain;

namespace SinalMap.Presentation;

/// <summary>Enquadramento temporário da planta; não altera as coordenadas salvas dos pontos.</summary>
public readonly record struct FloorPlanCamera(double Zoom, double CenterX, double CenterY)
{
    public static FloorPlanCamera Overview => new(1, .5, .5);

    public FloorPlanViewport Apply(FloorPlanViewport fitted) => !fitted.IsValid ? default : new(
        fitted.Left + fitted.Width / 2 - CenterX * fitted.Width * Zoom,
        fitted.Top + fitted.Height / 2 - CenterY * fitted.Height * Zoom,
        fitted.Width * Zoom, fitted.Height * Zoom);

    public FloorPlanCamera ZoomAt(FloorPlanViewport fitted, double factor, double x, double y)
    {
        if (!fitted.IsValid || !double.IsFinite(factor) || factor <= 0 || !double.IsFinite(x) || !double.IsFinite(y)) return this;
        var nextZoom = Math.Clamp(Zoom * factor, 1, 6);
        var current = Apply(fitted);
        var anchorX = (x - current.Left) / current.Width;
        var anchorY = (y - current.Top) / current.Height;
        return Clamp(nextZoom,
            anchorX - (x - fitted.Left - fitted.Width / 2) / (fitted.Width * nextZoom),
            anchorY - (y - fitted.Top - fitted.Height / 2) / (fitted.Height * nextZoom));
    }

    public FloorPlanCamera Pan(FloorPlanViewport fitted, double dx, double dy) =>
        !fitted.IsValid || !double.IsFinite(dx) || !double.IsFinite(dy) ? this :
        Clamp(Zoom, CenterX - dx / (fitted.Width * Zoom), CenterY - dy / (fitted.Height * Zoom));

    public FloorPlanCamera Focus(PlanPosition position) => !FloorPlanViewport.IsNormalized(position) ? this :
        Clamp(Math.Max(Zoom, 2), position.X, position.Y);

    private static FloorPlanCamera Clamp(double zoom, double x, double y)
    {
        var margin = .5 / zoom;
        return new(zoom, Math.Clamp(x, margin, 1 - margin), Math.Clamp(y, margin, 1 - margin));
    }
}
