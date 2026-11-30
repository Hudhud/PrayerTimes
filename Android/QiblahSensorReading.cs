using Calculation;

namespace SalahTimes.AndroidApp;

internal readonly record struct QiblahSensorReading(
    double MagneticHeading, QiblahLevel? Level, bool IsReliable, double? FieldMicrotesla, long Timestamp,
    bool FromRotationVector)
{
    internal const long MaximumAge = 1_000_000_000;

    internal bool IsCurrent(long timestamp) => timestamp - Timestamp is >= 0 and <= MaximumAge;

    internal static QiblahSensorReading? Select(QiblahSensorReading? rotation, QiblahSensorReading? magnetic, long timestamp)
    {
        var currentRotation = rotation is { } primary && primary.IsCurrent(timestamp) ? rotation : null;
        var currentMagnetic = magnetic is { } fallback && fallback.IsCurrent(timestamp) ? magnetic : null;
        if (currentRotation is { IsReliable: true })
        {
            return currentRotation;
        }
        return currentMagnetic is { IsReliable: true } ? currentMagnetic : currentRotation ?? currentMagnetic;
    }
}
