using Calculation;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class QiblahLevelTests
{
    [Theory]
    [InlineData(3, 0, 4, .2, 0)]
    [InlineData(-3, 0, 4, -.2, 0)]
    [InlineData(0, 3, 4, 0, -.2)]
    [InlineData(0, -3, 4, 0, .2)]
    [InlineData(4, 3, 0, .8, -.6)]
    public void BubbleMovesTowardTheRaisedEdge(double right, double top, double screenNormal, double x, double y)
    {
        var level = QiblahLevel.FromUpVector(right, top, screenNormal);

        Assert.NotNull(level);
        Assert.Equal(x, level.Value.OffsetX, 8);
        Assert.Equal(y, level.Value.OffsetY, 8);
        Assert.False(level.Value.IsFlat);
    }

    [Theory]
    [InlineData(0, 0, 10, true, true)]
    [InlineData(2, 0, 10, true, true)]
    [InlineData(6, 0, 10, true, false)]
    [InlineData(0, 0, -10, false, false)]
    public void OnlyTheFaceUpSideCanBeFlat(double right, double top, double screenNormal, bool faceUp, bool flat)
    {
        var level = QiblahLevel.FromUpVector(right, top, screenNormal);

        Assert.NotNull(level);
        Assert.Equal(faceUp, level.Value.IsFaceUp);
        Assert.Equal(flat, level.Value.IsFlat);
        if (flat)
        {
            Assert.Equal(0, level.Value.OffsetX);
            Assert.Equal(0, level.Value.OffsetY);
        }
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(double.NaN, 0, 1)]
    [InlineData(0, double.PositiveInfinity, 1)]
    public void InvalidGravityCannotProduceALevel(double right, double top, double screenNormal) =>
        Assert.Null(QiblahLevel.FromUpVector(right, top, screenNormal));

    [Fact]
    public void PausedDialShowsTheLevelWhileTilted()
    {
        var level = new QiblahLevel(.6, 0, .8);
        var position = QiblahDialPosition.From(120, new(QiblahHeadingStatus.Tilted, 0, false), reduceMotion: true, level);

        Assert.Equal(level, position.Level);
        Assert.Equal(120, position.MarkerAngle);
        Assert.False(position.IsLive);
    }

    [Fact]
    public void FlatPhoneClearsTheLevelEvenIfTheCompassIsStillWaiting()
    {
        var level = new QiblahLevel(0, 0, 1);
        var position = QiblahDialPosition.From(120, null, reduceMotion: false, level);

        Assert.Null(position.Level);
    }
}
