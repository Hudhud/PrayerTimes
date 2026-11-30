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
    public void LiveDialMovesTheMarkerToTheTopAsThePhoneTurnsTowardTheKaaba()
    {
        const double bearing = 120;
        var facingEast = heading.Update(bearing, 90, Start, Start, true, true);
        var turning = QiblahDialPosition.From(bearing, facingEast, reduceMotion: false);
        Assert.Equal(30, turning.MarkerAngle);
        Assert.Equal(-90, turning.NorthAngle);
        Assert.True(turning.IsLive);
        Assert.False(turning.IsAligned);

        var settled = Start.AddSeconds(2);
        heading.Update(bearing, bearing, settled, settled, true, true);
        var next = settled.AddMilliseconds(600);
        var facingKaaba = heading.Update(bearing, bearing, next, next, true, true);
        var aligned = QiblahDialPosition.From(bearing, facingKaaba, reduceMotion: false);
        Assert.Equal(0, aligned.MarkerAngle);
        Assert.True(aligned.IsAligned);
    }

    [Fact]
    public void ReducedMotionKeepsTheLiveMarkerAndHidesTheRotatingScale()
    {
        var position = QiblahDialPosition.From(120, new(QiblahHeadingStatus.Live, -25, false), reduceMotion: true);
        Assert.Equal(-25, position.MarkerAngle);
        Assert.Null(position.NorthAngle);
        Assert.True(position.IsLive);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(QiblahHeadingStatus.Unreliable)]
    [InlineData(QiblahHeadingStatus.Tilted)]
    public void WithoutLiveHeadingTheDialShowsTheTrueBearingFromNorth(QiblahHeadingStatus? status)
    {
        var guidance = status is { } value ? new QiblahGuidance(value, 30, false) : (QiblahGuidance?)null;
        var position = QiblahDialPosition.From(120, guidance, reduceMotion: true);
        Assert.Equal(120, position.MarkerAngle);
        Assert.Equal(0, position.NorthAngle);
        Assert.False(position.IsLive);
        Assert.False(position.IsAligned);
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
