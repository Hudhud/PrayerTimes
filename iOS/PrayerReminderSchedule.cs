using Application.Calendars;
using Calculation;

namespace SalahTimes.iOS;

internal static class PrayerReminderSchedule
{
    public const string RequestPrefix = "salah-";
    public const string StartRequestPrefix = RequestPrefix + "start-";
    private const int MaximumPending = 60;

    public static Notice[] Upcoming(LocalPrayerSchedule schedule, DateTimeOffset now, bool hanafi, bool early,
        AdhanMode mode, bool audioAvailable)
    {
        var notices = new List<Notice>();
        var date = DateOnly.FromDateTime(now.Date);
        var customAdhan = mode == AdhanMode.Sound && audioAvailable;
        // Yesterday can include a prayer that starts after midnight.
        for (var offset = -1; offset < 14; offset++)
        {
            foreach (var prayer in PrayerDay.Events(schedule.Day(date.AddDays(offset)), hanafi))
            {
                if (prayer.StartsAt is not { } time)
                {
                    continue;
                }
                if (early)
                {
                    notices.Add(new(prayer, time.AddMinutes(-30), Early: true));
                }
                if (mode != AdhanMode.Off)
                {
                    notices.Add(new(prayer, time, Early: false, customAdhan));
                }
            }
        }
        return notices.Where(notice => notice.Due > now).OrderBy(notice => notice.Due).Take(MaximumPending).ToArray();
    }

    internal sealed record Notice(PrayerEvent Prayer, DateTimeOffset Due, bool Early, bool CustomAdhan = false)
    {
        public string Id => $"{(Early ? RequestPrefix + "early-" : StartRequestPrefix)}{Prayer.Name}-{Due.ToUnixTimeSeconds()}";
        public string? AdhanPrayer => CustomAdhan ? Prayer.Name : null;
    }
}
