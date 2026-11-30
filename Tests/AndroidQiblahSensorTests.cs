using Calculation;
using SalahTimes.AndroidApp;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class AndroidQiblahSensorTests
{
    private const long Now = 3_000_000_000;
    private static readonly QiblahLevel Level = new(0, 0, 1);
    private static readonly QiblahSensorReading Rotation = new(8, Level, true, 50, Now, FromRotationVector: true);
    private static readonly QiblahSensorReading Magnetic = new(32, Level, true, 50, Now - 20_000_000, FromRotationVector: false);

    [Fact]
    public void UsesCalibratedHeadingWhenRotationVectorIsUnreliable()
    {
        var selected = QiblahSensorReading.Select(Rotation with { IsReliable = false }, Magnetic, Now);

        Assert.Equal(Magnetic, selected);
    }

    [Fact]
    public void PrefersRotationVectorWhenItRecovers()
    {
        Assert.Equal(Rotation, QiblahSensorReading.Select(Rotation, Magnetic, Now));
    }

    [Fact]
    public void UsesCalibratedHeadingWhenRotationVectorStopsSendingUpdates()
    {
        var selected = QiblahSensorReading.Select(Rotation with { Timestamp = Now - 1_000_000_001 }, Magnetic, Now);

        Assert.Equal(Magnetic, selected);
    }

    [Theory]
    [InlineData(true, Now - 1_000_000_001)]
    [InlineData(true, Now + 1)]
    [InlineData(false, Now)]
    public void UnusableFallbackDoesNotSupplyLiveGuidance(bool reliable, long timestamp)
    {
        var rotation = Rotation with { IsReliable = false };
        var magnetic = Magnetic with { IsReliable = reliable, Timestamp = timestamp };

        Assert.Equal(rotation, QiblahSensorReading.Select(rotation, magnetic, Now));
    }
}
