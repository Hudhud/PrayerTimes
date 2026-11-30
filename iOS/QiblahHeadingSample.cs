using Calculation;

namespace SalahTimes.iOS;

internal sealed record QiblahHeadingSample(double Degrees, DateTimeOffset Timestamp, bool IsReliable,
    bool HasMagneticInterference = false)
{
    private const double MaximumHeadingError = 15;

    internal static QiblahHeadingSample From(double trueHeading, double magneticHeading, double accuracy,
        DateTimeOffset timestamp, MagneticField? field, double? fieldMicrotesla = null)
    {
        if (accuracy is >= 0 and <= MaximumHeadingError)
        {
            if (trueHeading is >= 0 and < 360)
            {
                return new(trueHeading, timestamp, true);
            }
            if (magneticHeading is >= 0 and < 360 && field is { Zone: MagneticZone.Normal })
            {
                return new(QiblahBearing.TrueHeading(magneticHeading, field.DeclinationDegrees), timestamp, true);
            }
        }
        return new(0, timestamp, false, HasMagneticInterference: field?.MatchesStrength(fieldMicrotesla) == false);
    }
}
