using Application.Calendars;
using Calculation;
using CoreGraphics;
using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal sealed class TodayViewController(PrayerAppState state, Action openMonthlyTimetable) : PrayerViewController(state)
{
    private PrayerPanel hero = null!;
    private UILabel dateLabel = null!;
    private UILabel countdown = null!;
    private UILabel nextHeading = null!;
    private UILabel nextName = null!;
    private UILabel nextTime = null!;
    private UILabel unavailableTimes = null!;
    private UIStackView headline = null!;
    private UIStackView grid = null!;
    private PrayerTile[] tiles = [];
    private int gridColumns;
    private int spokenMinutes = -1;
    private DateTimeOffset refreshAt;
    private DateTimeOffset lastObserved;
    private PrayerEvent? next;
    private NSTimer? timer;
    private string? openedAdhanPrayer;
    private UIButton? playAdhan;
    private UILabel? adhanStatus;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        State.AdhanAudio.Changed += UpdateAdhanControl;
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        NavigationController?.SetNavigationBarHidden(true, animated);
        Refresh();
        timer ??= NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(1), _ => UpdateClock());
    }

    public override void ViewWillDisappear(bool animated)
    {
        State.AdhanAudio.Stop(AdhanClip.Full);
        base.ViewWillDisappear(animated);
        NavigationController?.SetNavigationBarHidden(false, animated);
    }

    public override void ViewDidDisappear(bool animated)
    {
        timer?.Invalidate();
        timer?.Dispose();
        timer = null;
        base.ViewDidDisappear(animated);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            State.AdhanAudio.Changed -= UpdateAdhanControl;
        }
        base.Dispose(disposing);
    }

    internal void ShowAdhan(string prayerName)
    {
        State.AdhanAudio.Stop(AdhanClip.Full);
        openedAdhanPrayer = prayerName;
        Refresh();
        if (IsViewLoaded && Content.Superview is UIScrollView scroll)
        {
            scroll.SetContentOffset(new CGPoint(0, -scroll.AdjustedContentInset.Top), animated: false);
        }
    }

    protected override void Render()
    {
        Content.Spacing = 14;
        var place = PlaceHeader(prominent: true);
        dateLabel = MutedLabel("", UIFontTextStyle.Subheadline);
        place.AddArrangedSubview(dateLabel);
        Content.AddArrangedSubview(place);
        if (openedAdhanPrayer is { } prayer)
        {
            AddAdhanPlayback(prayer);
        }
        AddNextPrayer();

        var schedule = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 6 };
        var title = DisplayLabel(T("Dagens tider", "Today’s times"), 18, UIFontWeight.Bold, PrayerTheme.Text);
        title.AccessibilityTraits |= UIAccessibilityTrait.Header;
        schedule.AddArrangedSubview(title);
        grid = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 6 };
        schedule.AddArrangedSubview(grid);
        unavailableTimes = UnavailableTimesNote();
        schedule.AddArrangedSubview(unavailableTimes);
        Content.AddArrangedSubview(schedule);
        var calendarAction = ActionRows(RowButton(T("Se månedskalenderen", "View monthly timetable"), openMonthlyTimetable));
        Content.AddArrangedSubview(calendarAction);
        Content.SetCustomSpacing(8, calendarAction);
        Content.AddArrangedSubview(MutedLabel($"{LocationTimeLabel} · Asr {(State.Hanafi ? "Hanafi" : "Standard")}"));

        tiles = [];
        gridColumns = 0;
        UpdateSchedule(State.Now);
    }

    private void AddAdhanPlayback(string prayer)
    {
        var heading = Heading($"Adhan · {prayer}");
        if (!State.AdhanAudio.Available)
        {
            Content.AddArrangedSubview(Card(heading,
                MutedLabel(T("Adhan-optagelsen er ikke tilgængelig.", "The Adhan recording is unavailable."))));
            return;
        }
        playAdhan = RowButton(T("Afspil hele adhan", "Play full Adhan"), ToggleAdhan, "speaker.wave.2");
        adhanStatus = MutedLabel(string.Empty);
        adhanStatus.Hidden = true;
        Content.AddArrangedSubview(Card(heading, playAdhan, adhanStatus));
        UpdateAdhanControl();
    }

    private void ToggleAdhan()
    {
        adhanStatus!.Hidden = true;
        if (State.AdhanAudio.IsPlaying(AdhanClip.Full))
        {
            State.AdhanAudio.Stop();
        }
        else if (!State.AdhanAudio.Play(AdhanClip.Full))
        {
            adhanStatus.Text = T("Adhan kunne ikke afspilles.", "The Adhan could not be played.");
            adhanStatus.Hidden = false;
        }
    }

    private void UpdateAdhanControl()
    {
        if (playAdhan is { Configuration: { } configuration } button)
        {
            configuration.Title = State.AdhanAudio.IsPlaying(AdhanClip.Full)
                ? T("Stop adhan", "Stop Adhan") : T("Afspil hele adhan", "Play full Adhan");
            button.Configuration = configuration;
        }
    }

    private void AddNextPrayer()
    {
        nextHeading = DisplayLabel("", 15, UIFontWeight.Semibold, PrayerTheme.Accent);
        hero = new PrayerPanel(PrayerTheme.CurrentSurface, PrayerTheme.AccentOutline, 22, 16, nextPrayer: true)
        {
            Spacing = 3, DirectionalLayoutMargins = new NSDirectionalEdgeInsets(14, 16, 15, 16),
            IsAccessibilityElement = true,
            AccessibilityTraits = UIAccessibilityTrait.Header | UIAccessibilityTrait.StaticText
        };
        hero.AddArrangedSubview(nextHeading);
        nextName = DisplayLabel("", 29, UIFontWeight.Bold, PrayerTheme.Text);
        nextTime = DisplayLabel("", 36, UIFontWeight.Bold, PrayerTheme.Accent, digits: true);
        nextTime.Lines = 1;
        nextTime.AdjustsFontSizeToFitWidth = true;
        nextTime.MinimumScaleFactor = 0.5f;
        nextTime.SetContentHuggingPriority((float)UILayoutPriority.DefaultHigh, UILayoutConstraintAxis.Horizontal);
        headline = new UIStackView([nextName, nextTime])
        {
            Axis = UILayoutConstraintAxis.Horizontal, Alignment = UIStackViewAlignment.FirstBaseline, Spacing = 8
        };
        hero.AddArrangedSubview(headline);
        countdown = DisplayLabel("", 15, UIFontWeight.Regular, PrayerTheme.Text, digits: true);
        hero.AddArrangedSubview(countdown);
        Content.AddArrangedSubview(hero);
    }

    private void UpdateSchedule(DateTimeOffset now)
    {
        // Keep the hero and tiles in place so VoiceOver focus survives prayer and date boundaries.
        var (current, upcoming, refresh) = State.Schedule.Status(now, State.Hanafi);
        next = upcoming;
        refreshAt = refresh;
        lastObserved = now;
        var date = DateOnly.FromDateTime(now.Date);
        var dateText = DateText(date);
        dateLabel.Text = char.ToUpper(dateText[0], State.Culture) + dateText[1..];
        var heading = T("Næste bøn", "Next prayer");
        var tomorrow = next?.StartsAt?.Date > now.Date ? T("I morgen", "Tomorrow") : null;
        nextHeading.Text = heading;
        nextName.Font = UIFontMetrics.DefaultMetrics.GetScaledFont(UIFont.SystemFontOfSize(next is null ? 18 : 29, UIFontWeight.Bold)!);
        var name = next?.Name ?? T("Næste bønnetid er ikke tilgængelig", "Next prayer time unavailable");
        nextName.Text = tomorrow is null ? name : T($"{name} i morgen", $"{name} tomorrow");
        nextTime.Text = next?.Time ?? "";
        nextTime.Hidden = next?.Time is null;
        hero.AccessibilityLabel = next is null ? name
            : string.Join(", ", new[] { heading, name, next.Time, tomorrow }.OfType<string>());
        spokenMinutes = -1;
        UpdateCountdown(now);

        var day = State.Schedule.Day(date);
        var events = DailyEvents(day);
        if (tiles.Length == 0)
        {
            tiles = events.Select((_, index) => CreateTile(sunrise: index == 1)).ToArray();
            ArrangeGrid(3);
        }
        for (var index = 0; index < tiles.Length; index++)
        {
            var prayer = events[index];
            UpdateTile(tiles[index], prayer, day.Date, PrayerDay.CurrentForTodayTile(prayer, current), prayer == next);
        }
        unavailableTimes.Hidden = !day.HasUnavailableTimes;
    }

    private PrayerTile CreateTile(bool sunrise)
    {
        var tile = new PrayerPanel(PrayerTheme.Surface, PrayerTheme.Outline, 12, 8)
        {
            Spacing = 2, DirectionalLayoutMargins = new NSDirectionalEdgeInsets(7, 8, 6, 8),
            IsAccessibilityElement = true, AccessibilityTraits = UIAccessibilityTrait.StaticText
        };
        tile.HeightAnchor.ConstraintGreaterThanOrEqualTo(79).Active = true;
        var name = Label("", UIFontTextStyle.Footnote);
        tile.AddArrangedSubview(name);
        var time = DisplayLabel("", 22, UIFontWeight.Bold, sunrise ? PrayerTheme.Muted : PrayerTheme.Text, digits: true);
        tile.AddArrangedSubview(time);
        var note = Label("", UIFontTextStyle.Caption1);
        tile.AddArrangedSubview(note);
        var scheduledTime = MutedLabel("", UIFontTextStyle.Caption1);
        tile.AddArrangedSubview(scheduledTime);
        tile.AddArrangedSubview(new UIView());
        return new PrayerTile(tile, name, time, note, scheduledTime);
    }

    private void UpdateTile(PrayerTile tile, PrayerEvent prayer, DateTime date, PrayerEvent? active, bool upcoming)
    {
        var displayed = active ?? prayer;
        var current = active is not null;
        var tint = current ? PrayerTheme.CurrentAccent : upcoming ? PrayerTheme.Accent : PrayerTheme.Muted;
        tile.Panel.UpdateAppearance(current ? PrayerTheme.CurrentSurface : upcoming ? PrayerTheme.AccentSurface : PrayerTheme.Surface,
            current ? PrayerTheme.CurrentOutline : upcoming ? PrayerTheme.AccentOutline : PrayerTheme.Outline);
        var weight = current || upcoming ? UIFontWeight.Bold : UIFontWeight.Regular;
        tile.Name.Font = UIFontMetrics.DefaultMetrics.GetScaledFont(UIFont.SystemFontOfSize(14, weight));
        tile.Note.Font = UIFontMetrics.DefaultMetrics.GetScaledFont(UIFont.SystemFontOfSize(12, weight));
        tile.Name.Text = prayer.Name;
        tile.Name.TextColor = tint;
        tile.Time.Text = displayed.Time ?? "—";
        var status = current
            ? displayed.StartsAt?.Date < date ? T("Nu · I går", "Now · Yesterday") : T("Nu", "Now")
            : upcoming ? T("Næste", "Next") : null;
        var annotations = new List<string>();
        if (status is not null)
        {
            annotations.Add(status);
        }
        if (displayed.Time is null)
        {
            annotations.Add(T("Ikke tilgængelig", "Time unavailable"));
        }
        else if (displayed.StartsAt?.Date > date)
        {
            annotations.Add(T("Næste døgn", "Next day"));
        }
        tile.Note.Hidden = annotations.Count == 0;
        tile.Note.Text = string.Join(" · ", annotations);
        tile.Note.TextColor = tint;
        string? scheduledTime = null;
        if (displayed != prayer)
        {
            var dayLabel = prayer.StartsAt?.Date > date ? T("Næste døgn", "Next day") : T("I dag", "Today");
            scheduledTime = $"{dayLabel} {prayer.Time ?? T("Ukendt", "Unavailable")}";
        }
        tile.ScheduledTime.Text = scheduledTime;
        tile.ScheduledTime.Hidden = scheduledTime is null;
        var accessibilityLabel = PrayerAccessibilityLabel(displayed, date, status);
        tile.Panel.AccessibilityLabel = scheduledTime is null ? accessibilityLabel : $"{accessibilityLabel}, {scheduledTime}";
    }

    private static UILabel DisplayLabel(string text, int points, UIFontWeight weight, UIColor color, bool digits = false)
    {
        var font = digits ? UIFont.MonospacedDigitSystemFontOfSize(points, weight) : UIFont.SystemFontOfSize(points, weight);
        return new UILabel
        {
            Text = text, Font = UIFontMetrics.DefaultMetrics.GetScaledFont(font), TextColor = color,
            AdjustsFontForContentSizeCategory = true, Lines = 0
        };
    }

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        var width = Content.Bounds.Width;
        if (width <= 0 || grid is null)
        {
            return;
        }
        var minimum = UIFontMetrics.DefaultMetrics.GetScaledValue(96, TraitCollection);
        var columns = (int)((width + grid.Spacing) / (minimum + grid.Spacing));
        ArrangeGrid(Math.Clamp(columns, 1, 3));
        var unconstrained = new CGSize(double.MaxValue, double.MaxValue);
        var requiredWidth = nextName.SizeThatFits(unconstrained).Width + nextTime.SizeThatFits(unconstrained).Width + headline.Spacing;
        var stacked = !nextTime.Hidden && requiredWidth > width - hero.DirectionalLayoutMargins.Leading - hero.DirectionalLayoutMargins.Trailing;
        var axis = stacked ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        if (headline.Axis != axis)
        {
            headline.Axis = axis;
            headline.Alignment = stacked ? UIStackViewAlignment.Fill : UIStackViewAlignment.FirstBaseline;
        }
    }

    private void ArrangeGrid(int columns)
    {
        if (columns == gridColumns)
        {
            return;
        }
        foreach (var row in grid.ArrangedSubviews.OfType<UIStackView>())
        {
            Clear(row);
        }
        Clear(grid);
        foreach (var row in tiles.Chunk(columns))
        {
            grid.AddArrangedSubview(new UIStackView(row.Select(tile => tile.Panel).ToArray())
            {
                Axis = UILayoutConstraintAxis.Horizontal, Distribution = UIStackViewDistribution.FillEqually, Spacing = grid.Spacing
            });
        }
        gridColumns = columns;
    }

    internal void UpdateClock()
    {
        var now = State.Now;
        if (LocalPrayerSchedule.ShouldRefreshStatus(now, lastObserved, refreshAt))
        {
            UpdateSchedule(now);
        }
        else
        {
            lastObserved = now;
            UpdateCountdown(now);
        }
    }

    private void UpdateCountdown(DateTimeOffset now)
    {
        countdown.Hidden = next?.StartsAt is null;
        if (next?.StartsAt is not { } start)
        {
            hero.AccessibilityValue = null;
            return;
        }
        var left = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((start - now).TotalSeconds)));
        var hours = (int)left.TotalHours;
        countdown.Text = State.English
            ? string.Create(State.Culture, $"In {hours} h {left.Minutes} min {left.Seconds} s")
            : string.Create(State.Culture, $"Om {hours} t {left.Minutes} min {left.Seconds} sek");
        var minutes = (int)Math.Ceiling(left.TotalMinutes);
        if (minutes != spokenMinutes)
        {
            // VoiceOver reads the remaining time when focused. The visible seconds do not announce updates.
            hero.AccessibilityValue = minutes <= 1 ? T("Inden for et minut", "Within a minute")
                : T($"Om {minutes} minutter", $"In {minutes} minutes");
            spokenMinutes = minutes;
        }
    }

    private sealed record PrayerTile(PrayerPanel Panel, UILabel Name, UILabel Time, UILabel Note, UILabel ScheduledTime);
}
