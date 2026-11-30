using Foundation;
using UIKit;
using UserNotifications;

namespace SalahTimes.iOS;

internal static class Program
{
    public static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    internal PrayerNotificationDelegate NotificationDelegate { get; } = new();

    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        UNUserNotificationCenter.Current.Delegate = NotificationDelegate;
        return true;
    }

    public override UISceneConfiguration GetConfiguration(UIApplication application, UISceneSession connectingSceneSession,
        UISceneConnectionOptions options) =>
        new("Default Configuration", connectingSceneSession.Role) { DelegateType = typeof(SceneDelegate) };
}

[Register("SalahTimesSceneDelegate")]
public sealed class SceneDelegate : UIWindowSceneDelegate
{
    private PrayerReminders? reminders;
    private PrayerNotificationDelegate? notifications;
    private PrayerAppState? prayerState;
    private NSObject? clockObserver;
    public override UIWindow? Window { get; set; }

    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene)
        {
            return;
        }

        var state = new PrayerAppState();
        prayerState = state;
        var scheduler = new PrayerReminders(state);
        reminders = scheduler;
        state.Changed += () => _ = scheduler.RefreshAsync();
        state.Changed += () => _ = PrayerWidgetSnapshot.RefreshAsync(state);
        Window = new UIWindow(windowScene) { RootViewController = new SalahTabs(state, scheduler) };
        Window.MakeKeyAndVisible();
        if (UIApplication.SharedApplication.Delegate is AppDelegate app)
        {
            notifications = app.NotificationDelegate;
            notifications.AdhanOpened += OpenAdhan;
            notifications.OpenFromSceneConnection(connectionOptions.NotificationResponse);
        }
        clockObserver = UIApplication.Notifications.ObserveSignificantTimeChange((_, _) =>
        {
            UpdateTodayClock();
            _ = scheduler.RefreshAsync();
            _ = PrayerWidgetSnapshot.RefreshAsync(state, reloadUnchanged: true);
        });
    }

    public override void DidBecomeActive(UIScene scene)
    {
        UpdateTodayClock();
        if (prayerState is { } state)
        {
            state.Location.RefreshOnActive();
            _ = PrayerWidgetSnapshot.RefreshAsync(state);
        }
        if (reminders is not null)
        {
            _ = reminders.RefreshAsync();
        }
    }

    public override void DidEnterBackground(UIScene scene)
    {
        prayerState?.Location.Pause();
        prayerState?.AdhanAudio.Stop();
    }

    public override void DidDisconnect(UIScene scene)
    {
        DidEnterBackground(scene);
        if (notifications is not null)
        {
            notifications.AdhanOpened -= OpenAdhan;
            notifications = null;
        }
        if (clockObserver is { } observer)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
            observer.Dispose();
            clockObserver = null;
        }
    }

    private void OpenAdhan(string prayerName)
    {
        if (Window?.RootViewController is SalahTabs tabs)
        {
            tabs.ShowAdhan(prayerName);
        }
    }

    private void UpdateTodayClock()
    {
        if (Window?.RootViewController is SalahTabs
            { SelectedViewController: UINavigationController { VisibleViewController: TodayViewController today } })
        {
            today.UpdateClock();
        }
    }
}
