using Android.Views;
using Android.Views.Accessibility;
using Android.Widget;
using Application.Calendars;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private void RenderCalendar(bool focusSelectedDate)
    {
        if (!HasSelectedPlace)
        {
            RenderLocationRequired();
            return;
        }

        content.AddView(Label(place.Name, 24, Text, bold: true, heading: true), MatchWidth(bottom: 2));
        content.AddView(Label($"Asr {AsrMethod}", 13, Muted), MatchWidth(bottom: 10));
        AddLocationPanel();

        var calendar = Panel(Surface, Outline);
        calendar.SetPadding(Dp(4), Dp(4), Dp(4), Dp(6));
        var previous = CalendarMonthButton(T("Forrige måned", "Previous month"), rotate: true);
        var next = CalendarMonthButton(T("Næste måned", "Next month"));
        var monthPicker = ActionButton("", OpenCalendarDatePicker);
        monthPicker.AccessibilityLiveRegion = AccessibilityLiveRegion.Polite;
        monthPicker.SetCompoundDrawablesRelativeWithIntrinsicBounds(0, 0, Resource.Drawable.calendar_date_picker, 0);
        monthPicker.CompoundDrawablePadding = Dp(6);
        var monthNavigation = CalendarRow();
        monthNavigation.SetGravity(GravityFlags.CenterVertical);
        monthNavigation.AddView(previous, new LinearLayout.LayoutParams(Dp(48), Dp(48)) { RightMargin = Dp(4) });
        monthNavigation.AddView(monthPicker, new LinearLayout.LayoutParams(0, -2, 1));
        monthNavigation.AddView(next, new LinearLayout.LayoutParams(Dp(48), Dp(48)) { LeftMargin = Dp(4) });
        calendar.AddView(monthNavigation, MatchWidth(bottom: 3));

        var format = UiCulture.DateTimeFormat;
        var monthDays = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var gridScroll = new HorizontalScrollView(this) { FillViewport = true };
        // Scroll only the grid when the window cannot fit seven 48 dp date targets.
        gridScroll.AddView(monthDays, new FrameLayout.LayoutParams(-1, -2));
        calendar.AddView(gridScroll, MatchWidth());
        content.AddView(calendar, MatchWidth());

        var detailHeading = CalendarRow();
        detailHeading.SetGravity(GravityFlags.CenterVertical);
        var dateTitle = Label("", 17, Text, bold: true, heading: true);
        detailHeading.AddView(dateTitle, new LinearLayout.LayoutParams(0, -2, 1) { RightMargin = Dp(8) });
        var today = ActionButton(T("I dag", "Today"), description: T("Gå til i dag", "Go to today"));
        today.SetMinimumWidth(Dp(48));
        detailHeading.AddView(today, new LinearLayout.LayoutParams(-2, -2));
        content.AddView(detailHeading, MatchWidth(top: 8, bottom: 6));
        var times = new LinearLayout(this) { Orientation = Orientation.Vertical };
        content.AddView(times, MatchWidth());

        Button[] days = [];
        var shortenWeekdays = Resources!.Configuration!.FontScale >= 1.4f;

        void RenderMonth()
        {
            var month = MonthOf(selectedDate);
            var title = Capitalize(month.ToString("MMMM yyyy", UiCulture));
            monthPicker.Text = title;
            monthPicker.ContentDescription = T($"Vælg dato, {title}", $"Choose date, {title}");
            previous.Enabled = month > FirstCalendarMonth;
            next.Enabled = month < LastCalendarMonth;
            previous.Alpha = previous.Enabled ? 1 : 0.38f;
            next.Alpha = next.Enabled ? 1 : 0.38f;

            var grid = new CalendarMonthGrid(month, format.FirstDayOfWeek);
            days = new Button[grid.DayCount];
            monthDays.RemoveAllViews();

            var weekdays = CalendarRow();
            weekdays.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
            for (var column = 0; column < CalendarMonthGrid.DaysInWeek; column++)
            {
                var weekday = grid.WeekdayAt(column);
                var name = shortenWeekdays ? format.GetShortestDayName(weekday) : format.GetAbbreviatedDayName(weekday);
                var label = Label(name, 12, Muted, bold: true);
                label.Gravity = GravityFlags.Center;
                weekdays.AddView(label, CalendarCell());
            }
            monthDays.AddView(weekdays, MatchWidth(bottom: 2));

            for (var row = 0; row < grid.WeekCount; row++)
            {
                var week = CalendarRow();
                for (var column = 0; column < CalendarMonthGrid.DaysInWeek; column++)
                {
                    if (grid.DateAt(row, column) is not { } date)
                    {
                        week.AddView(new View(this) { ImportantForAccessibility = ImportantForAccessibility.No }, CalendarCell());
                        continue;
                    }

                    var name = CalendarDateName(date);
                    var description = date == displayedToday ? T($"I dag, {name}", $"Today, {name}") : name;
                    var button = ActionButton(date.Day.ToString(UiCulture), () => SelectDate(date), description: description);
                    button.TextSize = 16;
                    button.FontFeatureSettings = "tnum";
                    button.SetPadding(0, Dp(4), 0, Dp(4));
                    StyleCalendarDay(button, date, selected: date == selectedDate);
                    days[date.Day - 1] = button;
                    week.AddView(button, CalendarCell());
                }
                monthDays.AddView(week, MatchWidth());
            }

            var selectedDay = days[selectedDate.Day - 1];
            AfterLayout(gridScroll, () =>
            {
                if (!selectedDay.IsShown || selectedDay.Parent is not View week)
                {
                    return;
                }

                var left = monthDays.Left + week.Left + selectedDay.Left;
                var right = left + selectedDay.Width;
                var start = gridScroll.ScrollX + gridScroll.PaddingLeft;
                var end = gridScroll.ScrollX + gridScroll.Width - gridScroll.PaddingRight;
                var offset = left < start ? left - start : Math.Max(0, right - end);
                if (offset != 0)
                {
                    gridScroll.ScrollBy(offset, 0);
                }
            });
        }

        void RenderTimes()
        {
            dateTitle.Text = CalendarDateName(selectedDate);
            times.RemoveAllViews();
            times.AddView(BuildPrayerTimes(Day(selectedDate)), MatchWidth());
        }

        void SelectDate(DateOnly date, bool moveFocus = false)
        {
            if (date != selectedDate)
            {
                var oldDate = selectedDate;
                selectedDate = date;
                if (MonthOf(oldDate) != MonthOf(date))
                {
                    RenderMonth();
                }
                else
                {
                    StyleCalendarDay(days[oldDate.Day - 1], oldDate, selected: false);
                    StyleCalendarDay(days[date.Day - 1], date, selected: true);
                }
                RenderTimes();
            }
            if (moveFocus)
            {
                FocusCalendarDay(days[date.Day - 1]);
            }
        }

        void ChangeMonth(int direction)
        {
            var month = MonthOf(selectedDate).AddMonths(direction);
            var limit = direction < 0 ? FirstCalendarMonth : LastCalendarMonth;
            SelectDate(DefaultCalendarDate(month, displayedToday), moveFocus: month == limit);
        }

        previous.Click += (_, _) => ChangeMonth(-1);
        next.Click += (_, _) => ChangeMonth(1);
        today.Click += (_, _) => SelectDate(displayedToday, moveFocus: true);
        RenderMonth();
        RenderTimes();
        if (focusSelectedDate)
        {
            FocusCalendarDay(days[selectedDate.Day - 1]);
        }
    }

    private LinearLayout CalendarRow() => new(this) { BaselineAligned = false };

    private LinearLayout.LayoutParams CalendarCell() => new(Dp(48), -2, 1);

    private string CalendarDateName(DateOnly date) =>
        Capitalize(date.ToString(T("dddd d. MMMM yyyy", "dddd d MMMM yyyy"), UiCulture));

    private static DateOnly DefaultCalendarDate(DateOnly month, DateOnly today) =>
        month == MonthOf(today) ? today : month;

    private ImageButton CalendarMonthButton(string label, bool rotate = false)
    {
        var button = new ImageButton(this) { ContentDescription = label, BackgroundTintList = null };
        button.SetImageResource(Resource.Drawable.calendar_month_chevron);
        button.SetColorFilter(Accent);
        button.SetPadding(Dp(12), Dp(12), Dp(12), Dp(12));
        button.Background = Pressable(Surface, 10);
        button.Rotation = rotate ? 180 : 0;
        return button;
    }

    private void StyleCalendarDay(Button button, DateOnly date, bool selected)
    {
        var today = date == displayedToday;
        button.Selected = selected;
        button.Background = Pressable(selected ? Accent : Surface, 10, today && !selected ? CurrentAccent : null);
        button.SetTextColor(selected ? Background : today ? CurrentAccent : Text);
    }

    private void FocusCalendarDay(Button button)
    {
        var talkBack = GetSystemService(AccessibilityService) is AccessibilityManager { IsTouchExplorationEnabled: true };
        void Focus()
        {
            if (!button.IsShown)
            {
                return;
            }
            using var bounds = new global::Android.Graphics.Rect(0, 0, button.Width, button.Height);
            button.RequestRectangleOnScreen(bounds, immediate: true);
            if (!button.IsInTouchMode)
            {
                button.RequestFocus();
            }
            if (talkBack)
            {
                button.PerformAccessibilityAction(global::Android.Views.Accessibility.Action.AccessibilityFocus, null);
            }
        }
        if (button.IsLaidOut)
        {
            button.Post(Focus);
        }
        else
        {
            AfterLayout(button, Focus);
        }
    }

    private void OpenTodayInCalendar() => OpenCalendarDate(DateOnly.FromDateTime(clock.NowIn(place.TimeZoneId).Date));

    private void OpenCalendarDate(DateOnly date)
    {
        selectedDate = date;
        Show(Screen.Calendar, focusCalendarDate: true);
    }
}
