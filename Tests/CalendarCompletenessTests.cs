using System.Diagnostics;
using Application.Calendars;
using Application.Interfaces;
using Calculation;
using Domain.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using Web.Controllers;
using Web.Services;
using Web.ViewModels;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class CalendarCompletenessTests
{
    private const string Month = "2026-11";
    private static readonly DateOnly Today = new(2026, 11, 12);

    [Theory]
    [InlineData("missing", 29)]
    [InlineData("duplicate", 29)]
    [InlineData("invalid", 29)]
    [InlineData("exception", 0)]
    public async Task IncompleteMonthKeepsTodayAndRecordsOneCountedWarning(string fault, int availableDays)
    {
        using var source = new LocalPrayerTimeService(new DanishPrayerTimeCalculator());
        var logger = new CapturingLogger();
        var controller = CreateController(new IncompleteMonthService(source, fault), logger, nameof(HomeController.Index));

        var result = Assert.IsType<ViewResult>(await controller.Index(Month, null, default));
        var model = Assert.IsType<CityPrayerTimesViewModel>(result.Model);
        Assert.Equal(StatusCodes.Status200OK, controller.Response.StatusCode);
        Assert.Equal(Today, model.Daily.Date);
        Assert.NotNull(model.Daily.Day);
        Assert.NotNull(model.Daily.Next);
        Assert.Equal(availableDays, model.Calendar.Days.Count);
        AssertWarning(logger, controller, "timetable", availableDays);
    }

    [Theory]
    [InlineData("missing", 29)]
    [InlineData("duplicate", 29)]
    [InlineData("invalid", 29)]
    [InlineData("exception", 0)]
    public async Task IncompleteMonthCannotBeExported(string fault, int availableDays)
    {
        using var source = new LocalPrayerTimeService(new DanishPrayerTimeCalculator());
        var logger = new CapturingLogger();
        var controller = CreateController(new IncompleteMonthService(source, fault), logger, nameof(HomeController.Export));

        var result = Assert.IsType<StatusCodeResult>(await controller.Export(PrayerCities.Default.Slug, Month, null, default));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, result.StatusCode);
        AssertWarning(logger, controller, "calendar-export", availableDays);
    }

    [Fact]
    public async Task CompleteMonthExportsWithoutWarnings()
    {
        using var source = new LocalPrayerTimeService(new DanishPrayerTimeCalculator());
        var logger = new CapturingLogger();
        var controller = CreateController(source, logger, nameof(HomeController.Export));

        Assert.IsType<FileContentResult>(await controller.Export(PrayerCities.Default.Slug, Month, null, default));
        Assert.Empty(logger.Events);
    }

    private static HomeController CreateController(IPrayerTimeService source, CapturingLogger logger, string actionName)
    {
        var places = PrayerPlaceDirectory.Load(Path.Combine(AppContext.BaseDirectory, "prayer-places.json"));
        return new HomeController(source, new DanishTime(new TestClock()), places, logger)
        {
            ControllerContext = new ControllerContext
            {
                ActionDescriptor = new ControllerActionDescriptor { ActionName = actionName },
                HttpContext = new DefaultHttpContext { TraceIdentifier = "calendar-test-request" }
            }
        };
    }

    private static void AssertWarning(CapturingLogger logger, HomeController controller, string category, int availableDays)
    {
        var entry = Assert.Single(logger.Events);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(category, entry.Properties["RouteCategory"]);
        Assert.Equal(30, entry.Properties["ExpectedDays"]);
        Assert.Equal(availableDays, entry.Properties["ActualDays"]);
        Assert.Equal(Activity.Current?.Id ?? controller.HttpContext.TraceIdentifier, entry.Properties["RequestId"]);
        Assert.DoesNotContain(PrayerCities.Default.Slug, entry.Message);
        Assert.DoesNotContain(Month, entry.Message);
    }

    private sealed class IncompleteMonthService(IPrayerTimeService source, string fault) : IPrayerTimeService
    {
        public async Task<IReadOnlyList<DailyPrayerTimes>> GetDaysAsync(PrayerCity city, DateOnly from, DateOnly until,
            CancellationToken cancellationToken, TwilightAngles? angles = null)
        {
            if (until.DayNumber - from.DayNumber < 28)
            {
                return await source.GetDaysAsync(city, from, until, cancellationToken, angles);
            }
            if (fault == "exception")
            {
                throw new InvalidOperationException($"Synthetic failure for {city.Slug} in {Month}");
            }

            var days = await source.GetDaysAsync(city, from, until, cancellationToken, angles);
            return fault switch
            {
                "missing" => days.Where(day => DateOnly.FromDateTime(day.Date) != Today).ToArray(),
                "duplicate" => [.. days, days[0]],
                "invalid" => [new DailyPrayerTimes
                {
                    Date = days[0].Date, FajrTime = "", SunriseTime = "", DhuhrTime = "", AsrTime = "",
                    AsrHanafiTime = "", MaghribTime = "", IshaTime = ""
                }, .. days.Skip(1)],
                _ => throw new ArgumentOutOfRangeException(nameof(fault))
            };
        }
    }

    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 12, 11, 0, 0, TimeSpan.Zero);
    }

    private sealed class CapturingLogger : ILogger<HomeController>
    {
        public List<(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Properties)> Events { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var properties = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(state);
            var message = formatter(state, exception);
            if (exception is not null)
            {
                message += exception;
            }
            Events.Add((logLevel, message, properties.ToDictionary()));
        }
    }
}
