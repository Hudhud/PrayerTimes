using Application.Calendars;
using CoreGraphics;
using Foundation;
using UIKit;

namespace SalahTimes.iOS;

internal sealed class TodayViewController(PrayerAppState state) : PrayerViewController(state)
{
    private PrayerPanel hero = null!;
    private UILabel countdown = null!;
    private UILabel nextName = null!;
    private UILabel nextTime = null!;
    private UIStackView headline = null!;
    private UIStackView grid = null!;
    private PrayerPanel[] tiles = [];
    private int gridColumns;
    private int spokenMinutes = -1;
    private DateTimeOffset refreshAt;
    private PrayerEvent? next;
    private NSTimer? timer;

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        Refresh();
        timer ??= NSTimer.CreateRepeatingScheduledTimer(TimeSpan.FromSeconds(1), _ => Tick());
    }

    public override void ViewDidDisappear(bool animated)
    {
        timer?.Invalidate();
        timer?.Dispose();
        timer = null;
        base.ViewDidDisappear(animated);
    }

    protected override void Render()
    {
        var now = State.Now;
        var date = DateOnly.FromDateTime(now.Date);
        var (current, upcoming, refresh) = State.Schedule.Status(now, State.Hanafi);
        next = upcoming;
        refreshAt = refresh;
        NavigationItem.RightBarButtonItem = new UIBarButtonItem(T("Skift sted", "Change location"),
            UIBarButtonItemStyle.Plain, (_, _) => OpenPlaces());

        Content.Spacing = 20;
        var place = DisplayLabel(State.Place.Name, 34, UIFontWeight.Bold, PrayerTheme.Text);
        place.AccessibilityTraits |= UIAccessibilityTrait.Header;
        var dateLabel = Label(DateText(date), UIFontTextStyle.Subheadline);
        dateLabel.TextColor = PrayerTheme.Muted;
        Content.AddArrangedSubview(new UIStackView([place, dateLabel]) { Axis = UILayoutConstraintAxis.Vertical, Spacing = 2 });
        AddNextPrayer(now);

        var day = State.Schedule.Day(date);
        var events = DailyEvents(day);
        var schedule = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 10 };
        var title = DisplayLabel(T("Dagens tider", "Today’s times"), 22, UIFontWeight.Bold, PrayerTheme.Text);
        title.AccessibilityTraits |= UIAccessibilityTrait.Header;
        schedule.AddArrangedSubview(title);
        if (current is not null && !events.Contains(current))
        {
            var overnight = Label(T($"Nu · {current.Name}", $"Now · {current.Name}"), UIFontTextStyle.Headline);
            overnight.TextColor = PrayerTheme.CurrentAccent;
            schedule.AddArrangedSubview(overnight);
        }
        grid = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 8 };
        tiles = events.Select((prayer, index) => PrayerTile(prayer, day.Date, prayer == current,
            prayer == next, sunrise: index == 1)).ToArray();
        gridColumns = 0;
        ArrangeGrid(3);
        schedule.AddArrangedSubview(grid);
        if (day.HasUnavailableTimes)
        {
            schedule.AddArrangedSubview(UnavailableTimesNote());
        }
        Content.AddArrangedSubview(schedule);
        var details = Label($"{State.Place.TimeZoneId}   ·   Asr · {(State.Hanafi ? "Hanafi" : "Standard")}", UIFontTextStyle.Footnote);
        details.TextColor = PrayerTheme.Muted;
        Content.AddArrangedSubview(details);
    }

    private void AddNextPrayer(DateTimeOffset now)
    {
        var heading = T("Næste bøn", "Next prayer");
        if (next?.StartsAt?.Date > now.Date)
        {
            heading += T(" · I morgen", " · Tomorrow");
        }
        var label = Label(heading, UIFontTextStyle.Headline);
        label.TextColor = PrayerTheme.Accent;
        hero = new PrayerPanel(PrayerTheme.CurrentSurface, PrayerTheme.AccentOutline, 22, 20, nextPrayer: true)
        {
            Spacing = 8, IsAccessibilityElement = true, AccessibilityTraits = UIAccessibilityTrait.StaticText
        };
        hero.AddArrangedSubview(label);
        nextName = DisplayLabel(next?.Name ?? T("Tidspunktet er ikke tilgængeligt", "Time unavailable"),
            next is null ? 22 : 32, UIFontWeight.Bold, PrayerTheme.Text);
        nextTime = DisplayLabel(next?.Time ?? "", 44, UIFontWeight.Bold, PrayerTheme.Accent, digits: true);
        nextTime.Lines = 1;
        nextTime.AdjustsFontSizeToFitWidth = true;
        nextTime.MinimumScaleFactor = 0.5f;
        nextTime.Hidden = next?.Time is null;
        nextTime.SetContentHuggingPriority((float)UILayoutPriority.DefaultHigh, UILayoutConstraintAxis.Horizontal);
        headline = new UIStackView([nextName, nextTime])
        {
            Axis = UILayoutConstraintAxis.Horizontal, Alignment = UIStackViewAlignment.FirstBaseline, Spacing = 8
        };
        hero.AddArrangedSubview(headline);
        countdown = DisplayLabel("", 16, UIFontWeight.Regular, PrayerTheme.Text, digits: true);
        hero.AddArrangedSubview(countdown);
        hero.AccessibilityLabel = string.Join(", ", new[] { heading, nextName.Text, next?.Time }.Where(s => !string.IsNullOrEmpty(s)));
        spokenMinutes = -1;
        UpdateCountdown(now);
        Content.AddArrangedSubview(hero);
    }

    private PrayerPanel PrayerTile(PrayerEvent prayer, DateTime date, bool current, bool upcoming, bool sunrise)
    {
        var tint = current ? PrayerTheme.CurrentAccent : upcoming ? PrayerTheme.Accent : PrayerTheme.Muted;
        var tile = new PrayerPanel(current ? PrayerTheme.CurrentSurface : upcoming ? PrayerTheme.AccentSurface : PrayerTheme.Surface,
            current ? PrayerTheme.CurrentOutline : upcoming ? PrayerTheme.AccentOutline : PrayerTheme.Outline, 14, 10)
        {
            Spacing = 3, IsAccessibilityElement = true, AccessibilityTraits = UIAccessibilityTrait.StaticText
        };
        tile.HeightAnchor.ConstraintGreaterThanOrEqualTo(86).Active = true;
        var name = Label(prayer.Name, UIFontTextStyle.Subheadline);
        name.TextColor = tint;
        tile.AddArrangedSubview(name);
        tile.AddArrangedSubview(DisplayLabel(prayer.Time ?? "—", 23, UIFontWeight.Semibold,
            sunrise ? PrayerTheme.Muted : PrayerTheme.Text, digits: true));
        var annotations = new List<string>();
        if (current || upcoming)
        {
            annotations.Add(current ? T("Nu", "Now") : T("Næste", "Next"));
        }
        if (prayer.Time is null)
        {
            annotations.Add(T("Ikke tilgængelig", "Time unavailable"));
        }
        else if (prayer.StartsAt?.Date > date)
        {
            annotations.Add(T("Næste døgn", "Next day"));
        }
        if (annotations.Count > 0)
        {
            var note = Label(string.Join(" · ", annotations), UIFontTextStyle.Caption1);
            note.TextColor = tint;
            tile.AddArrangedSubview(note);
        }
        tile.AddArrangedSubview(new UIView());
        var spoken = new List<string> { prayer.Name };
        if (prayer.Time is { } time)
        {
            spoken.Add(time);
        }
        spoken.AddRange(annotations);
        tile.AccessibilityLabel = string.Join(", ", spoken);
        return tile;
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
        Clear(grid);
        foreach (var row in tiles.Chunk(columns))
        {
            grid.AddArrangedSubview(new UIStackView(row)
            {
                Axis = UILayoutConstraintAxis.Horizontal, Distribution = UIStackViewDistribution.FillEqually, Spacing = 8
            });
        }
        gridColumns = columns;
    }

    private void Tick()
    {
        var now = State.Now;
        if (now >= refreshAt)
        {
            Refresh();
        }
        else
        {
            UpdateCountdown(now);
        }
    }

    private void UpdateCountdown(DateTimeOffset now)
    {
        if (next?.StartsAt is not { } start)
        {
            countdown.Hidden = true;
            return;
        }
        var left = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((start - now).TotalSeconds)));
        var value = string.Create(State.Culture, $"{(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}");
        countdown.Text = T($"Om {value}", $"In {value}");
        var minutes = (int)Math.Ceiling(left.TotalMinutes);
        if (minutes != spokenMinutes)
        {
            // VoiceOver reads the remaining time when focused. The visible seconds do not announce updates.
            hero.AccessibilityValue = minutes <= 1 ? T("Inden for et minut", "Within a minute")
                : T($"Om {minutes} minutter", $"In {minutes} minutes");
            spokenMinutes = minutes;
        }
    }
}
