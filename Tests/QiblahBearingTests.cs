using Calculation;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class QiblahBearingTests
{
    // Initial WGS84 azimuths from PROJ's independent geodesic implementation.
    [Theory]
    [InlineData(55.6759142, 12.5691285, 138.141306)]
    [InlineData(40.7128, -74.0060, 58.396044)]
    [InlineData(-33.9249, 18.4241, 23.467235)]
    [InlineData(-6.2088, 106.8456, 295.024673)]
    [InlineData(-15.0, 179.99, 285.701121)]
    public void CityBearingIsClockwiseFromTrueNorth(double latitude, double longitude, double expected)
    {
        var result = QiblahBearing.Calculate(latitude, longitude, 100);
        Assert.Equal(QiblahBearingStatus.Valid, result.Status);
        Assert.True(result.Degrees is >= 0 and < 360);
        Assert.InRange(Math.Abs(Math.IEEERemainder(result.Degrees!.Value - expected, 360)), 0, 0.01);
    }

    [Theory]
    [InlineData(double.NaN, 10, 0, QiblahBearingStatus.Invalid)]
    [InlineData(-45, double.NegativeInfinity, 0, QiblahBearingStatus.Invalid)]
    [InlineData(-91, 81, 0, QiblahBearingStatus.Invalid)]
    [InlineData(1, 181, 0, QiblahBearingStatus.Invalid)]
    [InlineData(1, 18, -1, QiblahBearingStatus.Invalid)]
    [InlineData(1, 18, double.NaN, QiblahBearingStatus.Invalid)]
    [InlineData(90, 18, 0, QiblahBearingStatus.Pole)]
    [InlineData(-90, -30, 0, QiblahBearingStatus.Pole)]
    [InlineData(21.42250, 39.82618, 0, QiblahBearingStatus.AtKaaba)]
    [InlineData(21.42260, 39.82618, 75, QiblahBearingStatus.AtKaaba)]
    [InlineData(-21.42250, -140.17382, 0, QiblahBearingStatus.Ambiguous)]
    [InlineData(-21.42250, -140.07382, 0, QiblahBearingStatus.Ambiguous)]
    public void UndefinedDirectionsGiveAnExplicitReason(double latitude, double longitude, double radius, QiblahBearingStatus status)
    {
        var result = QiblahBearing.Calculate(latitude, longitude, radius);
        Assert.Equal(status, result.Status);
        Assert.Null(result.Degrees);
    }

    [Theory]
    [InlineData(21.424, 39.82618, 50)] // fix excludes Kaaba but its bearing varies by more than 5 degrees
    [InlineData(-21.42254, -140.07382, 30)] // fix crosses the WGS84 cut locus
    [InlineData(89.999, 4, 30)] // bearing relative to true north depends strongly on longitude
    public void PositionUncertaintySuppressesAlignment(double latitude, double longitude, double radius)
    {
        var result = QiblahBearing.Calculate(latitude, longitude, radius);
        Assert.Equal(QiblahBearingStatus.Uncertain, result.Status);
        Assert.NotNull(result.Degrees);
    }

    [Theory]
    [InlineData(60, 100, true)]
    [InlineData(61, 10, false)]
    [InlineData(-1, 10, false)]
    [InlineData(1, 101, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, double.NaN, false)]
    public void LiveFixNeedsFreshTimeAndReportedPrecision(double seconds, double accuracy, bool expected)
    {
        var now = DateTimeOffset.UnixEpoch;
        Assert.Equal(expected, QiblahBearing.IsLiveFix(now.AddSeconds(-seconds), accuracy, now));
    }

    [Theory]
    [InlineData(355, 10, 5)]
    [InlineData(5, -10, 355)]
    public void EastPositiveDeclinationConvertsMagneticNorth(double magnetic, double declination, double expected) =>
        Assert.Equal(expected, QiblahBearing.TrueHeading(magnetic, declination));
}
