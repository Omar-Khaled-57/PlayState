namespace PlayState.Core.Models;

/// <summary>
/// A persisted graph position in canvas coordinates. Kept deliberately
/// WPF-free so the Core project can own the saved workspace shape.
/// </summary>
public sealed class StatePosition
{
    public double X { get; set; }
    public double Y { get; set; }

    /// <summary>
    /// Mirrors a manual position when the graph switches between top-to-bottom
    /// and left-to-right. Layer offsets and layer depth exchange axes, so the
    /// drag offset should follow the state into the new orientation instead of
    /// staying stranded at its old canvas coordinates.
    /// </summary>
    public void Transpose(double originX, double originY)
    {
        var x = X;
        var y = Y;
        X = Math.Round(originX + (y - originY), 1);
        Y = Math.Round(originY + (x - originX), 1);
    }
}
