using System.Text.Json.Serialization;
using Application.Calendars;
using Calculation;

namespace SalahTimes.iOS;

internal sealed record WidgetPrayerRow(string Name, string? Time);
internal sealed record WidgetCurrentPrayer(string Name, bool IsInDailyList);
internal sealed record WidgetNextPrayer(string Name, string Time, long Starts);
internal sealed record WidgetMoment(long At, WidgetCurrentPrayer? Current, WidgetNextPrayer? Next, List<WidgetPrayerRow> Rows);
internal sealed record WidgetSchedule(string City, bool English, string TimeZoneId, long Expires, List<WidgetMoment> Moments)
{
    public static WidgetSchedule Build(PrayerCity place, TwilightAngles angles, bool hanafi, bool english, DateOnly firstDay,
        CancellationToken cancellation)
    {
        var schedule = new LocalPrayerSchedule(place, angles);
        var moments = new List<WidgetMoment>();
        DateTimeOffset Midnight(DateOnly day) => LocalTime.At(day, TimeOnly.MinValue, place.TimeZoneId);
        var end = firstDay.AddDays(14);
        for (var day = firstDay; day < end; day = day.AddDays(1))
        {
            cancellation.ThrowIfCancellationRequested();
            var dailyPrayers = PrayerDay.Events(schedule.Day(day), hanafi);
            var rows = dailyPrayers.Select(p => new WidgetPrayerRow(p.Name, p.Time)).ToList();
            var nextDay = Midnight(day.AddDays(1));
            for (var at = Midnight(day); at < nextDay;)
            {
                var status = schedule.Status(at, hanafi);
                var current = status.Current is { } active
                    ? new WidgetCurrentPrayer(active.Name, dailyPrayers.Contains(active)) : null;
                var next = status.Next?.StartsAt is { } due
                    ? new WidgetNextPrayer(status.Next.Name, status.Next.Time!, due.ToUnixTimeSeconds()) : null;
                moments.Add(new(at.ToUnixTimeSeconds(), current, next, rows));
                if (status.RefreshAt <= at)
                    throw new InvalidDataException("Widget schedule did not advance.");
                at = LocalTime.FromUtc(status.RefreshAt, place.TimeZoneId);
            }
        }
        return new(place.Name, english, place.TimeZoneId, Midnight(end).ToUnixTimeSeconds(), moments);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WidgetSchedule))]
internal partial class WidgetJsonContext : JsonSerializerContext;
