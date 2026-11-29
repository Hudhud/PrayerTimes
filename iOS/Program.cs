using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal static class Program
{
    public static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    public override UISceneConfiguration GetConfiguration(UIApplication application, UISceneSession connectingSceneSession,
        UISceneConnectionOptions options) =>
        new("Default Configuration", connectingSceneSession.Role) { DelegateType = typeof(SceneDelegate) };
}

[Register("SalahTimesSceneDelegate")]
public sealed class SceneDelegate : UIWindowSceneDelegate
{
    private PrayerReminders? reminders;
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
        reminders = new PrayerReminders(state);
        state.Changed += () => _ = reminders.RefreshAsync();
        state.Changed += () => _ = PrayerWidgetSnapshot.RefreshAsync(state);
        Window = new UIWindow(windowScene) { RootViewController = new SalahTabs(state, reminders) };
        Window.MakeKeyAndVisible();
        clockObserver = UIApplication.Notifications.ObserveSignificantTimeChange((_, _) =>
        {
            UpdateTodayClock();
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

    public override void DidEnterBackground(UIScene scene) => prayerState?.Location.Pause();

    public override void DidDisconnect(UIScene scene)
    {
        prayerState?.Location.Pause();
        if (clockObserver is { } observer)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
            observer.Dispose();
            clockObserver = null;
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
