using SinalMap.Domain;
using SinalMap.Presentation;

namespace SinalMap.Tests;

public sealed class FloorPlanCameraTests
{
    [Fact]
    public void Zoom_around_a_point_keeps_its_image_coordinates_under_the_pointer()
    {
        var fitted = FloorPlanViewport.Fit(800, 600, 1600, 800);
        var camera = FloorPlanCamera.Overview.ZoomAt(fitted, 2, 450, 320);
        var before = fitted.ToNormalized(450, 320)!;
        var after = camera.Apply(fitted).ToNormalized(450, 320)!;
        Assert.Equal(before.X, after.X, 10);
        Assert.Equal(before.Y, after.Y, 10);
        var marked = new PlanPosition(.37, .62);
        var display = camera.Apply(fitted).ToDisplay(marked)!.Value;
        var restored = camera.Apply(fitted).ToNormalized(display.X, display.Y)!;
        Assert.Equal(marked.X, restored.X, 10);
        Assert.Equal(marked.Y, restored.Y, 10);
    }

    [Fact]
    public void Pan_is_bounded_and_zooming_back_out_restores_the_full_image()
    {
        var fitted = FloorPlanViewport.Fit(800, 600, 1200, 800);
        var camera = FloorPlanCamera.Overview.ZoomAt(fitted, 3, 400, 300).Pan(fitted, -1e6, 1e6);
        var view = camera.Apply(fitted);
        Assert.True(view.Left <= fitted.Left);
        Assert.True(view.Top <= fitted.Top);
        Assert.True(view.Left + view.Width >= fitted.Left + fitted.Width - 1e-9);
        Assert.True(view.Top + view.Height >= fitted.Top + fitted.Height - 1e-9);
        Assert.Equal(FloorPlanCamera.Overview, camera.ZoomAt(fitted, .01, 10, 10));
        Assert.Equal(FloorPlanCamera.Overview, FloorPlanCamera.Overview.Pan(fitted, 500, -500));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(.5, .5)]
    public void Locate_keeps_edge_points_on_the_visible_image(double x, double y)
    {
        var fitted = FloorPlanViewport.Fit(800, 600, 800, 1200);
        var camera = FloorPlanCamera.Overview.Focus(new(x, y));
        var display = camera.Apply(fitted).ToDisplay(new(x, y))!.Value;
        Assert.InRange(display.X, fitted.Left, fitted.Left + fitted.Width);
        Assert.InRange(display.Y, fitted.Top, fitted.Top + fitted.Height);
    }

    [Fact]
    public void Invalid_inputs_cannot_corrupt_the_camera_or_create_measurement_coordinates()
    {
        var fitted = FloorPlanViewport.Fit(800, 600, 1000, 600);
        var camera = FloorPlanCamera.Overview;
        Assert.Equal(camera, camera.ZoomAt(fitted, double.NaN, 50, 50));
        Assert.Equal(camera, camera.Pan(fitted, double.PositiveInfinity, 0));
        Assert.Equal(camera, camera.Focus(new(double.NaN, .5)));
        Assert.False(camera.Apply(default).IsValid);
        Assert.Equal(6, camera.ZoomAt(fitted, 500, 400, 300).Zoom);
        Assert.Null(camera.Apply(fitted).ToNormalized(-1, -1));
    }
}
