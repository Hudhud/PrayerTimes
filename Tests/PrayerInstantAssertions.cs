using System.Globalization;
using Domain.Models;
using Xunit;

namespace PrayerTimes.Tests;

internal static class PrayerInstantAssertions
{
    public static void AssertValid(DailyPrayerTimes day)
    {
        var date = day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var instants = Assert.IsType<PrayerInstants>(day.Instants);
        Assert.NotNull(instants.Dhuhr);
        Assert.Equal(instants.Fajr is null, day.FajrTimeUnavailable);
        Assert.Equal(instants.Isha is null, day.IshaTimeUnavailable);
        Assert.Equal(instants.Sunrise is null || instants.Asr is null || instants.AsrHanafi is null
            || instants.Maghrib is null, day.HasUnavailableSunEvents);
        Assert.Equal(instants.Isha is { } isha ? (isha.Date - day.Date.Date).Days : (int?)null, day.IshaDayOffset);

        (string Name, DateTimeOffset? Instant, string Display)[] events =
        [
            ("Fajr", instants.Fajr, day.FajrTime),
            ("Sunrise", instants.Sunrise, day.SunriseTime),
            ("Dhuhr", instants.Dhuhr, day.DhuhrTime),
            ("Asr", instants.Asr, day.AsrTime),
            ("Hanafi Asr", instants.AsrHanafi, day.AsrHanafiTime),
            ("Maghrib", instants.Maghrib, day.MaghribTime),
            ("Isha", instants.Isha, day.IshaTime)
        ];

        DateTimeOffset? previousInstant = null;
        string? previousName = null;
        foreach (var (name, instant, display) in events)
        {
            var expected = instant?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;
            Assert.True(display == expected, $"{date}: {name} displays '{display}', expected '{expected}'.");
            if (instant is not { } known)
            {
                continue;
            }

            Assert.True(known.UtcTicks % TimeSpan.TicksPerMinute == 0, $"{date}: {name} is not rounded to a minute.");
            Assert.True(previousInstant is null || previousInstant <= known,
                $"{date}: {previousName} must be at or before {name} ({previousInstant:O}, {known:O}).");
            previousInstant = known;
            previousName = name;
        }
    }
}
