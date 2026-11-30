using System.Globalization;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Application.Calendars;
using Calculation;
using Domain.Models;
using Color = Android.Graphics.Color;
using ColorStateList = Android.Content.Res.ColorStateList;

namespace SalahTimes.AndroidApp;

[Activity(Exported = true, MainLauncher = true)]
public sealed partial class MainActivity : Activity, ISharedPreferencesOnSharedPreferenceChangeListener
{
    private enum Screen { Today, Calendar, Settings, Places, Method, Qiblah, QiblahPlaces }

    private static readonly Color Background = Color.ParseColor("#101917");
    private static readonly Color Surface = Color.ParseColor("#182622");
    private static readonly Color Outline = Color.ParseColor("#35483F");
    private static readonly Color Text = Color.ParseColor("#F6F0E7");
    private static readonly Color Muted = Color.ParseColor("#B0C2B8");
    private static readonly Color Accent = Color.ParseColor("#FFDA87");
    private static readonly Color AccentSurface = Color.ParseColor("#362E20");
    private static readonly Color AccentOutline = Color.ParseColor("#8D7447");
    private static readonly Color CurrentAccent = Color.ParseColor("#A7E5CE");
    private static readonly Color CurrentSurface = Color.ParseColor("#224337");
    private static readonly Color CurrentOutline = Color.ParseColor("#598D79");

    private readonly DanishTime clock = new(TimeProvider.System);
    private LocalPrayerSchedule schedule = null!;
    private readonly Handler handler = new(Looper.MainLooper!);
    private Java.Lang.Runnable tick = null!;
    private ISharedPreferences preferences = null!;
    private PrayerPlaceDirectory places = null!;
    private PrayerCity place = PrayerCities.Default;
    private bool hanafi;
    private bool foreground;
    private Screen screen;
    private Screen returnScreen;
    private int returnScrollPosition;
    private bool solarEventHelp;
    private DateOnly displayedToday;
    private DateOnly selectedDate;

    private LinearLayout root = null!;
    private LinearLayout content = null!;
    private ScrollView scroll = null!;
    private EditText? placeSearch;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        places = PrayerPreferences.Places(this);
        preferences = PrayerPreferences.Open(this);
        language = new AppLanguage(preferences);
        loadedPlaceId = preferences.GetString(PrayerPreferences.PlaceKey, null);
        place = PrayerPreferences.SelectedPlace(this, preferences);
        hanafi = preferences.GetBoolean(PrayerPreferences.HanafiKey, false);
        schedule = new LocalPrayerSchedule(place, PrayerPreferences.Angles(preferences));
        var today = DateOnly.FromDateTime(clock.NowIn(place.TimeZoneId).Date);
        selectedDate = today;
        if (savedInstanceState is not null)
        {
            screen = (Screen)savedInstanceState.GetInt("screen");
            returnScreen = (Screen)savedInstanceState.GetInt("return-screen");
            returnScrollPosition = savedInstanceState.GetInt("return-scroll");
            solarEventHelp = savedInstanceState.GetBoolean("solar-event-help");
            qiblahWantsDevice = savedInstanceState.GetBoolean("qiblah-use-device");
            adhanPlaybackOffered = savedInstanceState.GetBoolean("adhan-playback-offered");
            if (DateOnly.TryParseExact(savedInstanceState.GetString("month"), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var savedMonth) &&
                savedMonth >= FirstCalendarMonth && savedMonth <= LastCalendarMonth)
            {
                selectedDate = DateOnly.TryParseExact(savedInstanceState.GetString("day"), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var savedDay) && MonthOf(savedDay) == savedMonth
                    ? savedDay : DefaultCalendarDate(savedMonth, today);
            }
        }

        tick = new Java.Lang.Runnable(UpdateClock);
        root = new SafeArea(this) { Orientation = Orientation.Vertical };
        root.SetBackgroundColor(Background);
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(35))
        {
            Window?.SetDecorFitsSystemWindows(false);
        }
        Window?.SetSoftInputMode(SoftInput.AdjustResize);
        SetContentView(root);
        var openedAdhan = ReadAdhanNotification(Intent);
        if (openedAdhan)
        {
            screen = Screen.Today;
        }
        Show(screen, scrollPosition: openedAdhan ? null : savedInstanceState?.GetInt("scroll-position"));
        if (placeSearch is { } input && savedInstanceState?.GetString("place-query") is { Length: > 0 } query)
        {
            // TextChanged rebuilds the results before the saved scroll position is applied after layout.
            input.Text = query;
            input.SetSelection(query.Length);
        }
    }

    protected override void OnStart()
    {
        base.OnStart();
        foreground = true;
        preferences.RegisterOnSharedPreferenceChangeListener(this);
        LoadBackgroundPlace();
        UpdateClock();
    }

    protected override void OnResume()
    {
        base.OnResume();
        qiblahResumed = true;
        RefreshPrayerNotificationSettings();
        if (screen == Screen.Qiblah)
        {
            StartQiblahTracking();
        }
        else
        {
            TryAutomaticLocation();
        }
    }

    protected override void OnPause()
    {
        qiblahResumed = false;
        StopQiblahTracking();
        StopAdhanPlayback();
        base.OnPause();
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (ReadAdhanNotification(intent))
        {
            HideKeyboard();
            Show(Screen.Today);
        }
    }

    protected override void OnStop()
    {
        foreground = false;
        preferences.UnregisterOnSharedPreferenceChangeListener(this);
        handler.RemoveCallbacks(tick);
        PauseLocationLookup();
        base.OnStop();
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutInt("screen", (int)screen);
        outState.PutInt("return-screen", (int)returnScreen);
        outState.PutInt("return-scroll", returnScrollPosition);
        outState.PutBoolean("solar-event-help", solarEventHelp);
        outState.PutBoolean("qiblah-use-device", qiblahWantsDevice);
        outState.PutBoolean("adhan-playback-offered", adhanPlaybackOffered);
        outState.PutInt("scroll-position", scroll.ScrollY);
        outState.PutString("place-query", placeSearch?.Text);
        outState.PutString("month", MonthOf(selectedDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        outState.PutString("day", selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        base.OnSaveInstanceState(outState);
    }

    public override void OnBackPressed()
    {
        if (screen == Screen.QiblahPlaces)
        {
            HideKeyboard();
            Show(Screen.Qiblah, scrollPosition: returnScrollPosition);
        }
        else if (screen is Screen.Places or Screen.Method)
        {
            if (screen == Screen.Places)
            {
                CancelLocationLookup();
            }
            HideKeyboard();
            Show(returnScreen, scrollPosition: returnScrollPosition);
        }
        else if (screen != Screen.Today)
        {
            Show(Screen.Today);
        }
        else
        {
            Finish();
        }
    }

    private void Show(Screen target, bool focusCalendarDate = false, int? scrollPosition = null)
    {
        if (target != screen)
        {
            StopAdhanPlayback();
            if (screen == Screen.Qiblah)
            {
                StopQiblahTracking();
            }
            if (target == Screen.Qiblah)
            {
                CancelLocationLookup();
            }
        }
        screen = target;
        locationPanel = null;
        placeSearch = null;
        root.RemoveAllViews();
        root.AddView(BuildHeader(), MatchWidth());
        scroll = new ScrollView(this) { FillViewport = true };
        content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var sideInset = Dp(screen == Screen.Calendar && HasSelectedPlace ? 8 : 20);
        content.SetPadding(sideInset, Dp(8), sideInset, Dp(24));
        scroll.AddView(content, new ScrollView.LayoutParams(-1, -2));
        root.AddView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        displayedToday = DateOnly.FromDateTime(clock.NowIn(place.TimeZoneId).Date);

        switch (screen)
        {
            case Screen.Today: RenderToday(); break;
            case Screen.Calendar: RenderCalendar(focusCalendarDate); break;
            case Screen.Settings: RenderSettings(); break;
            case Screen.Places: RenderPlaces(); break;
            case Screen.Method: RenderMethod(); break;
            case Screen.Qiblah: RenderQiblah(); break;
            case Screen.QiblahPlaces: RenderQiblahPlaces(); break;
        }

        if (screen is Screen.Today or Screen.Calendar or Screen.Qiblah or Screen.Settings)
        {
            root.AddView(BuildNavigation(), MatchWidth());
        }
        if (scrollPosition is { } position)
        {
            var currentScroll = scroll;
            AfterLayout(currentScroll, () => currentScroll.ScrollTo(0, position));
        }
    }

    private static void AfterLayout(View view, Action action)
    {
        var observer = view.ViewTreeObserver;
        if (observer is not { IsAlive: true })
        {
            view.Post(action);
            return;
        }

        EventHandler? listener = null;
        listener = (_, _) =>
        {
            if ((observer.IsAlive ? observer : view.ViewTreeObserver) is { } current)
            {
                current.GlobalLayout -= listener;
            }
            action();
        };
        observer.GlobalLayout += listener;
    }

    private View BuildHeader()
    {
        var row = new LinearLayout(this);
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(Dp(20), Dp(8), Dp(20), Dp(8));
        if (screen is Screen.Places or Screen.Method or Screen.QiblahPlaces)
        {
            row.AddView(ActionButton(T("‹ Tilbage", "‹ Back"), () => OnBackPressed(), description: T("Tilbage", "Back")), new LinearLayout.LayoutParams(-2, -2));
            return row;
        }

        var icon = new ImageView(this) { ImportantForAccessibility = ImportantForAccessibility.No };
        icon.SetImageResource(Resource.Drawable.app_icon);
        row.AddView(icon, new LinearLayout.LayoutParams(Dp(32), Dp(32)) { RightMargin = Dp(9) });
        var brand = Label(screen == Screen.Calendar ? T("Kalender", "Calendar") : "Salah Times", 16, Text, bold: true);
        row.AddView(brand, new LinearLayout.LayoutParams(0, -2, 1));
        if (screen is Screen.Today or Screen.Calendar)
        {
            row.AddView(ActionButton(T("Skift sted", "Change location"), OpenPlaces), new LinearLayout.LayoutParams(-2, -2) { LeftMargin = Dp(8) });
        }
        return row;
    }

    private View BuildNavigation()
    {
        var band = new LinearLayout(this) { Orientation = Orientation.Vertical };
        band.SetBackgroundColor(Surface);
        band.AddView(Divider());
        var row = new LinearLayout(this);
        row.SetPadding(Dp(12), Dp(4), Dp(12), Dp(4));
        row.AddView(NavigationTab(Screen.Today, T("I dag", "Today"), Resource.Drawable.nav_today), new LinearLayout.LayoutParams(0, -2, 1));
        row.AddView(NavigationTab(Screen.Calendar, T("Kalender", "Calendar"), Resource.Drawable.nav_calendar), new LinearLayout.LayoutParams(0, -2, 1));
        row.AddView(NavigationTab(Screen.Qiblah, "Qiblah", Resource.Drawable.nav_qiblah), new LinearLayout.LayoutParams(0, -2, 1));
        row.AddView(NavigationTab(Screen.Settings, T("Indstillinger", "Settings"), Resource.Drawable.nav_settings), new LinearLayout.LayoutParams(0, -2, 1));
        band.AddView(row, MatchWidth());
        return band;
    }

    private LinearLayout NavigationTab(Screen target, string text, int iconResource)
    {
        var selected = screen == target;
        var tab = new LinearLayout(this)
        {
            Orientation = Orientation.Vertical,
            Focusable = true, Selected = selected, ContentDescription = text
        };
        tab.SetGravity(GravityFlags.Center);
        tab.SetPadding(Dp(3), Dp(5), Dp(3), Dp(4));
        tab.SetMinimumHeight(Dp(56));
        tab.Background = Pressable(selected ? AccentSurface : Surface, 15);
        var icon = new ImageView(this) { ImportantForAccessibility = ImportantForAccessibility.No };
        icon.SetImageResource(iconResource);
        icon.SetColorFilter(selected ? Accent : Muted);
        tab.AddView(icon, new LinearLayout.LayoutParams(Dp(20), Dp(20)));
        var label = Label(text, 11, selected ? Accent : Muted, bold: selected);
        label.ImportantForAccessibility = ImportantForAccessibility.No;
        label.Gravity = GravityFlags.Center;
        tab.AddView(label, MatchWidth(top: 3));
        tab.Click += (_, _) => { if (screen != target) Show(target); };
        return tab;
    }

    private void UpdateClock()
    {
        if (!foreground)
        {
            return;
        }

        var now = clock.NowIn(place.TimeZoneId);
        var today = DateOnly.FromDateTime(now.Date);
        if (today != displayedToday && screen is Screen.Today or Screen.Calendar)
        {
            if (selectedDate == displayedToday)
            {
                selectedDate = today;
            }
            Show(screen, scrollPosition: scroll.ScrollY);
        }
        else if (screen == Screen.Today && HasSelectedPlace)
        {
            if (LocalPrayerSchedule.ShouldRefreshStatus(now, lastTodayClock, refreshPrayerAt))
            {
                RefreshTodayTimes(now);
            }
            else
            {
                lastTodayClock = now;
            }
            RenderCountdown(now);
        }

        handler.PostDelayed(tick, 1000 - now.Millisecond);
    }

    private DailyPrayerTimes Day(DateOnly date) => schedule.Day(date);

    private void OpenPlaces()
    {
        CancelLocationLookup();
        returnScreen = screen;
        returnScrollPosition = scroll.ScrollY;
        Show(Screen.Places);
    }

    private void OpenMethod() => ShowMethod(showSolarEventHelp: false);

    private void OpenSolarEventHelp() => ShowMethod(showSolarEventHelp: true);

    private void ShowMethod(bool showSolarEventHelp)
    {
        solarEventHelp = showSolarEventHelp;
        returnScreen = screen;
        returnScrollPosition = scroll.ScrollY;
        Show(Screen.Method);
    }

    private void HideKeyboard()
    {
        if (GetSystemService(InputMethodService) is InputMethodManager service && CurrentFocus?.WindowToken is { } token)
        {
            service.HideSoftInputFromWindow(token, HideSoftInputFlags.None);
        }
    }

    private int Dp(float value) => (int)Math.Round(value * Resources!.DisplayMetrics!.Density);

    private LinearLayout.LayoutParams MatchWidth(int top = 0, int bottom = 0) =>
        new(-1, -2) { TopMargin = Dp(top), BottomMargin = Dp(bottom) };

    private TextView Label(string text, float size, Color color, bool bold = false, bool heading = false)
    {
        var view = new TextView(this) { Text = text, TextSize = size };
        if (heading && OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            view.AccessibilityHeading = true;
        }
        view.SetTextColor(color);
        if (bold)
        {
            view.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        }
        return view;
    }

    private void AddHeading(string text, string? description = null)
    {
        content.AddView(Label(text, 31, Text, bold: true, heading: true), MatchWidth(bottom: 4));
        if (description is not null)
        {
            content.AddView(Label(description, 14, Muted), MatchWidth(bottom: 14));
        }
    }

    private void AddSectionTitle(string text, int top = 18) =>
        content.AddView(Label(text, 17, Text, bold: true, heading: true), MatchWidth(top: top, bottom: 8));

    private GradientDrawable Rounded(Color color, int radius, Color? stroke = null)
    {
        var background = new GradientDrawable();
        background.SetColor(color);
        background.SetCornerRadius(Dp(radius));
        if (stroke is { } border)
        {
            background.SetStroke(Dp(1), border);
        }
        return background;
    }

    private RippleDrawable Pressable(Color color, int radius, Color? stroke = null) =>
        new(ColorStateList.ValueOf(Color.Argb(35, 245, 206, 120)), Rounded(color, radius, stroke), null);

    private LinearLayout Panel(Color color, Color stroke, int radius = 18)
    {
        var panel = new LinearLayout(this) { Orientation = Orientation.Vertical };
        panel.Background = Rounded(color, radius, stroke);
        return panel;
    }

    private Button ActionButton(string title, Action? action = null, bool selected = false, string? description = null)
    {
        var button = new Button(this)
        {
            Text = title, TextSize = 14, Gravity = GravityFlags.Center,
            BackgroundTintList = null, Selected = selected
        };
        button.SetAllCaps(false);
        button.SetMinimumWidth(0);
        button.SetMinimumHeight(Dp(48));
        button.SetPadding(Dp(12), Dp(5), Dp(12), Dp(5));
        button.SetTextColor(selected ? Accent : Text);
        button.SetTypeface(Typeface.Default, TypefaceStyle.Bold);
        button.Background = Pressable(selected ? AccentSurface : Surface, 13, selected ? AccentOutline : Outline);
        if (description is not null)
        {
            button.ContentDescription = description;
        }
        if (action is not null)
        {
            button.Click += (_, _) => action();
        }
        return button;
    }

    private View Divider()
    {
        var line = new View(this) { LayoutParameters = new LinearLayout.LayoutParams(-1, Dp(1)) };
        line.SetBackgroundColor(Outline);
        return line;
    }

    private static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);

    private string Capitalize(string text) => char.ToUpper(text[0], UiCulture) + text[1..];

    private sealed class SafeArea(Context context) : LinearLayout(context)
    {
        public override WindowInsets? OnApplyWindowInsets(WindowInsets? insets)
        {
            if (insets is not null && OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                var keyboard = insets.GetInsets(WindowInsets.Type.Ime());
                SetPadding(bars.Left, bars.Top, bars.Right, Math.Max(bars.Bottom, keyboard.Bottom));
            }
            return base.OnApplyWindowInsets(insets);
        }
    }
}
