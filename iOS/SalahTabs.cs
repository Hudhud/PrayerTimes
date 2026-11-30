using UIKit;

namespace SalahTimes.iOS;

internal sealed class SalahTabs : UITabBarController
{
    private readonly PrayerAppState state;
    private readonly PrayerViewController[] screens;
    private readonly UINavigationController[] tabs;

    public SalahTabs(PrayerAppState state, PrayerReminders reminders)
    {
        this.state = state;
        OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark;
        var tabAppearance = new UITabBarAppearance();
        tabAppearance.ConfigureWithOpaqueBackground();
        tabAppearance.BackgroundColor = PrayerTheme.Surface;
        TabBar.StandardAppearance = tabAppearance;
        TabBar.ScrollEdgeAppearance = tabAppearance;
        TabBar.TintColor = PrayerTheme.Accent;
        TabBar.UnselectedItemTintColor = PrayerTheme.Muted;

        var navigationAppearance = new UINavigationBarAppearance();
        navigationAppearance.ConfigureWithOpaqueBackground();
        navigationAppearance.BackgroundColor = PrayerTheme.Background;
        navigationAppearance.ShadowColor = UIColor.Clear;
        var calendar = new CalendarViewController(state);
        var today = new TodayViewController(state, () =>
        {
            calendar.SelectTodayOnAppearance();
            var navigation = calendar.NavigationController!;
            navigation.PopToRootViewController(animated: false);
            SelectedViewController = navigation;
        });
        screens = [today, calendar, new QiblahViewController(state), new SettingsViewController(state, reminders)];
        tabs = screens.Select(screen => new UINavigationController(screen)).ToArray();
        var icons = new[] { "sun.max", "calendar", "location.north.circle", "gearshape" };
        for (var index = 0; index < tabs.Length; index++)
        {
            var bar = tabs[index].NavigationBar;
            bar.StandardAppearance = navigationAppearance;
            bar.ScrollEdgeAppearance = navigationAppearance;
            bar.CompactAppearance = navigationAppearance;
            bar.TintColor = PrayerTheme.Accent;
            tabs[index].TabBarItem = new UITabBarItem("", UIImage.GetSystemImage(icons[index]), index);
        }
        ViewControllers = tabs;
#if SIMULATOR_TAB_SCREENSHOTS
        var arguments = Foundation.NSProcessInfo.ProcessInfo.Arguments;
        if (arguments.Contains("--salah-tab=calendar"))
        {
            SelectedIndex = 1;
        }
        else if (arguments.Contains("--salah-tab=qiblah"))
        {
            SelectedIndex = 2;
        }
        else if (arguments.Contains("--salah-tab=settings"))
        {
            SelectedIndex = 3;
        }
#endif
        View!.BackgroundColor = PrayerTheme.Background;
        Refresh();
        state.Changed += Refresh;
    }

    public override UIStatusBarStyle PreferredStatusBarStyle() => UIStatusBarStyle.LightContent;

    internal void ShowAdhan(string prayerName)
    {
        var presented = PresentedViewController ?? (SelectedViewController as UINavigationController)?.TopViewController?.PresentedViewController;
        presented?.DismissViewController(animated: false, null);
        var today = (TodayViewController)screens[0];
        today.ShowAdhan(prayerName);
        tabs[0].PopToRootViewController(animated: false);
        SelectedViewController = tabs[0];
    }

    private void Refresh()
    {
        var titles = new[] { state.Text("I dag", "Today"), state.Text("Kalender", "Calendar"), "Qiblah", state.Text("Indstillinger", "Settings") };
        for (var index = 0; index < screens.Length; index++)
        {
            screens[index].Title = titles[index];
            tabs[index].TabBarItem.Title = index == 3 ? state.Text("Valg", "Settings") : titles[index];
            tabs[index].TabBarItem.AccessibilityLabel = titles[index];
            screens[index].Refresh();
        }
    }
}
