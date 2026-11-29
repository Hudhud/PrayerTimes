namespace SalahTimes.iOS;

internal enum LocationFixQuality { Invalid, Approximate, Precise }

internal static class LocationFix
{
    internal static LocationFixQuality Classify(double ageSeconds, double accuracyMetres, bool precisePermission)
    {
        if (!(ageSeconds is >= 0 and <= 60) || !double.IsFinite(accuracyMetres) || accuracyMetres <= 0)
        {
            return LocationFixQuality.Invalid;
        }
        return precisePermission && accuracyMetres <= 1_000 ? LocationFixQuality.Precise : LocationFixQuality.Approximate;
    }
}
