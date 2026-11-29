using System.Globalization;
using Application.Calendars;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class CalendarMonthGridTests
{
    [Theory]
    [InlineData("da-DK", 6, 6)]
    [InlineData("en-GB", 6, 6)]
    [InlineData("en-US", 0, 5)]
    public void NovemberFirstAppearsUnderSunday(string locale, int column, int weeks)
    {
        var firstWeekday = CultureInfo.GetCultureInfo(locale).DateTimeFormat.FirstDayOfWeek;
        var grid = new CalendarMonthGrid(new DateOnly(2026, 11, 29), firstWeekday);

        Assert.Equal(weeks, grid.WeekCount);
        Assert.Equal(1, grid.DayAt(0, column));
        Assert.Equal(30, grid.DayAt(weeks - 1, (column + 29) % 7));
        Assert.Equal(DayOfWeek.Sunday, grid.WeekdayAt(column));
    }

    [Fact]
    public void FebruaryStartingOnMondayUsesFourCompleteWeeks()
    {
        var grid = new CalendarMonthGrid(new DateOnly(2027, 2, 1), DayOfWeek.Monday);

        Assert.Equal(4, grid.WeekCount);
        Assert.Equal(1, grid.DayAt(0, 0));
        Assert.Equal(28, grid.DayAt(3, 6));
    }

    [Fact]
    public void SixWeekMonthKeepsLeadingAndTrailingCellsEmpty()
    {
        var grid = new CalendarMonthGrid(new DateOnly(2026, 8, 1), DayOfWeek.Monday);

        Assert.Equal(6, grid.WeekCount);
        Assert.Null(grid.DayAt(0, 4));
        Assert.Equal(1, grid.DayAt(0, 5));
        Assert.Equal(31, grid.DayAt(5, 0));
        Assert.Null(grid.DayAt(5, 1));
    }

    [Theory]
    [InlineData(2028, 2, 4, 1, 29)]
    [InlineData(9999, 12, 4, 4, 31)]
    public void DateInGridUsesTheSelectedMonthAndYear(int year, int month, int week, int column, int day)
    {
        var grid = new CalendarMonthGrid(new DateOnly(year, month, 12), DayOfWeek.Monday);

        Assert.Equal(new DateOnly(year, month, day), grid.DateAt(week, column));
        Assert.Null(grid.DateAt(0, 0));
    }
}
