namespace SalahTimes.iOS;

internal readonly struct CalendarMonthGrid(DateOnly date, DayOfWeek firstWeekday)
{
    private const int DaysInWeek = 7;
    private readonly DateOnly month = new(date.Year, date.Month, 1);

    private int LeadingDays => ((int)month.DayOfWeek - (int)firstWeekday + DaysInWeek) % DaysInWeek;
    public int DayCount => DateTime.DaysInMonth(month.Year, month.Month);
    public int WeekCount => (LeadingDays + DayCount + DaysInWeek - 1) / DaysInWeek;

    public DayOfWeek WeekdayAt(int column) => (DayOfWeek)(((int)firstWeekday + column) % DaysInWeek);

    public int? DayAt(int week, int column)
    {
        var day = week * DaysInWeek + column - LeadingDays + 1;
        return day >= 1 && day <= DayCount ? day : null;
    }
}
