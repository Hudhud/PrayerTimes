using System.Text;
using Application.Calendars;
using Calculation;
using Web.Services;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class WorldwidePrayerTimesTests
{
    private static readonly PrayerCity Tromso =
        new("city-3133895", "Tromsø", "69.6489", "18.95508", "Europe/Oslo", "NO");
    private readonly DanishPrayerTimeCalculator calculator = new();

    [Fact]
    public void PrayerInstantsFollowTheSelectedCityThroughDaylightSaving()
    {
        const string zone = "America/New_York";
        var saturday = calculator.Calculate(new DateOnly(2026, 3, 7), 40.7128, -74.0060, timeZoneId: zone);
        var sunday = calculator.Calculate(new DateOnly(2026, 3, 8), 40.7128, -74.0060, timeZoneId: zone);

        PrayerInstantAssertions.AssertValid(saturday);
        PrayerInstantAssertions.AssertValid(sunday);
        var before = PrayerDay.Events(saturday).Single(prayer => prayer.Name == "Dhuhr").StartsAt!.Value;
        var after = PrayerDay.Events(sunday).Single(prayer => prayer.Name == "Dhuhr").StartsAt!.Value;

        Assert.Equal(TimeSpan.FromHours(-5), before.Offset);
        Assert.Equal(TimeSpan.FromHours(-4), after.Offset);
        Assert.Equal(7, before.Day);
        Assert.Equal(8, after.Day);
        Assert.Equal(12, before.Hour);
        Assert.Equal(13, after.Hour);
    }

    [Theory]
    [InlineData(false, 17, 59)]
    [InlineData(true, 19, 31)]
    public void DhuhrStaysCurrentUntilTheSelectedAsrOnAPartialSolarDay(bool hanafi, int asrHour, int asrMinute)
    {
        var date = new DateOnly(2026, 6, 21);
        var schedule = new LocalPrayerSchedule(Tromso);
        var dhuhr = LocalTime.At(date, new TimeOnly(12, 48), Tromso.TimeZoneId);
        var asr = LocalTime.At(date, new TimeOnly(asrHour, asrMinute), Tromso.TimeZoneId);

        Assert.Null(schedule.Day(date).Instants!.Sunrise);
        Assert.Null(schedule.Day(date).Instants!.Maghrib);
        Assert.Null(schedule.Status(dhuhr.AddSeconds(-1), hanafi).Current);
        foreach (var now in new[] { dhuhr, LocalTime.At(date, new TimeOnly(13, 0), Tromso.TimeZoneId), asr.AddSeconds(-1) })
        {
            var status = schedule.Status(now, hanafi);
            Assert.Equal(new PrayerEvent("Dhuhr", dhuhr), status.Current);
            Assert.Equal(new PrayerEvent("Asr", asr), status.Next);
            Assert.Equal(asr, status.RefreshAt);
        }

        Assert.Null(schedule.Status(asr, hanafi).Current);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DhuhrIsNotCurrentWhenTheSelectedAsrIsUnknown(bool hanafi)
    {
        var date = new DateOnly(2026, 12, 21);
        var schedule = new LocalPrayerSchedule(Tromso);
        var day = schedule.Day(date);
        var noon = LocalTime.At(date, new TimeOnly(12, 0), Tromso.TimeZoneId);
        var prayers = PrayerDay.Events(day, hanafi);

        Assert.True(prayers.Single(prayer => prayer.Name == "Dhuhr").StartsAt < noon);
        Assert.Null(prayers.Single(prayer => prayer.Name == "Asr").StartsAt);
        Assert.Null(schedule.Status(noon, hanafi).Current);
    }

    [Theory]
    [InlineData(6, 21)]
    [InlineData(12, 21)]
    public void PolarDaysKeepAvailablePrayersAndLeaveTwilightTimesBlank(int month, int day)
    {
        var date = new DateOnly(2026, month, day);
        var timetable = new LocalPrayerSchedule(Tromso).Day(date);

        PrayerInstantAssertions.AssertValid(timetable);
        Assert.True(timetable.HasUnavailableTimes);
        Assert.Null(PrayerDay.AvailableSunrise(timetable));
        var events = PrayerDay.Events(timetable);
        Assert.NotNull(events.Single(prayer => prayer.Name == "Dhuhr").StartsAt);
        Assert.Null(events.Single(prayer => prayer.Name == "Maghrib").StartsAt);
        Assert.Null(events.Single(prayer => prayer.Name == "Fajr").StartsAt);
        Assert.Null(events.Single(prayer => prayer.Name == "Isha").StartsAt);

        var midnight = LocalTime.At(date, TimeOnly.MinValue, Tromso.TimeZoneId);
        var calendar = Encoding.UTF8.GetString(PrayerCalendarExport.Create(Tromso, [timetable], false, midnight));
        var uidPrefix = $"UID:{Tromso.Slug}-{date:yyyy-MM-dd}-";
        Assert.Contains(uidPrefix + "dhuhr@", calendar);
        Assert.DoesNotContain(uidPrefix + "fajr@", calendar);
        Assert.DoesNotContain(uidPrefix + "isha@", calendar);
    }

    [Fact]
    public void AnAfterMidnightSunsetBelongsToThePreviousPrayerDay()
    {
        var city = new PrayerCity("city-3413829", "Reykjavík", "64.13548", "-21.89541", "Atlantic/Reykjavik", "IS");
        var date = new DateOnly(2026, 6, 21);
        var schedule = new LocalPrayerSchedule(city);
        var day = schedule.Day(date);
        var followingDay = schedule.Day(date.AddDays(1));
        var midnight = LocalTime.At(date.AddDays(1), TimeOnly.MinValue, city.TimeZoneId);
        var sunset = midnight.AddMinutes(4);
        var maghrib = PrayerDay.Events(day).Single(prayer => prayer.Name == "Maghrib");

        PrayerInstantAssertions.AssertValid(day);
        PrayerInstantAssertions.AssertValid(followingDay);
        Assert.Equal(sunset, maghrib.StartsAt);
        Assert.Null(day.Instants!.Isha);
        Assert.Single(new[] { day, followingDay }.SelectMany(row => PrayerDay.Events(row)),
            prayer => prayer.Name == "Maghrib" && prayer.StartsAt == sunset);
        Assert.Equal(maghrib, schedule.Status(midnight.AddSeconds(-1), hanafi: false).Next);
        var status = schedule.Status(midnight, hanafi: false);
        Assert.Equal("Asr", status.Current?.Name);
        Assert.Equal(maghrib, status.Next);
        Assert.Equal(sunset, status.RefreshAt);
        Assert.Null(schedule.Status(sunset, hanafi: false).Next);

        var ics = Encoding.UTF8.GetString(PrayerCalendarExport.Create(city, [day, followingDay], false, midnight));
        var exportedSunset = Assert.Single(ics.Split("BEGIN:VEVENT\r\n"), entry => entry.Contains("DTSTART:20260622T000400Z"));
        Assert.Contains("UID:city-3413829-2026-06-21-maghrib@salahtimes.dk\r\n", exportedSunset);
    }

    [Fact]
    public void YesterdayAsrRemainsCurrentUntilItsSunsetEvenWhenTodayHasNoSunset()
    {
        var schedule = new LocalPrayerSchedule(Tromso);
        var date = new DateOnly(2026, 5, 18);
        var midnight = LocalTime.At(date, TimeOnly.MinValue, Tromso.TimeZoneId);
        var sunset = midnight.AddMinutes(28);

        Assert.Null(schedule.Day(date).Instants!.Maghrib);
        var status = schedule.Status(midnight, hanafi: false);
        Assert.Equal(sunset, status.Next?.StartsAt);
        Assert.Equal("Maghrib", status.Next?.Name);
        Assert.Equal("Asr", status.Current?.Name);
        Assert.Equal(sunset, status.RefreshAt);
        Assert.Null(schedule.Status(sunset, hanafi: false).Current);
    }

    [Fact]
    public void TheSelectedLocationCanBeOnADifferentDate()
    {
        var instant = new DateTimeOffset(2026, 8, 30, 23, 30, 0, TimeSpan.Zero);
        var tokyo = LocalTime.FromUtc(instant, "Asia/Tokyo");
        var losAngeles = LocalTime.FromUtc(instant, "America/Los_Angeles");

        Assert.Equal(new DateOnly(2026, 8, 31), DateOnly.FromDateTime(tokyo.Date));
        Assert.Equal(new DateOnly(2026, 8, 30), DateOnly.FromDateTime(losAngeles.Date));
    }

    [Fact]
    public void ExistingAndWorldPlaceIndexesUseTheirOwnTimeZones()
    {
        var data = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Web/wwwroot/data"));
        var directory = PrayerPlaceDirectory.Load(Path.Combine(data, "prayer-places.json"),
            Path.Combine(data, "prayer-cities-world.json"));

        var tokyo = directory.Search("Tokyo").First(city => city.Name == "Tokyo").ToPrayerCity();
        Assert.Equal("Asia/Tokyo", tokyo.TimeZoneId);
        Assert.Equal("JP", tokyo.CountryCode);
        Assert.Equal(DanishTime.ZoneId, directory.Find("post-8000")!.TimeZoneId);
        Assert.Equal("Asia/Tokyo", directory.FindNearestCity(35.6762, 139.6503)!.TimeZoneId);
    }
}
