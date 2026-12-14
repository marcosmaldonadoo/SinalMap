using SinalMap.Domain;
using SinalMap.Presentation;

namespace SinalMap.Tests;

public sealed class FloorPlanOrientationTests
{
    [Fact]
    public void Quarter_turns_keep_selection_and_saved_positions_inverse_to_each_other()
    {
        var orientation = default(FloorPlanOrientation);
        var original = new PlanPosition(.25, .125);
        PlanPosition[] expected = [new(.875, .25), new(.75, .875), new(.125, .75), original];

        foreach (var position in expected)
        {
            orientation = orientation.RotateRight();
            Assert.Equal(position, orientation.ToView(original));
            Assert.Equal(original, orientation.ToImage(position));
        }

        Assert.Equal(0, orientation.QuarterTurns);
    }
}
