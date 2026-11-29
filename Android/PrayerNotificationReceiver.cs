using Android.App;
using Android.Content;
using Application.Calendars;
using Calculation;

namespace SalahTimes.AndroidApp;

[BroadcastReceiver(Exported = false)]
[IntentFilter(new[]
{
    Intent.ActionBootCompleted,
    Intent.ActionMyPackageReplaced,
    Intent.ActionTimeChanged,
    Intent.ActionTimezoneChanged,
    AlarmManager.ActionScheduleExactAlarmPermissionStateChanged,
    NotificationManager.ActionAppBlockStateChanged,
    NotificationManager.ActionNotificationChannelBlockStateChanged
})]
public sealed class PrayerNotificationReceiver : BroadcastReceiver
{
    internal const string ReminderKey = "prayer-reminders";
    internal const string AdhanKey = "silent-adhan";
    private const string DueAction = "dk.salahtimes.android.PRAYER_NOTICE";
    private const string RecoveryAction = "dk.salahtimes.android.PRAYER_NOTICE_RECOVERY";
    private const string ArmedDueKey = "prayer-notice-armed-due";
    private const string ArmedScheduleKey = "prayer-notice-armed-schedule";
    private const string ReminderChannel = "prayer-reminders-vibration";
    private const string AdhanChannel = "adhan-vibration";
    private const string PreviousReminderChannel = "prayer-reminders-silent";
    private const string PreviousAdhanChannel = "adhan-silent";
    private static readonly TimeSpan ReminderLead = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AdhanGrace = TimeSpan.FromMinutes(10);

    private sealed record Notice(PrayerEvent Prayer, DateTimeOffset Due, bool Reminder);

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }

        Schedule(context, clockChanged: intent.Action is Intent.ActionTimeChanged or Intent.ActionTimezoneChanged);
        var notificationAccessChanged = OperatingSystem.IsAndroidVersionAtLeast(28) &&
            intent.Action is NotificationManager.ActionAppBlockStateChanged or NotificationManager.ActionNotificationChannelBlockStateChanged;
        if (notificationAccessChanged)
        {
            PrayerLocationReceiver.Sync(context);
        }
        else if (!OperatingSystem.IsAndroidVersionAtLeast(28) && intent.Action is DueAction or RecoveryAction)
        {
            // Android 26–27 have no notification-block broadcasts. Check when an existing alarm fires.
            PrayerLocationReceiver.StopIfIneligible(context);
        }
        var exactAlarmAccessChanged = OperatingSystem.IsAndroidVersionAtLeast(31) &&
            intent.Action == AlarmManager.ActionScheduleExactAlarmPermissionStateChanged;
        if ((exactAlarmAccessChanged || notificationAccessChanged) && Enabled(PrayerPreferences.Open(context)))
        {
            PrayerWidgetProvider.Refresh(context);
        }
    }

    internal static void Reschedule(Context context) => Schedule(context, clockChanged: false);

    internal static bool Enabled(ISharedPreferences settings) =>
        settings.GetBoolean(ReminderKey, false) || settings.GetBoolean(AdhanKey, false);

    internal static bool HasDeliverableCategory(Context context, ISharedPreferences settings) =>
        Enabled(settings) && context.GetSystemService(Context.NotificationService) is NotificationManager notifications &&
        notifications.AreNotificationsEnabled() &&
        (CategoryEnabled(settings, notifications, ReminderKey) || CategoryEnabled(settings, notifications, AdhanKey));

    internal static bool CanPost(Context context) =>
        context.GetSystemService(Context.NotificationService) is NotificationManager manager && manager.AreNotificationsEnabled();

    internal static string ChannelId(string key) => key == ReminderKey ? ReminderChannel : AdhanChannel;

    internal static bool ChannelBlocked(Context context, string key) =>
        context.GetSystemService(Context.NotificationService) is NotificationManager manager && ChannelBlocked(manager, key);

    private static bool ChannelBlocked(NotificationManager manager, string key)
    {
        using var channel = manager.GetNotificationChannel(ChannelId(key)) ??
            manager.GetNotificationChannel(key == ReminderKey ? PreviousReminderChannel : PreviousAdhanChannel);
        return channel?.Importance == NotificationImportance.None;
    }

    private static bool CategoryEnabled(ISharedPreferences settings, NotificationManager manager, string key) =>
        settings.GetBoolean(key, false) && !ChannelBlocked(manager, key);

    internal static bool CanScheduleExactly(Context context) =>
        !OperatingSystem.IsAndroidVersionAtLeast(31) ||
        (context.GetSystemService(Context.AlarmService) is AlarmManager alarms && alarms.CanScheduleExactAlarms());

    internal static bool HandlesPrayerRefresh(Context context, ISharedPreferences settings) =>
        settings.GetBoolean(AdhanKey, false) && CanPost(context) && !ChannelBlocked(context, AdhanKey) && CanScheduleExactly(context);

    private static void Schedule(Context context, bool clockChanged)
    {
        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarms ||
            context.GetSystemService(Context.NotificationService) is not NotificationManager notifications)
        {
            return;
        }

        var settings = PrayerPreferences.Open(context);
        if (!Enabled(settings) || !settings.Contains(PrayerPreferences.PlaceKey) || !notifications.AreNotificationsEnabled())
        {
            CancelAlarms(context, alarms, settings);
            return;
        }

        try
        {
            var language = new AppLanguage(settings);
            CreateChannel(notifications, ReminderChannel, PreviousReminderChannel, language.Text("Påmindelse med vibration", "Vibrating reminder"));
            CreateChannel(notifications, AdhanChannel, PreviousAdhanChannel, language.Text("Adhan med vibration", "Vibrating adhan"));

            var place = PrayerPreferences.SelectedPlace(context, settings);
            var hanafi = settings.GetBoolean(PrayerPreferences.HanafiKey, false);
            var reminders = CategoryEnabled(settings, notifications, ReminderKey);
            var adhan = CategoryEnabled(settings, notifications, AdhanKey);
            if (!reminders && !adhan)
            {
                CancelAlarms(context, alarms, settings);
                return;
            }
            var angles = PrayerPreferences.Angles(settings) ?? TwilightAngles.ForPlace(place);
            var scheduleKey = $"{place.Slug}|{hanafi}|{angles.PreferenceValue}|" +
                $"{settings.GetBoolean(ReminderKey, false)}|{settings.GetBoolean(AdhanKey, false)}";
            var armedSchedule = settings.GetString(ArmedScheduleKey, null);
            var armedDue = settings.GetLong(ArmedDueKey, 0);
            // A resume or permission broadcast can race a delayed alarm. Consume the same armed occurrence first.
            var scheduledDue = PrayerAlarmTiming.ArmedDue(armedDue, armedSchedule, scheduleKey, clockChanged);
            var schedule = new LocalPrayerSchedule(place, angles);
            var now = LocalTime.FromUtc(TimeProvider.System.GetUtcNow(), place.TimeZoneId);
            var date = DateOnly.FromDateTime(now.Date);
            var pendingNotices = new List<Notice>(30);

            // Evening prayers can start after midnight. A Fajr reminder can be due before midnight.
            for (var offset = -1; offset <= 1; offset++)
            {
                foreach (var prayer in PrayerDay.Events(schedule.Day(date.AddDays(offset)), hanafi))
                {
                    if (prayer.StartsAt is not { } starts)
                    {
                        continue;
                    }

                    if (reminders)
                    {
                        pendingNotices.Add(new Notice(prayer, starts - ReminderLead, Reminder: true));
                    }
                    if (adhan)
                    {
                        pendingNotices.Add(new Notice(prayer, starts, Reminder: false));
                    }
                }
            }

            var ordered = pendingNotices.OrderBy(notice => notice.Due).ToArray();
            var refreshWidget = false;
            if (scheduledDue > 0)
            {
                foreach (var notice in ordered)
                {
                    if (PostNotice(context, notifications, settings, notice, place.Name, now, scheduledDue) && !notice.Reminder)
                    {
                        refreshWidget = true;
                    }
                }
            }

            var next = ordered.FirstOrDefault(notice => notice.Due > now);
            var nextDue = next?.Due.ToUnixTimeMilliseconds() ?? 0;
            if (armedSchedule != scheduleKey || armedDue != nextDue)
            {
                using var edit = settings.Edit();
                edit?.PutString(ArmedScheduleKey, scheduleKey)?.PutLong(ArmedDueKey, nextDue)?.Commit();
            }
            ArmAlarms(context, alarms, now, next?.Due);

            if (refreshWidget)
            {
                PrayerWidgetProvider.Refresh(context);
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or TimeZoneNotFoundException or Java.IO.IOException)
        {
            global::Android.Util.Log.Warn("SalahTimes", error.Message);
        }
    }

    private static void CancelAlarms(Context context, AlarmManager alarms, ISharedPreferences settings)
    {
        Cancel(context, alarms, DueAction);
        Cancel(context, alarms, RecoveryAction);
        if (settings.Contains(ArmedScheduleKey))
        {
            using var edit = settings.Edit();
            edit?.Remove(ArmedScheduleKey)?.Remove(ArmedDueKey)?.Commit();
        }
    }

    private static void Cancel(Context context, AlarmManager alarms, string action)
    {
        using var intent = new Intent(context, typeof(PrayerNotificationReceiver)).SetAction(action);
        using var pending = PendingIntent.GetBroadcast(context, 0, intent, PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);
        if (pending is not null)
        {
            alarms.Cancel(pending);
        }
    }

    private static void ArmAlarms(Context context, AlarmManager alarms, DateTimeOffset now, DateTimeOffset? next)
    {
        var exact = next.HasValue && CanScheduleExactly(context);
        var due = next?.ToUnixTimeMilliseconds() ?? 0;
        using var recoveryIntent = new Intent(context, typeof(PrayerNotificationReceiver)).SetAction(RecoveryAction);
        using var recovery = PendingIntent.GetBroadcast(context, 0, recoveryIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;

        // Revoking exact-alarm access cancels exact alarms. A separate inexact alarm keeps the chain alive.
        var recoveryAt = PrayerAlarmTiming.RecoveryAt(now, next, exact).ToUnixTimeMilliseconds();
        alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, recoveryAt, recovery);
        if (!exact)
        {
            Cancel(context, alarms, DueAction);
            return;
        }

        using var intent = new Intent(context, typeof(PrayerNotificationReceiver)).SetAction(DueAction);
        using var pending = PendingIntent.GetBroadcast(context, 0, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
        try
        {
            alarms.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, due, pending);
        }
        catch (Java.Lang.SecurityException)
        {
            alarms.Cancel(pending);
            alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, due, recovery);
        }
    }

    private static void CreateChannel(NotificationManager manager, string id, string previousId, string name)
    {
        using var existing = manager.GetNotificationChannel(id);
        if (existing is not null)
        {
            return;
        }

        // Android keeps a channel's alert settings after creation. Keep an existing user block when moving to a new channel.
        using var previous = manager.GetNotificationChannel(previousId);
        var importance = previous?.Importance == NotificationImportance.None ? NotificationImportance.None : NotificationImportance.Default;
        using var channel = new NotificationChannel(id, name, importance);
        channel.SetSound(null, null);
        channel.SetVibrationPattern([0L, 200L]);
        channel.EnableVibration(true);
        channel.EnableLights(false);
        manager.CreateNotificationChannel(channel);
    }

    private static bool PostNotice(Context context, NotificationManager manager, ISharedPreferences settings,
        Notice notice, string place, DateTimeOffset now, long scheduledDue)
    {
        var channel = notice.Reminder ? ReminderChannel : AdhanChannel;
        var deliveryTag = notice.Reminder ? PreviousReminderChannel : PreviousAdhanChannel;
        var sentKey = $"last-{deliveryTag}";
        var due = notice.Due.ToUnixTimeMilliseconds();
        var starts = notice.Prayer.StartsAt!.Value;
        var expires = notice.Reminder ? starts : starts + AdhanGrace;
        if (!PrayerAlarmTiming.CanDeliver(notice.Due, expires, now, scheduledDue, settings.GetLong(sentKey, 0)))
        {
            return false;
        }

        var prayer = notice.Prayer;
        var remaining = (int)Math.Ceiling((prayer.StartsAt!.Value - now).TotalMinutes);
        var language = new AppLanguage(settings);
        var minutes = remaining == 1 ? language.Text("minut", "minute") : language.Text("minutter", "minutes");
        var title = notice.Reminder
            ? language.Text($"{prayer.Name} om {remaining} {minutes}", $"{prayer.Name} in {remaining} {minutes}")
            : $"Adhan · {prayer.Name}";
        using var open = new Intent(context, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
        using var tap = PendingIntent.GetActivity(context, 1, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        using var builder = new Notification.Builder(context, channel);
        using var notification = builder.SetSmallIcon(Resource.Drawable.ic_prayer_notification)
            .SetContentTitle(title)
            .SetContentText(language.Text($"{place} · kl. {prayer.Time}", $"{place} · {prayer.Time}"))
            .SetCategory(Notification.CategoryReminder)
            .SetContentIntent(tap)
            .SetAutoCancel(true)
            .SetOnlyAlertOnce(true)
            .SetShowWhen(false)
            .Build();
        manager.Notify(deliveryTag, (int)(due / 60_000), notification);
        using var edit = settings.Edit();
        edit?.PutLong(sentKey, due)?.Apply();
        return true;
    }
}
