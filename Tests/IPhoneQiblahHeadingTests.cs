using Calculation;
using SalahTimes.iOS;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class IPhoneQiblahHeadingTests
{
    private static readonly DateTimeOffset Timestamp = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly MagneticField LocalField = new(6, 18_000, 50_000, MagneticZone.Normal);

    [Fact]
    public void CorrectsMagneticHeadingWhenTrueHeadingIsUnavailable()
    {
        var sample = QiblahHeadingSample.From(-1, 357, 12, Timestamp, LocalField);

        Assert.Equal(new QiblahHeadingSample(3, Timestamp, true), sample);
    }

    [Fact]
    public void PrefersReliableTrueHeadingEvenWithoutALocalFieldModel()
    {
        Assert.Equal(new QiblahHeadingSample(35, Timestamp, true),
            QiblahHeadingSample.From(35, 40, 15, Timestamp, null));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(16)]
    [InlineData(double.NaN)]
    public void RejectsMagneticFallbackWhenSensorAccuracyIsTooLow(double accuracy)
    {
        Assert.False(QiblahHeadingSample.From(-1, 45, accuracy, Timestamp, LocalField).IsReliable);
    }

    [Theory]
    [InlineData(80d, true)]
    [InlineData(20d, true)]
    [InlineData(50d, false)]
    [InlineData(66d, false)]
    [InlineData(0d, false)]
    [InlineData(double.NaN, false)]
    [InlineData(null, false)]
    public void SeparatesPossibleInterferenceFromOtherUnreliableHeadings(double? fieldMicrotesla, bool interference)
    {
        var sample = QiblahHeadingSample.From(35, 40, -1, Timestamp, LocalField, fieldMicrotesla);

        Assert.False(sample.IsReliable);
        Assert.Equal(interference, sample.HasMagneticInterference);
    }

    [Fact]
    public void FieldStrengthDoesNotInterruptReliableTrueHeading()
    {
        var sample = QiblahHeadingSample.From(35, 40, 5, Timestamp, LocalField, fieldMicrotesla: 80);

        Assert.Equal(new QiblahHeadingSample(35, Timestamp, true), sample);
    }

    [Fact]
    public void UnusualFieldBlocksMagneticFallbackEvenWhenTheSensorReportsGoodAccuracy()
    {
        var sample = QiblahHeadingSample.From(-1, 45, 5, Timestamp, LocalField, fieldMicrotesla: 80);

        Assert.False(sample.IsReliable);
        Assert.True(sample.HasMagneticInterference);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(MagneticZone.Weak)]
    [InlineData(MagneticZone.Blackout)]
    public void RejectsMagneticFallbackWithoutAUsableLocalField(MagneticZone? zone)
    {
        var field = zone is { } value ? LocalField with { Zone = value } : null;

        Assert.False(QiblahHeadingSample.From(-1, 45, 5, Timestamp, field).IsReliable);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(360)]
    [InlineData(double.NaN)]
    public void RejectsInvalidMagneticHeading(double magneticHeading)
    {
        Assert.False(QiblahHeadingSample.From(-1, magneticHeading, 5, Timestamp, LocalField).IsReliable);
    }
}
