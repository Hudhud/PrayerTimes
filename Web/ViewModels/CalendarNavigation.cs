using System;
using System.Globalization;

namespace Web.ViewModels;

public sealed record CalendarNavigation(string? Month, string? Week, string? Anchor)
{
    public static CalendarNavigation Read(string? month, string? week, string? anchor = null)
    {
        var validMonth = TryReadMonth(month, out var monthStart);
        var validDay = validMonth && TryReadDay(week, monthStart, out _);
        return new CalendarNavigation(
            validMonth ? month : null,
            validDay ? week : null,
            anchor == "month-title" ? anchor : validDay ? "calendar-selection" : validMonth ? "month-title" : null);
    }

    public static bool TryReadMonth(string? value, out DateOnly month)
    {
        month = default;
        return value is { Length: 7 } &&
            DateOnly.TryParseExact($"{value}-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out month) &&
            month < CalendarViewModel.MonthLimit;
    }

    public static bool TryReadDay(string? value, DateOnly monthStart, out DateOnly day) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) &&
        day.Year == monthStart.Year && day.Month == monthStart.Month;
}
