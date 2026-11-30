using Calculation;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class QiblahHeadingTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch;
    private readonly QiblahHeading heading = new();

    private QiblahGuidance Sample(double degrees, int millis, bool flat = true, bool reliable = true) =>
        heading.Update(0, degrees, Start.AddMilliseconds(millis), Start.AddMilliseconds(millis), flat, reliable);

    [Fact]
    public void DwellHysteresisAndCooldownUseMeasuredAngles()
    {
        Assert.Equal(QiblahHeadingStatus.Live, Sample(356, 0).Status);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(357, 599).Status);
        var aligned = Sample(358, 600);
        Assert.Equal(QiblahHeadingStatus.Aligned, aligned.Status);
        Assert.True(aligned.Cue);
        Assert.False(Sample(354, 800).Cue);
        Assert.Equal(QiblahHeadingStatus.Aligned, Sample(352, 900).Status);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(351, 1000).Status);
        Sample(359, 1200);
        Assert.False(Sample(359, 1800).Cue);
        Sample(340, 2000);
        Sample(359, 8000);
        Assert.True(Sample(359, 8600).Cue);
    }

    [Fact]
    public void CrossingNorthSmoothsAlongTheShortArc()
    {
        Assert.Equal(2, Sample(358, 0).TurnDegrees);
        var crossing = Sample(2, 100);
        Assert.InRange(crossing.TurnDegrees, -1.99999, 1.99999);
        Assert.InRange(Sample(5, 400).TurnDegrees, -5, 0);
    }

    [Fact]
    public void RepeatedOldSampleCannotSupplyDwellOrLiveGuidance()
    {
        Sample(1, 0);
        Assert.Equal(QiblahHeadingStatus.Live, heading.Update(0, 1, Start, Start.AddSeconds(.8), true, true).Status);
        Assert.Equal(QiblahHeadingStatus.Unreliable, heading.Update(0, 1, Start, Start.AddSeconds(1.001), true, true).Status);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(1, 2000).Status);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(1, 3400).Status);
    }

    [Fact]
    public void JitterWithinEntryBandCannotGiveSteadyAlignment()
    {
        Sample(356, 0);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(4, 400).Status);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(356, 800).Status);
    }

    [Fact]
    public void UnstableReadingsInsideExitBandLoseAlignment()
    {
        Sample(0, 0);
        Assert.Equal(QiblahHeadingStatus.Aligned, Sample(0, 600).Status);
        Assert.Equal(QiblahHeadingStatus.Aligned, Sample(7, 700).Status);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(353, 800).Status);
    }

    [Fact]
    public void QualityAndTiltExitImmediatelyAndRequireAnotherDwell()
    {
        Sample(0, 0);
        Assert.Equal(QiblahHeadingStatus.Aligned, Sample(0, 600).Status);
        Assert.Equal(QiblahHeadingStatus.Tilted, Sample(0, 700, flat: false).Status);
        Assert.Equal(QiblahHeadingStatus.Live, Sample(0, 800).Status);
        Assert.Equal(QiblahHeadingStatus.Unreliable, Sample(0, 1000, reliable: false).Status);
        Assert.Equal(QiblahHeadingStatus.Unreliable, Sample(-1, 1050).Status);
        Assert.Equal(QiblahHeadingStatus.Unreliable, Sample(double.NaN, 1100).Status);
        Sample(0, 1200);
        heading.Reset();
        Assert.Equal(QiblahHeadingStatus.Live, Sample(0, 1900).Status);
    }
}
