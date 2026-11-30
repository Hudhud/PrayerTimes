namespace Calculation;

public readonly record struct QiblahLevel(double OffsetX, double OffsetY, double ScreenUp)
{
    private const double FlatSlope = 0.5; // sin(30°), the limit for live compass guidance.

    public bool IsFlat => ScreenUp >= Math.Cos(Math.PI / 6);
    public bool IsFaceUp => ScreenUp >= 0;

    public static QiblahLevel? FromUpVector(double right, double top, double screenNormal)
    {
        var horizontal = double.Hypot(right, top);
        var length = double.Hypot(horizontal, screenNormal);
        if (!(length is > 0 and < double.PositiveInfinity))
        {
            return null;
        }

        var screenUp = screenNormal / length;
        var slope = horizontal / length;
        if (screenUp < 0 || slope <= FlatSlope)
        {
            return new(0, 0, screenUp);
        }

        // The bubble reaches the center at the angle where live guidance can resume.
        var travel = (slope - FlatSlope) / (1 - FlatSlope);
        return new(right / horizontal * travel, -top / horizontal * travel, screenUp);
    }
}
