using System.Globalization;
using GeographicLib;
using GeographicLib.SphericalHarmonics;

namespace Calculation;

public enum MagneticZone { Normal, Weak, Blackout }
public sealed record MagneticField(double DeclinationDegrees, double HorizontalNanotesla, double TotalNanotesla, MagneticZone Zone)
{
    public bool? MatchesStrength(double? measuredMicrotesla)
    {
        if (measuredMicrotesla is not (> 0 and < double.PositiveInfinity))
        {
            return null;
        }

        var expectedMicrotesla = TotalNanotesla / 1_000;
        return Math.Abs(measuredMicrotesla.Value - expectedMicrotesla) <= Math.Max(12, expectedMicrotesla / 3);
    }
}

public static class Wmm2025
{
    private const int Degree = 12;
    private const double ReferenceRadiusMeters = 6_371_200;
    private static readonly SphericalHarmonic1 Potential = LoadCoefficients();

    public static MagneticField? Evaluate(double latitude, double longitude, double altitudeMeters, DateTimeOffset date)
    {
        var utc = date.UtcDateTime;
        if (utc.Year is < 2025 or >= 2030 || !QiblahBearing.ValidCoordinates(latitude, longitude)
            || !(altitudeMeters is >= -1000 and <= 850_000))
            return null;

        var start = new DateTime(utc.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var yearsSinceEpoch = utc.Year - 2025 + (utc - start) / (start.AddYears(1) - start);
        Span<double> rotation = stackalloc double[9];
        var (x, y, z) = Geocentric.WGS84.Forward(latitude, longitude, altitudeMeters, rotation);
        Potential.Evaluate(yearsSinceEpoch, x, y, z, out var gx, out var gy, out var gz);

        // B = -grad(V). Rotate the Earth-centered gradient back into local east/north/up.
        double east = -ReferenceRadiusMeters * (rotation[0] * gx + rotation[3] * gy + rotation[6] * gz);
        double north = -ReferenceRadiusMeters * (rotation[1] * gx + rotation[4] * gy + rotation[7] * gz);
        double up = -ReferenceRadiusMeters * (rotation[2] * gx + rotation[5] * gy + rotation[8] * gz);
        var horizontal = double.Hypot(east, north);
        var zone = horizontal < 2000 ? MagneticZone.Blackout : horizontal < 6000 ? MagneticZone.Weak : MagneticZone.Normal;
        return new(Math.Atan2(east, north) * 180 / Math.PI, horizontal, double.Hypot(horizontal, up), zone);
    }

    private static SphericalHarmonic1 LoadCoefficients()
    {
        // NOAA/NCEI and BGS WMM-2025, official CIRES distribution (wmm-calculator 1.4.4).
        // https://github.com/CIRES-Geomagnetism/wmm/blob/main/wmm/coefs/WMM.COF
        // Rows are degree, order, g, h, dg/dt, dh/dt. GeographicLib stores coefficients
        // by column, omitting the identically zero order-0 column for sine terms.
        var cosine = new double[(Degree + 1) * (Degree + 2) / 2];
        var sine = new double[Degree * (Degree + 1) / 2];
        var cosineRate = new double[cosine.Length];
        var sineRate = new double[sine.Length];
        using var stream = typeof(Wmm2025).Assembly.GetManifestResourceStream("Calculation.WMM2025.COF")!;
        using var reader = new StreamReader(stream);
        reader.ReadLine();
        while (reader.ReadLine() is { } line && !line.StartsWith("9999", StringComparison.Ordinal))
        {
            var columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var n = int.Parse(columns[0], CultureInfo.InvariantCulture);
            var m = int.Parse(columns[1], CultureInfo.InvariantCulture);
            var index = m * Degree - m * (m - 1) / 2 + n;
            cosine[index] = double.Parse(columns[2], CultureInfo.InvariantCulture);
            cosineRate[index] = double.Parse(columns[4], CultureInfo.InvariantCulture);
            if (m == 0) continue;
            var sineIndex = index - (Degree + 1);
            sine[sineIndex] = double.Parse(columns[3], CultureInfo.InvariantCulture);
            sineRate[sineIndex] = double.Parse(columns[5], CultureInfo.InvariantCulture);
        }
        return new(cosine, sine, Degree, cosineRate, sineRate, Degree, ReferenceRadiusMeters, Normalization.Schmidt);
    }
}
