using Application.Calendars;
using Calculation;
using SalahTimes.iOS;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class IPhonePrayerReminderScheduleTests
{
    [Theory]
    [InlineData(AdhanMode.Off, true, false, false)]
    [InlineData(AdhanMode.Standard, true, true, false)]
    [InlineData(AdhanMode.Sound, false, true, false)]
    [InlineData(AdhanMode.Sound, true, true, true)]
    public void OnlyBundledAdhanPrayerStartsCarryPlaybackMetadata(AdhanMode mode, bool audioAvailable,
        bool schedulesStart, bool customAdhan)
    {
        var schedule = new LocalPrayerSchedule(PrayerCities.Default);
        var date = new DateOnly(2026, 11, 30);
        var now = DanishTime.At(date, TimeOnly.MinValue);
        var fajr = schedule.Day(date).Instants!.Fajr!.Value;
        var notices = PrayerReminderSchedule.Upcoming(schedule, now, hanafi: false, early: true, mode, audioAvailable);

        var prayer = Assert.Single(notices, notice => notice.Prayer.Name == "Fajr" && notice.Due == fajr.AddMinutes(-30));
        Assert.True(prayer.Early);
        Assert.Null(prayer.AdhanPrayer);
        var starts = notices.Where(notice => notice.Prayer.Name == "Fajr" && notice.Due == fajr).ToArray();
        if (schedulesStart)
        {
            var start = Assert.Single(starts);
            Assert.False(start.Early);
            Assert.Equal($"salah-start-Fajr-{fajr.ToUnixTimeSeconds()}", start.Id);
            Assert.Equal(customAdhan ? "Fajr" : null, start.AdhanPrayer);
        }
        else
        {
            Assert.Empty(starts);
            Assert.All(notices, notice => Assert.True(notice.Early));
        }
    }

    [Fact]
    public void AfterMidnightIshaIsScheduledOnceAndUnavailableFajrIsSkipped()
    {
        var schedule = new LocalPrayerSchedule(PrayerCities.Default);
        var date = new DateOnly(2026, 5, 6);
        var now = DanishTime.At(date, TimeOnly.MinValue);
        var notices = PrayerReminderSchedule.Upcoming(schedule, now, hanafi: false, early: true, AdhanMode.Sound,
            audioAvailable: true);

        var first = notices.First();
        Assert.Equal("Isha", first.AdhanPrayer);
        Assert.Equal(DanishTime.At(date, new TimeOnly(0, 14)), first.Due);
        Assert.Single(notices, notice => notice.Id == first.Id);
        Assert.DoesNotContain(notices, notice => notice.Prayer.Name == "Fajr" && notice.Due.Date == now.Date);
    }

    [Fact]
    public void RollingWindowUsesAbsoluteInstantsAcrossDaylightSaving()
    {
        var schedule = new LocalPrayerSchedule(PrayerCities.Default);
        var date = new DateOnly(2026, 3, 28);
        var now = DanishTime.At(date, TimeOnly.MinValue);
        var notices = PrayerReminderSchedule.Upcoming(schedule, now, hanafi: false, early: true, AdhanMode.Sound,
            audioAvailable: true);

        Assert.Equal(60, notices.Length);
        Assert.Equal(notices.Length, notices.Select(notice => notice.Id).Distinct().Count());
        Assert.Equal(notices.OrderBy(notice => notice.Due), notices);
        var dhuhr = notices.Where(notice => !notice.Early && notice.Prayer.Name == "Dhuhr").Take(2).ToArray();
        Assert.Equal(TimeSpan.FromHours(1), dhuhr[0].Due.Offset);
        Assert.Equal(TimeSpan.FromHours(2), dhuhr[1].Due.Offset);
    }
}
