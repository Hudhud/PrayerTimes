using Calculation;
using Foundation;
using UserNotifications;

namespace SalahTimes.iOS;

internal sealed record ReminderStatus(UNAuthorizationStatus? Authorization, UNNotificationSetting? Sound = null,
    DateTimeOffset? LastScheduled = null, int ScheduledCount = 0, bool Incomplete = false);

internal sealed class PrayerReminders
{
    private static readonly NSString AdhanPrayerKey = new("salah-adhan-prayer");
    private readonly PrayerAppState state;
    private readonly UNUserNotificationCenter center = UNUserNotificationCenter.Current;
    private readonly SemaphoreSlim refreshLock = new(1, 1);
    private long refreshRevision;

    public ReminderStatus Status { get; private set; } = new(null);
    public event Action? StatusChanged;

    public PrayerReminders(PrayerAppState state)
    {
        this.state = state;
    }

    public async Task RequestPermissionAsync()
    {
        var settings = await center.GetNotificationSettingsAsync();
        if (settings.AuthorizationStatus == UNAuthorizationStatus.NotDetermined)
        {
            await center.RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound);
        }
    }

    public async Task RefreshAsync()
    {
        var revision = Interlocked.Increment(ref refreshRevision);
        await refreshLock.WaitAsync();
        UNAuthorizationStatus? authorization = null;
        UNNotificationSetting? soundSetting = null;
        try
        {
            if (!IsCurrent(revision))
            {
                return;
            }
            var settings = await center.GetNotificationSettingsAsync();
            authorization = settings.AuthorizationStatus;
            soundSetting = settings.SoundSetting;
            var existing = (await center.GetPendingNotificationRequestsAsync())
                .Where(request => request.Identifier.StartsWith(PrayerReminderSchedule.RequestPrefix, StringComparison.Ordinal))
                .ToArray();
            if (!IsCurrent(revision))
            {
                return;
            }
            var early = state.EarlyReminder;
            var mode = state.PrayerAdhan;
            var enabled = early || mode != AdhanMode.Off;
            if (!enabled || !AllowsNotifications(authorization.Value))
            {
                center.RemovePendingNotificationRequests(existing.Select(request => request.Identifier).ToArray());
                SetStatus(revision, new(authorization, soundSetting));
                return;
            }

            var place = state.Place.Name;
            var planned = PrayerReminderSchedule.Upcoming(state.Schedule, state.Now, state.Hanafi, early, mode,
                state.AdhanAudio.Available);
            var plannedById = planned.ToDictionary(notice => notice.Id, StringComparer.Ordinal);
            // Clear obsolete sounds before adding replacements with the same prayer request IDs.
            center.RemovePendingNotificationRequests(existing
                .Where(request => !plannedById.TryGetValue(request.Identifier, out var notice) ||
                    notice.AdhanPrayer != AdhanPrayer(request))
                .Select(request => request.Identifier).ToArray());

            var incomplete = false;
            foreach (var notice in planned)
            {
                // A newer refresh will reconcile the queue using the latest settings.
                if (!IsCurrent(revision))
                {
                    return;
                }
                var delay = (notice.Due - TimeProvider.System.GetUtcNow()).TotalSeconds;
                if (delay < 1)
                {
                    continue;
                }
                var name = notice.Prayer.Name;
                using var content = new UNMutableNotificationContent
                {
                    Title = notice.Early ? state.Text($"{name} om 30 minutter", $"{name} in 30 minutes") : name,
                    Body = $"{place} · {notice.Prayer.Time}",
                    Sound = notice.CustomAdhan ? UNNotificationSound.GetSound(AdhanPlayback.AlertFileName)
                        : UNNotificationSound.Default
                };
                if (notice.AdhanPrayer is { } adhanPrayer)
                {
                    using var prayerName = new NSString(adhanPrayer);
                    using var userInfo = NSDictionary.FromObjectAndKey(prayerName, AdhanPrayerKey);
                    content.UserInfo = userInfo;
                }
                using var trigger = UNTimeIntervalNotificationTrigger.CreateTrigger(delay, repeats: false);
                using var request = UNNotificationRequest.FromIdentifier(notice.Id, content, trigger);
                try
                {
                    await center.AddNotificationRequestAsync(request);
                }
                catch (NSErrorException error)
                {
                    Console.Error.WriteLine(error.Message);
                    incomplete = true;
                }
            }

            var actual = (await center.GetPendingNotificationRequestsAsync())
                .ToDictionary(request => request.Identifier, StringComparer.Ordinal);
            var now = TimeProvider.System.GetUtcNow();
            var upcoming = planned.Where(notice => notice.Due > now).ToArray();
            var confirmed = upcoming.Where(notice => actual.TryGetValue(notice.Id, out var request) &&
                notice.AdhanPrayer == AdhanPrayer(request)).ToArray();
            SetStatus(revision, new(authorization, soundSetting, confirmed.LastOrDefault()?.Due, confirmed.Length,
                incomplete || confirmed.Length < upcoming.Length));
        }
        catch (NSErrorException error)
        {
            Console.Error.WriteLine(error.Message);
            SetStatus(revision, new(authorization, soundSetting, Incomplete: true));
        }
        finally
        {
            refreshLock.Release();
        }
    }

    private bool IsCurrent(long revision) => revision == Volatile.Read(ref refreshRevision);

    private void SetStatus(long revision, ReminderStatus status)
    {
        if (IsCurrent(revision) && Status != status)
        {
            Status = status;
            StatusChanged?.Invoke();
        }
    }

    internal static bool AllowsNotifications(UNAuthorizationStatus status) =>
        status is UNAuthorizationStatus.Authorized or UNAuthorizationStatus.Provisional;

    internal static string? AdhanPrayer(UNNotificationRequest request)
    {
        return request.Identifier.StartsWith(PrayerReminderSchedule.StartRequestPrefix, StringComparison.Ordinal) &&
            request.Content.UserInfo[AdhanPrayerKey] is NSString name ? name.ToString() : null;
    }
}

internal sealed class PrayerNotificationDelegate : UNUserNotificationCenterDelegate
{
    private string? lastOpenedId;
    private string? pendingPrayer;
    public event Action<string>? AdhanOpened;

    public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification,
        Action<UNNotificationPresentationOptions> completionHandler) =>
        completionHandler(UNNotificationPresentationOptions.Banner | UNNotificationPresentationOptions.Sound);

    public override void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response,
        Action completionHandler)
    {
        if (GetAdhanTap(response) is { } tap)
        {
            BeginInvokeOnMainThread(() => OpenAdhan(tap.Id, tap.Prayer));
        }
        completionHandler();
    }

    public void OpenFromSceneConnection(UNNotificationResponse? response)
    {
        if (response is not null && GetAdhanTap(response) is { } tap)
        {
            OpenAdhan(tap.Id, tap.Prayer);
        }
        if (pendingPrayer is { } prayer && AdhanOpened is { } open)
        {
            pendingPrayer = null;
            open(prayer);
        }
    }

    private void OpenAdhan(string id, string prayer)
    {
        // A cold launch can send the same response through both scene and notification callbacks.
        if (id == lastOpenedId)
        {
            return;
        }
        lastOpenedId = id;
        if (AdhanOpened is { } open)
        {
            pendingPrayer = null;
            open(prayer);
        }
        else
        {
            pendingPrayer = prayer;
        }
    }

    private static (string Id, string Prayer)? GetAdhanTap(UNNotificationResponse response)
    {
        var request = response.Notification.Request;
        return response.IsDefaultAction && PrayerReminders.AdhanPrayer(request) is { } prayer
            ? (request.Identifier, prayer) : null;
    }
}
