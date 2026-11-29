using Application.Calendars;
using Calculation;
using SalahTimes.iOS;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class IPhoneWidgetScheduleTests
{
    [Fact]
    public void WidgetSwitchesFromOvernightIshaAtItsActualStartTime()
    {
        var date = new DateOnly(2026, 5, 6);
        var widget = Calendar(date);
        var isha = DanishTime.At(date, new TimeOnly(0, 14)).ToUnixTimeSeconds();

        Assert.Equal(new WidgetNextPrayer("Isha", "00:14", isha), widget.Moments[0].Next);
        Assert.Equal(isha, widget.Moments[1].At);
        Assert.Null(widget.Moments[1].Next);
    }

    [Fact]
    public void WidgetTracksTheCurrentPrayerFromMidnightThroughSunrise()
    {
        var date = new DateOnly(2026, 11, 29);
        var day = new LocalPrayerSchedule(PrayerCities.Default).Day(date);
        var prayers = PrayerDay.Events(day);
        var fajr = prayers[0].StartsAt!.Value.ToUnixTimeSeconds();
        var sunrise = PrayerDay.Sunrise(day).ToUnixTimeSeconds();
        var dhuhr = prayers[1].StartsAt!.Value.ToUnixTimeSeconds();
        var widget = Calendar(date);

        Assert.Equal(new WidgetCurrentPrayer("Isha", IsInDailyList: false), widget.Moments[0].Current);
        Assert.Equal(fajr, widget.Moments[0].Next?.Starts);
        Assert.Equal(new WidgetCurrentPrayer("Fajr", IsInDailyList: true),
            Assert.Single(widget.Moments, moment => moment.At == fajr).Current);
        var afterSunrise = Assert.Single(widget.Moments, moment => moment.At == sunrise);
        Assert.Null(afterSunrise.Current);
        Assert.Equal(dhuhr, afterSunrise.Next?.Starts);
        Assert.Equal(new WidgetCurrentPrayer("Dhuhr", IsInDailyList: true),
            Assert.Single(widget.Moments, moment => moment.At == dhuhr).Current);
    }

    [Fact]
    public void WidgetTimelineUsesCityMidnightsThroughDaylightSaving()
    {
        var date = new DateOnly(2026, 3, 29);
        var midnight = DanishTime.At(date, TimeOnly.MinValue);
        var widget = Calendar(date);
        var nextMidnight = DanishTime.At(date.AddDays(1), TimeOnly.MinValue);

        Assert.Equal(TimeSpan.FromHours(23), nextMidnight - midnight);
        Assert.Equal(PrayerCities.Default.TimeZoneId, widget.TimeZoneId);
        Assert.Equal(midnight.ToUnixTimeSeconds(), widget.Moments[0].At);
        Assert.Single(widget.Moments, moment => moment.At == nextMidnight.ToUnixTimeSeconds());
        Assert.Equal(DanishTime.At(date.AddDays(14), TimeOnly.MinValue).ToUnixTimeSeconds(), widget.Expires);
        Assert.Equal(widget.Moments.Select(moment => moment.At).Distinct().Order(), widget.Moments.Select(moment => moment.At));
        Assert.All(widget.Moments, moment => Assert.True(moment.At < widget.Expires));
    }

    private static WidgetSchedule Calendar(DateOnly date) =>
        WidgetSchedule.Build(PrayerCities.Default, TwilightAngles.ForPlace(PrayerCities.Default),
            hanafi: false, english: true, date, CancellationToken.None);
}
