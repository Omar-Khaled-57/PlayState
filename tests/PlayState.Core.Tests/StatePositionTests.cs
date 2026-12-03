using PlayState.Core.Models;

namespace PlayState.Core.Tests;

public class StatePositionTests
{
    [Fact]
    public void Transpose_mirrors_manual_position_between_orientations()
    {
        var position = new StatePosition { X = -35, Y = 610 };

        position.Transpose(70, 70);

        Assert.Equal(610, position.X);
        Assert.Equal(-35, position.Y);

        position.Transpose(70, 70);

        Assert.Equal(-35, position.X);
        Assert.Equal(610, position.Y);
    }
}
