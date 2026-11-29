using UIKit;

namespace SalahTimes.iOS;

internal sealed class CalendarViewController(PrayerAppState state) : PrayerViewController(state)
{
    private DateOnly? selected;

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        Refresh();
    }

    protected override void Render()
    {
        var today = State.Today;
        selected ??= today;
        var date = selected.Value;
        var month = new DateOnly(date.Year, date.Month, 1);
        Content.Spacing = 16;
        Content.AddArrangedSubview(PlaceHeader());

        var previous = MonthButton("chevron.left", T("Forrige måned", "Previous month"), () => ChangeMonth(month, -1));
        previous.Enabled = month > DateOnly.MinValue;
        var next = MonthButton("chevron.right", T("Næste måned", "Next month"), () => ChangeMonth(month, 1));
        next.Enabled = month < new DateOnly(9999, 12, 1);
        var monthName = State.Culture.TextInfo.ToTitleCase(month.ToString("MMMM yyyy", State.Culture));
        var monthTitle = Heading(monthName, UIFontTextStyle.Title3);
        monthTitle.TextAlignment = UITextAlignment.Center;
        var nav = new UIStackView([
            previous, monthTitle, next
        ]) { Axis = UILayoutConstraintAxis.Horizontal, Alignment = UIStackViewAlignment.Center, Spacing = 6 };
        var days = Card(nav);
        days.Spacing = 2;
        days.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(6, 10, 10, 10);
        days.SetCustomSpacing(6, nav);

        var format = State.Culture.DateTimeFormat;
        var grid = new CalendarMonthGrid(month, format.FirstDayOfWeek);
        var weekdays = WeekRow();
        weekdays.AccessibilityElementsHidden = true;
        for (var column = 0; column < 7; column++)
        {
            var name = format.GetAbbreviatedDayName(grid.WeekdayAt(column));
            var heading = MutedLabel(name, UIFontTextStyle.Caption1);
            // Keep the seven-column headers legible at the narrowest phone width.
            heading.Font = UIFontMetrics.DefaultMetrics.GetScaledFont(UIFont.SystemFontOfSize(12, UIFontWeight.Semibold), 16);
            heading.AdjustsFontForContentSizeCategory = false;
            heading.TextAlignment = UITextAlignment.Center;
            heading.Lines = 1;
            heading.AdjustsFontSizeToFitWidth = true;
            heading.MinimumScaleFactor = 0.7f;
            weekdays.AddArrangedSubview(heading);
        }
        days.AddArrangedSubview(weekdays);
        days.SetCustomSpacing(4, weekdays);

        var dayButtons = new UIButton[grid.DayCount];
        var detail = new UIStackView { Axis = UILayoutConstraintAxis.Vertical, Spacing = 10 };

        void ShowDay(DateOnly value)
        {
            selected = value;
            foreach (var (button, index) in dayButtons.Select((button, index) => (button, index)))
            {
                var isSelected = index + 1 == value.Day;
                var isToday = month.AddDays(index) == today;
                button.Selected = isSelected;
                button.BackgroundColor = isSelected ? PrayerTheme.Accent : UIColor.Clear;
                button.Layer.BorderWidth = isToday && !isSelected ? 1 : 0;
                button.AccessibilityTraits = isSelected
                    ? UIAccessibilityTrait.Button | UIAccessibilityTrait.Selected : UIAccessibilityTrait.Button;
            }
            Clear(detail);
            var dateTitle = Heading(DateText(value));
            if (value == today)
            {
                detail.AddArrangedSubview(dateTitle);
            }
            else
            {
                var jump = Button(T("I dag", "Today"), () => Select(State.Today));
                jump.AccessibilityLabel = T("Gå til i dag", "Go to today");
                jump.SetContentHuggingPriority((float)UILayoutPriority.DefaultHigh, UILayoutConstraintAxis.Horizontal);
                detail.AddArrangedSubview(new UIStackView([dateTitle, jump])
                {
                    Axis = UILayoutConstraintAxis.Horizontal, Alignment = UIStackViewAlignment.Center, Spacing = 8
                });
            }
            detail.AddArrangedSubview(Times(State.Schedule.Day(value)));
        }

        for (var row = 0; row < grid.WeekCount; row++)
        {
            var week = WeekRow();
            for (var column = 0; column < 7; column++)
            {
                if (grid.DayAt(row, column) is not { } day)
                {
                    week.AddArrangedSubview(new UIView());
                    continue;
                }
                var value = month.AddDays(day - 1);
                var button = DayButton(value, today, () => ShowDay(value));
                dayButtons[day - 1] = button;
                week.AddArrangedSubview(button);
            }
            days.AddArrangedSubview(week);
        }
        Content.AddArrangedSubview(days);
        Content.AddArrangedSubview(detail);
        ShowDay(date);
    }

    private static UIStackView WeekRow() => new()
    {
        Axis = UILayoutConstraintAxis.Horizontal,
        Distribution = UIStackViewDistribution.FillEqually
    };

    private static UIButton MonthButton(string icon, string label, Action action)
    {
        var button = UIButton.FromType(UIButtonType.System);
        button.SetImage(UIImage.GetSystemImage(icon), UIControlState.Normal);
        button.AccessibilityLabel = label;
        button.WidthAnchor.ConstraintEqualTo(44).Active = true;
        button.HeightAnchor.ConstraintEqualTo(44).Active = true;
        button.TouchUpInside += (_, _) => action();
        return button;
    }

    private UIButton DayButton(DateOnly date, DateOnly today, Action action)
    {
        var button = UIButton.FromType(UIButtonType.Custom);
        button.SetTitle(date.Day.ToString(State.Culture), UIControlState.Normal);
        button.TitleLabel!.Font = UIFontMetrics.DefaultMetrics.GetScaledFont(UIFont.MonospacedDigitSystemFontOfSize(15, UIFontWeight.Medium), 23);
        button.SetTitleColor(PrayerTheme.Text, UIControlState.Normal);
        button.SetTitleColor(PrayerTheme.Accent, UIControlState.Highlighted);
        button.SetTitleColor(PrayerTheme.SelectionInk, UIControlState.Selected);
        button.SetTitleColor(PrayerTheme.SelectionInk, UIControlState.Selected | UIControlState.Highlighted);
        button.Layer.CornerRadius = 9;
        button.Layer.BorderColor = PrayerTheme.Accent.GetResolvedColor(TraitCollection).CGColor;
        button.HeightAnchor.ConstraintGreaterThanOrEqualTo(44).Active = true;
        button.AccessibilityLabel = date == today ? T($"I dag, {DateText(date)}", $"Today, {DateText(date)}") : DateText(date);
        button.TouchUpInside += (_, _) => action();
        return button;
    }

    private void Select(DateOnly date)
    {
        selected = date;
        Refresh();
    }

    private void ChangeMonth(DateOnly month, int direction)
    {
        Select(month.AddMonths(direction));
    }
}
