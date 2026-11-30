namespace Calculation;

public readonly record struct QiblahDialPosition(double? MarkerAngle, double? NorthAngle, bool IsLive, bool IsAligned,
    QiblahLevel? Level = null)
{
    public static QiblahDialPosition From(double? bearing, QiblahGuidance? guidance, bool reduceMotion, QiblahLevel? level = null)
    {
        if (bearing is not { } target || guidance is not { Status: QiblahHeadingStatus.Live or QiblahHeadingStatus.Aligned } live)
        {
            return new(bearing, 0, IsLive: false, IsAligned: false,
                Level: bearing is not null && level is { IsFlat: false } ? level : null);
        }

        // Zero degrees is the top of the phone. In reduced motion, only the marker follows the heading.
        return new(live.TurnDegrees, reduceMotion ? null : live.TurnDegrees - target,
            IsLive: true, IsAligned: live.Status == QiblahHeadingStatus.Aligned);
    }
}
