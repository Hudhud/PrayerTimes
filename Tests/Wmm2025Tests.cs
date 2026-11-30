using Calculation;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class Wmm2025Tests
{
    // NOAA WMM2025_TEST_VALUES.txt, geodetic altitude in km, H and F in nanotesla.
    // https://www.ncei.noaa.gov/products/world-magnetic-model
    [Theory]
    [InlineData(2025, 0, 28, 89, -121, -99.77, 1504.298146, 56214.419888, MagneticZone.Blackout)]
    [InlineData(2025, 0, 48, 80, -96, -29.91, 2164.285547, 55665.134163, MagneticZone.Weak)]
    [InlineData(2025, 0, 18, 0, 21, 1.29, 29282.246275, 32594.761714, MagneticZone.Normal)]
    [InlineData(2028, 0.5, 68, -58, 156, 41.57, 9282.943032, 62952.605366, MagneticZone.Normal)]
    public void MatchesPublishedReferenceFields(int year, double yearFraction, double heightKm, double latitude,
        double longitude, double declination, double horizontal, double total, MagneticZone expectedZone)
    {
        var start = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var date = start + (start.AddYears(1) - start) * yearFraction;
        var field = Wmm2025.Evaluate(latitude, longitude, heightKm * 1000, date);
        Assert.NotNull(field);
        Assert.InRange(Math.Abs(field.DeclinationDegrees - declination), 0, 0.006);
        Assert.InRange(Math.Abs(field.HorizontalNanotesla - horizontal), 0, 0.1);
        Assert.InRange(Math.Abs(field.TotalNanotesla - total), 0, 0.1);
        Assert.Equal(expectedZone, field.Zone);
    }

    [Theory]
    [InlineData(2024, 0, 10, 10)]
    [InlineData(2030, 0, 10, 10)]
    [InlineData(2028, -1001, 10, 10)]
    [InlineData(2028, 850001, 10, 10)]
    [InlineData(2028, double.NaN, 10, 10)]
    [InlineData(2028, 0, 91, 10)]
    [InlineData(2028, 0, 10, double.NaN)]
    public void OutsideModelValidityDisablesMagneticConversion(int year, double altitude, double latitude, double longitude) =>
        Assert.Null(Wmm2025.Evaluate(latitude, longitude, altitude, new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero)));
}
