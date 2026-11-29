using System.Globalization;
using Domain.Models;

namespace Application.Calendars;

public sealed record PrayerEvent(string Name, DateTimeOffset? StartsAt)
{
    public string? Time => StartsAt?.ToString("HH:mm", CultureInfo.InvariantCulture);
}

public static class PrayerDay
{
    public static PrayerEvent? CurrentForTodayTile(PrayerEvent scheduled, PrayerEvent? current) =>
        current is { StartsAt: not null } && current.Name == scheduled.Name ? current : null;

    public static IReadOnlyList<PrayerEvent> Events(DailyPrayerTimes day, bool hanafi = false)
    {
        if (day.Instants is { } instants)
        {
            return [new("Fajr", instants.Fajr), new("Dhuhr", instants.Dhuhr),
                new("Asr", hanafi ? instants.AsrHanafi : instants.Asr), new("Maghrib", instants.Maghrib),
                new("Isha", instants.Isha)];
        }

        var date = DateOnly.FromDateTime(day.Date);
        TimeOnly? fajr = day.FajrTimeUnavailable ? null : Read(day.FajrTime);
        var sunrise = Read(day.SunriseTime);
        var dhuhr = Read(day.DhuhrTime);
        var asr = Read(hanafi ? day.AsrHanafiTime : day.AsrTime);
        var maghrib = Read(day.MaghribTime);
        TimeOnly? isha = day.IshaTimeUnavailable ? null : Read(day.IshaTime);
        var ishaDayOffset = day.IshaDayOffset;

        if (fajr >= sunrise || !(sunrise < dhuhr && dhuhr < asr && asr < maghrib)
            || (isha is { } ishaTime && (ishaDayOffset is not (0 or 1)
                || (ishaDayOffset == 0 && ishaTime <= maghrib)
                || (ishaDayOffset == 1 && ishaTime >= maghrib))))
        {
            throw new InvalidDataException("The timetable contains out-of-order prayer times.");
        }

        return
        [
            new("Fajr", fajr is { } fajrTime ? DanishTime.At(date, fajrTime) : null),
            new("Dhuhr", DanishTime.At(date, dhuhr)),
            new("Asr", DanishTime.At(date, asr)),
            new("Maghrib", DanishTime.At(date, maghrib)),
            new("Isha", isha is { } regularIsha && ishaDayOffset is { } offset ? DanishTime.At(date.AddDays(offset), regularIsha) : null)
        ];
    }

    public static PrayerEvent? FindNextPrayer(
        IReadOnlyDictionary<DateOnly, DailyPrayerTimes> days,
        DateOnly today, DateTimeOffset now, bool hanafi = false)
    {
        if (!days.TryGetValue(today, out var currentDay))
        {
            return null;
        }

        var previousEvening = days.TryGetValue(today.AddDays(-1), out var previousDay)
            ? Events(previousDay, hanafi).TakeLast(2).ToArray()
            : [];
        var prayers = Events(currentDay, hanafi);

        if (currentDay.HasUnavailableSunEvents)
        {
            return prayers.Concat(previousEvening).Where(prayer => prayer.StartsAt > now)
                .MinBy(prayer => prayer.StartsAt);
        }

        var next = prayers.FirstOrDefault(prayer => prayer.StartsAt > now);
        var previousNext = previousEvening.FirstOrDefault(prayer => prayer.StartsAt > now);
        if (previousNext is not null)
        {
            return next?.StartsAt < previousNext.StartsAt ? next : previousNext;
        }

        // Leave the next prayer unspecified while an overnight prayer may still be due.
        if (now < (prayers[0].StartsAt ?? AvailableSunrise(currentDay))
            && (prayers[0].StartsAt is null || previousEvening.LastOrDefault() is { StartsAt: null }))
        {
            return null;
        }

        if (next is not null || prayers[^1].StartsAt is null)
        {
            return next;
        }

        if (days.TryGetValue(today.AddDays(1), out var tomorrow))
        {
            var tomorrowFajr = Events(tomorrow, hanafi)[0];
            return tomorrowFajr.StartsAt > now ? tomorrowFajr : null;
        }

        return null;
    }

    public static PrayerEvent? FindCurrentPrayer(
        IReadOnlyDictionary<DateOnly, DailyPrayerTimes> days,
        DateOnly today, DateTimeOffset now, bool hanafi = false)
    {
        if (!days.TryGetValue(today, out var day))
        {
            return null;
        }

        var prayers = Events(day, hanafi);
        if (day.HasUnavailableSunEvents)
        {
            var dhuhr = prayers[1];
            var asr = prayers[2];
            if (dhuhr.StartsAt <= now && now < asr.StartsAt)
            {
                return dhuhr;
            }

            if (!days.TryGetValue(today.AddDays(-1), out var previousDay))
            {
                return null;
            }

            // The previous day's Asr can have a known end even if today's sunset is absent.
            var previousPrayers = Events(previousDay, hanafi);
            var previousAsr = previousPrayers[^3];
            var previousMaghrib = previousPrayers[^2];
            return previousAsr.StartsAt <= now && previousMaghrib.StartsAt > now ? previousAsr : null;
        }
        if (now >= AvailableSunrise(day) && now < prayers[1].StartsAt)
        {
            return null;
        }

        var current = prayers.LastOrDefault(prayer => prayer.StartsAt <= now);
        if (current is null && days.TryGetValue(today.AddDays(-1), out var yesterday))
        {
            current = Events(yesterday, hanafi).LastOrDefault(prayer => prayer.StartsAt <= now);
        }

        // Unknown summer times leave the end of the previous prayer interval unspecified.
        return (current?.Name is "Maghrib" or "Isha") && FindNextPrayer(days, today, now, hanafi) is null
            ? null : current;
    }

    public static DateTimeOffset Sunrise(DailyPrayerTimes day) => AvailableSunrise(day)
        ?? throw new InvalidDataException("Sunrise is unavailable for this date and place.");

    public static DateTimeOffset? AvailableSunrise(DailyPrayerTimes day) =>
        day.Instants is { } instants ? instants.Sunrise :
            DanishTime.At(DateOnly.FromDateTime(day.Date), Read(day.SunriseTime));

    public static bool IsUsable(DailyPrayerTimes day, bool hanafi = false)
    {
        try
        {
            Events(day, hanafi);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static TimeOnly Read(string? value)
    {
        if (!TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            throw new InvalidDataException("The timetable contains a missing or malformed time.");
        }

        return time;
    }
}
