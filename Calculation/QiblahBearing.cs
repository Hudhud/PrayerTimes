using GeographicLib;

namespace Calculation;

public enum QiblahBearingStatus { Invalid, Valid, AtKaaba, Pole, Ambiguous, Uncertain }
public readonly record struct QiblahDirection(QiblahBearingStatus Status, double? Degrees, double? DistanceMeters);

public static class QiblahBearing
{
    public const double CatalogUncertaintyMeters = 10_000;

    // Kaaba building point, DAI gazetteer record 1008211, rounded to five decimal places.
    private const double KaabaLatitude = 21.42250;
    private const double KaabaLongitude = 39.82618;

    public static QiblahDirection Calculate(double latitude, double longitude, double horizontalErrorMeters = 0)
    {
        if (!ValidCoordinates(latitude, longitude) || !double.IsFinite(horizontalErrorMeters) || horizontalErrorMeters < 0)
            return new(QiblahBearingStatus.Invalid, null, null);
        if (Math.Abs(latitude) == 90)
            return new(QiblahBearingStatus.Pole, null, null);

        var arc = Geodesic.WGS84.Inverse(latitude, longitude, KaabaLatitude, KaabaLongitude,
            out var distance, out var initialAzimuth, out var finalAzimuth);
        if (distance <= horizontalErrorMeters)
            return new(QiblahBearingStatus.AtKaaba, null, distance);

        // On an oblate ellipsoid, there are two equal shortest paths when opposite
        // latitudes give distinct endpoint azimuths (including the exact antipode).
        if (latitude == -KaabaLatitude && Math.Abs(SignedTurn(initialAzimuth, finalAzimuth)) > 1e-8)
            return new(QiblahBearingStatus.Ambiguous, null, distance);

        var status = QiblahBearingStatus.Valid;
        // Near the target, its cut locus, or a pole the reported error disk may
        // span widely separated initial azimuths. Sample on the ellipsoid itself.
        var radius = horizontalErrorMeters;
        var polarDistanceEstimate = (90 - Math.Abs(latitude)) * 100_000;
        if (radius > 0 && (distance < 20 * radius || arc > 175 || polarDistanceEstimate < 20 * radius))
        {
            for (var azimuth = 0; azimuth < 360; azimuth += 45)
            {
                Geodesic.WGS84.Direct(latitude, longitude, azimuth, radius, out var edgeLat, out var edgeLon);
                Geodesic.WGS84.Inverse(edgeLat, edgeLon, KaabaLatitude, KaabaLongitude, out var edgeAzimuth, out _);
                if (Math.Abs(SignedTurn(initialAzimuth, edgeAzimuth)) > 5)
                {
                    status = QiblahBearingStatus.Uncertain;
                    break;
                }
            }
        }
        return new(status, Normalize(initialAzimuth), distance);
    }

    internal static bool ValidCoordinates(double latitude, double longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;

    public static bool IsLiveFix(DateTimeOffset timestamp, double horizontalErrorMeters, DateTimeOffset now) =>
        horizontalErrorMeters is > 0 and <= 100 && timestamp <= now && now - timestamp <= TimeSpan.FromSeconds(60);

    public static double TrueHeading(double magneticDegrees, double declinationDegrees) =>
        Normalize(magneticDegrees + declinationDegrees);

    public static double SignedTurn(double fromDegrees, double toDegrees) => Math.IEEERemainder(toDegrees - fromDegrees, 360);

    internal static double Normalize(double degrees) => (degrees % 360 + 360) % 360;
}
