using Calculation;

namespace SalahTimes.AndroidApp;

internal static class PrayerAlarmTiming
{
    internal static DateTimeOffset RecoveryAt(DateTimeOffset now, DateTimeOffset? next, bool exactAvailable) =>
        next is { } due ? due.AddMinutes(exactAvailable ? 2 : 0) : now.AddHours(12);

    internal static long ArmedDue(long due, string? armedSchedule, string currentSchedule, bool clockChanged) =>
        !clockChanged && armedSchedule == currentSchedule ? due : 0;

    internal static AdhanMode StartDeliveryMode(DateTimeOffset due, DateTimeOffset now, AdhanMode selected,
        bool recordingsAvailable, bool vibrationAllowed)
    {
        if (selected != AdhanMode.Sound || (recordingsAvailable && now - due <= TimeSpan.FromMinutes(2)))
        {
            return selected;
        }

        return vibrationAllowed ? AdhanMode.Standard : AdhanMode.Off;
    }

    internal static bool CanDeliver(DateTimeOffset due, DateTimeOffset expires, DateTimeOffset now,
        long scheduledDue, long lastSent)
    {
        var milliseconds = due.ToUnixTimeMilliseconds();
        return scheduledDue > 0 && milliseconds >= scheduledDue && milliseconds > lastSent &&
            due <= now && now < expires;
    }
}
