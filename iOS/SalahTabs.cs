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
        var titles = TabTitles();
        var icons = new[] { "sun.max", "calendar", "location.north.circle", "gearshape" };
        for (var index = 0; index < tabs.Length; index++)
        {
            var bar = tabs[index].NavigationBar;
            bar.StandardAppearance = navigationAppearance;
            bar.ScrollEdgeAppearance = navigationAppearance;
            bar.CompactAppearance = navigationAppearance;
            bar.TintColor = PrayerTheme.Accent;
            var title = titles[index];
            screens[index].Title = title;
            tabs[index].TabBarItem = new UITabBarItem(title, UIImage.GetSystemImage(icons[index]), index)
            {
                AccessibilityLabel = title
            };
        }
        // iOS measures these titles when attaching the tab items.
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
        var titles = TabTitles();
        var titlesChanged = false;
        for (var index = 0; index < screens.Length; index++)
        {
            var item = tabs[index].TabBarItem;
            var title = titles[index];
            if (item.Title != title)
            {
                screens[index].Title = title;
                item.Title = title;
                item.AccessibilityLabel = title;
                titlesChanged = true;
            }
            screens[index].Refresh();
        }
        if (titlesChanged)
        {
            TabBar.SetNeedsLayout();
            TabBar.LayoutIfNeeded();
        }
    }

    private string[] TabTitles() =>
        [state.Text("I dag", "Today"), state.Text("Kalender", "Calendar"), "Qiblah", state.Text("Indstillinger", "Settings")];
}
