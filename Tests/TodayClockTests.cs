using Application.Calendars;
using Calculation;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class TodayClockTests
{
    [Fact]
    public void MovingTheClockBackAcrossDhuhrRefreshesTheCachedPrayerOnTheSameDay()
    {
        var date = new DateOnly(2026, 11, 29);
        var schedule = new LocalPrayerSchedule(PrayerCities.Default);
        var dhuhr = PrayerDay.Events(schedule.Day(date)).Single(prayer => prayer.Name == "Dhuhr").StartsAt!.Value;
        var lastObserved = dhuhr.AddMinutes(1);
        var cached = schedule.Status(lastObserved, hanafi: false);
        Assert.Equal("Dhuhr", cached.Current?.Name);
        Assert.Equal("Asr", cached.Next?.Name);

        var corrected = dhuhr.AddMinutes(-1);
        Assert.Equal(lastObserved.Date, corrected.Date);
        Assert.True(LocalPrayerSchedule.ShouldRefreshStatus(corrected, lastObserved, cached.RefreshAt));
        Assert.Equal("Dhuhr", schedule.Status(corrected, hanafi: false).Next?.Name);
    }

    [Fact]
    public void ForwardTicksRefreshOnlyAtTheDeadlineAndCompareInstantsAcrossOffsets()
    {
        var lastObserved = new DateTimeOffset(2026, 10, 25, 2, 59, 0, TimeSpan.FromHours(2));
        var deadline = lastObserved.AddMinutes(5);
        var afterOffsetChange = lastObserved.AddMinutes(1).ToOffset(TimeSpan.FromHours(1));

        Assert.False(LocalPrayerSchedule.ShouldRefreshStatus(afterOffsetChange, lastObserved, deadline));
        Assert.True(LocalPrayerSchedule.ShouldRefreshStatus(deadline, afterOffsetChange, deadline));
    }
}
