using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Application.Calendars;
using Domain.Models;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private TextView nextName = null!;
    private TextView nextTime = null!;
    private TextView countdown = null!;
    private Button nextHelp = null!;
    private int todayColumns;
    private LinearLayout todayTimes = null!;
    private PrayerEvent? nextPrayer;
    private DateTimeOffset refreshPrayerAt;
    private DateTimeOffset lastTodayClock;

    private string AsrMethod => hanafi ? "Hanafi" : "Standard";

    private void RenderToday()
    {
        if (!HasSelectedPlace)
        {
            AddFullAdhanPlayback();
            RenderLocationRequired();
            return;
        }

        var now = clock.NowIn(place.TimeZoneId);
        var date = DateOnly.FromDateTime(now.Date);
        AddHeading(place.Name, Capitalize(date.ToString(T("dddd d. MMMM yyyy", "dddd d MMMM yyyy"), UiCulture)));
        AddFullAdhanPlayback();
        if (preferences.GetBoolean(PrayerPreferences.FoundByLocationKey, false))
        {
            content.AddView(Label(T("Valgt via placering", "Selected using your location"), 12, Accent), MatchWidth(bottom: 8));
        }
        AddLocationPanel();

        var hero = Panel(AccentSurface, AccentOutline, 22);
        var heroBackground = new GradientDrawable(GradientDrawable.Orientation.TlBr,
            [Color.ParseColor("#244337").ToArgb(), Color.ParseColor("#25271B").ToArgb()]);
        heroBackground.SetCornerRadius(Dp(22));
        heroBackground.SetStroke(Dp(1), AccentOutline);
        hero.Background = heroBackground;
        hero.SetPadding(Dp(16), Dp(14), Dp(16), Dp(15));
        hero.AddView(Label(T("Næste bøn", "Next prayer"), 14, Accent, bold: true, heading: true), MatchWidth());
        var headingRow = new LinearLayout(this);
        headingRow.SetGravity(GravityFlags.CenterVertical);
        nextName = Label("", 29, Text, bold: true);
        headingRow.AddView(nextName, new LinearLayout.LayoutParams(0, -2, 1));
        nextTime = Label("", 36, Accent, bold: true);
        nextTime.FontFeatureSettings = "tnum";
        headingRow.AddView(nextTime, new LinearLayout.LayoutParams(-2, -2) { LeftMargin = Dp(8) });
        hero.AddView(headingRow, MatchWidth(top: 2));
        countdown = Label("", 14, Text);
        countdown.FontFeatureSettings = "tnum";
        hero.AddView(countdown, MatchWidth(top: 2));
        nextHelp = ActionButton(T("Læs om manglende tider", "About unavailable times"), OpenSolarEventHelp);
        hero.AddView(nextHelp, MatchWidth(top: 6));
        content.AddView(hero, MatchWidth(top: 2));
        AddSectionTitle(T("Dagens tider", "Today’s times"));
        todayTimes = new LinearLayout(this) { Orientation = Orientation.Vertical };
        content.AddView(todayTimes, MatchWidth());
        todayColumns = 3;
        RefreshTodayTimes(now);
        RenderCountdown(now);
        AfterLayout(todayTimes, () =>
        {
            var minimum = TodayTileWidth();
            var fit = Math.Max(1, (todayTimes.Width + Dp(6)) / (minimum + Dp(6)));
            var columns = fit >= 6 ? 6 : fit >= 3 ? 3 : fit;
            if (screen == Screen.Today && columns != todayColumns)
            {
                todayColumns = columns;
                RefreshTodayTimes(clock.NowIn(place.TimeZoneId));
            }
        });
        content.AddView(ActionButton(T("Se månedskalenderen", "View monthly timetable"), OpenTodayInCalendar), MatchWidth(top: 12));
        content.AddView(Label($"{(place.CountryCode == "DK" ? T("Dansk lokal tid", "Local time in Denmark") : place.TimeZoneId)}   ·   Asr {AsrMethod}", 13, Muted), MatchWidth(top: 10));
    }

    private void AddFullAdhanPlayback()
    {
        if (adhanPlaybackOffered && AdhanSoundProvider.RecordingsAvailable(this))
        {
            content.AddView(AdhanPlaybackButton(full: true), MatchWidth(bottom: 9));
        }
    }

    private void RefreshTodayTimes(DateTimeOffset now)
    {
        var (current, next, refreshAt) = schedule.Status(now, hanafi);
        nextPrayer = next;
        refreshPrayerAt = refreshAt;
        lastTodayClock = now;
        nextName.Text = nextPrayer is null ? T("Næste bønnetid er ikke tilgængelig", "Next prayer time unavailable")
            : nextPrayer.StartsAt?.Date > now.Date ? T($"{nextPrayer.Name} i morgen", $"{nextPrayer.Name} tomorrow") : nextPrayer.Name;
        nextName.TextSize = nextPrayer is null ? 18 : 29;
        nextTime.Text = nextPrayer?.Time;
        nextTime.Visibility = nextPrayer is null ? ViewStates.Gone : ViewStates.Visible;
        nextHelp.Visibility = nextPrayer is null ? ViewStates.Visible : ViewStates.Gone;
        countdown.Visibility = nextPrayer is null ? ViewStates.Gone : ViewStates.Visible;

        var day = Day(DateOnly.FromDateTime(now.Date));
        var times = PrayerDay.Events(day, hanafi).ToList();
        times.Insert(1, new PrayerEvent("Solopgang", PrayerDay.AvailableSunrise(day)));

        todayTimes.RemoveAllViews();
        foreach (var rowTimes in times.Chunk(todayColumns))
        {
            var row = new LinearLayout(this) { BaselineAligned = false };
            foreach (var prayer in rowTimes)
            {
                var active = PrayerDay.CurrentForTodayTile(prayer, current);
                var displayed = active ?? prayer;
                var isCurrent = active is not null;
                var isNext = prayer == next;
                var tile = Panel(isCurrent ? CurrentSurface : isNext ? AccentSurface : Surface,
                    isCurrent ? CurrentOutline : isNext ? AccentOutline : Outline, 12);
                tile.SetMinimumHeight(Dp(79));
                tile.SetPadding(Dp(8), Dp(7), Dp(8), Dp(6));
                var caption = isCurrent
                    ? displayed.StartsAt?.Date < day.Date ? T("Nu · I går", "Now · Yesterday") : T("Nu", "Now")
                    : isNext ? T("Næste", "Next") : displayed.Time is null ? T("Ikke tilgængelig", "Time unavailable") :
                        displayed.StartsAt?.Date > day.Date ? T("Næste døgn", "Next day") : null;
                var tint = isCurrent ? CurrentAccent : isNext ? Accent : Muted;
                tile.AddView(Label(prayer.Name == "Solopgang" ? T("Solopgang", "Sunrise") : prayer.Name, 13, tint, bold: isCurrent || isNext), MatchWidth());
                var time = Label(displayed.Time ?? "—", 22, prayer.Name == "Solopgang" ? Muted : Text, bold: true);
                time.FontFeatureSettings = "tnum";
                tile.AddView(time, MatchWidth());
                if (caption is not null)
                {
                    tile.AddView(Label(caption, 10, tint, bold: isCurrent || isNext), MatchWidth());
                }
                if (displayed != prayer)
                {
                    var dayLabel = prayer.StartsAt?.Date > day.Date ? T("Næste døgn", "Next day") : T("I dag", "Today");
                    var scheduledTime = prayer.Time ?? T("Ukendt", "Unavailable");
                    tile.AddView(Label($"{dayLabel} {scheduledTime}", 10, Muted), MatchWidth());
                }
                row.AddView(tile, new LinearLayout.LayoutParams(0, -1, 1) { RightMargin = Dp(prayer == rowTimes[^1] ? 0 : 6) });
            }
            todayTimes.AddView(row, MatchWidth(bottom: 6));
        }
        if (day.HasUnavailableTimes)
        {
            todayTimes.AddView(ActionButton(T("Læs om manglende tider", "About unavailable times"), OpenSolarEventHelp), MatchWidth());
        }
    }

    private int TodayTileWidth()
    {
        using var name = Label("", 13, Text);
        using var time = Label("", 22, Text, bold: true);
        return (int)Math.Ceiling(Math.Max(name.Paint!.MeasureText(T("Solopgang", "Sunrise")),
            time.Paint!.MeasureText("00:00"))) + Dp(18);
    }

    private void RenderCountdown(DateTimeOffset now)
    {
        if (nextPrayer?.StartsAt is not { } startsAt)
        {
            return;
        }

        var seconds = Math.Max(0, (int)Math.Ceiling((startsAt - now).TotalSeconds));
        var hours = seconds / 3600;
        var minutes = seconds / 60 % 60;
        var duration = hours > 0 ? T($"{hours} t. {minutes} min. {seconds % 60} sek.", $"{hours} hr {minutes} min {seconds % 60} sec") :
            minutes > 0 ? T($"{minutes} min. {seconds % 60} sek.", $"{minutes} min {seconds % 60} sec") : T($"{seconds} sek.", $"{seconds} sec");
        countdown.Text = T($"Om {duration}", $"In {duration}");
    }

    private LinearLayout BuildPrayerTimes(DailyPrayerTimes day)
    {
        var panel = Panel(Surface, Outline);
        var prayers = PrayerDay.Events(day, hanafi).ToList();
        prayers.Insert(1, new PrayerEvent(T("Solopgang", "Sunrise"), PrayerDay.AvailableSunrise(day)));
        for (var i = 0; i < prayers.Count; i++)
        {
            var prayer = prayers[i];
            if (i > 0)
            {
                panel.AddView(Divider());
            }
            var note = prayer.StartsAt is null ? T("Ikke tilgængelig", "Time unavailable") :
                prayer.StartsAt.Value.Date > day.Date ? T("Næste døgn", "Next day") : null;
            AddPrayerRow(panel, prayer.Name, prayer.Time ?? "—", note, secondary: i == 1);
        }
        if (day.HasUnavailableTimes)
        {
            panel.AddView(Divider());
            var explanation = ActionButton(T("Læs om manglende tider", "About unavailable times"), OpenSolarEventHelp);
            var spacing = MatchWidth(top: 8, bottom: 8);
            spacing.LeftMargin = Dp(12);
            spacing.RightMargin = Dp(12);
            panel.AddView(explanation, spacing);
        }
        return panel;
    }

    private void AddPrayerRow(LinearLayout panel, string name, string time, string? note, bool secondary = false)
    {
        var row = new LinearLayout(this);
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(Dp(45));
        row.SetPadding(Dp(14), Dp(5), Dp(14), Dp(5));
        var detail = new LinearLayout(this) { Orientation = Orientation.Vertical };
        detail.AddView(Label(name, 15, secondary ? Muted : Text, bold: !secondary), MatchWidth());
        if (note is not null)
        {
            detail.AddView(Label(note, 12, Muted), MatchWidth());
        }
        row.AddView(detail, new LinearLayout.LayoutParams(0, -2, 1) { RightMargin = Dp(8) });
        var value = Label(time, 18, secondary ? Muted : Text, bold: !secondary);
        value.FontFeatureSettings = "tnum";
        row.AddView(value, new LinearLayout.LayoutParams(-2, -2));
        panel.AddView(row, MatchWidth());
    }
}
