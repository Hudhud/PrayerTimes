using System.Globalization;
using Application.Calendars;
using Calculation;
using Domain.Models;
using Xunit;
using Xunit.Sdk;

namespace PrayerTimes.Tests;

public sealed class DanishPrayerTimeCalculatorTests
{
    private readonly DanishPrayerTimeCalculator calculator = new();

    [Theory]
    [InlineData("koebenhavn")]
    [InlineData("odense")]
    [InlineData("aarhus")]
    [InlineData("aalborg")]
    public void CalculatesAFullYearOfUsablePrayerDays(string citySlug)
    {
        var city = PrayerCities.Find(citySlug)!;
        var latitude = double.Parse(city.Latitude, CultureInfo.InvariantCulture);
        var longitude = double.Parse(city.Longitude, CultureInfo.InvariantCulture);
        var first = new DateOnly(2026, 1, 1);
        var days = Enumerable.Range(0, 365).Select(index => calculator.Calculate(first.AddDays(index),
            latitude, longitude)).ToArray();

        Assert.All(days, day =>
        {
            PrayerInstantAssertions.AssertValid(day);
            var instants = day.Instants!;
            Assert.True(instants.Asr < instants.AsrHanafi,
                $"{day.Date:yyyy-MM-dd}: Danish standard Asr must be before Hanafi Asr.");
        });
        Assert.Contains(days, day => day.FajrTimeUnavailable && day.IshaTimeUnavailable);
        Assert.Contains(days, day => day.FajrTimeUnavailable && !day.IshaTimeUnavailable);
        Assert.Contains(days, day => day.IshaDayOffset == 1 && !day.IshaTimeUnavailable);
    }

    [Theory]
    [InlineData(54.56832, 11.96767)] // Birkemose
    [InlineData(56.11667, 8.11667)] // Søndervig
    [InlineData(57.72819, 10.52275)] // Højen
    [InlineData(55.32006, 15.18662)] // Christiansø
    public void CalculatesUsablePrayerDaysAtTheExtremesOfTheDanishCatalog(double latitude, double longitude)
    {
        var first = new DateOnly(2026, 1, 1);

        for (var index = 0; index < 365; index++)
        {
            var date = first.AddDays(index);
            PrayerInstantAssertions.AssertValid(calculator.Calculate(date, latitude, longitude));
        }
    }

    [Fact]
    public void TheSweepRejectsAsrBeforeDhuhrEvenWhenTheDisplayedTimeMatches()
    {
        var day = CalculateWithAsrRelativeToDhuhr(-120);

        var failure = Assert.ThrowsAny<XunitException>(() => PrayerInstantAssertions.AssertValid(day));

        Assert.Contains("Dhuhr must be at or before Asr", failure.Message);
    }

    [Fact]
    public void TheSweepAcceptsPrayerInstantsRoundedToTheSameMinute()
    {
        var day = CalculateWithAsrRelativeToDhuhr(0);

        PrayerInstantAssertions.AssertValid(day);
    }

    private DailyPrayerTimes CalculateWithAsrRelativeToDhuhr(int minutes)
    {
        var day = calculator.Calculate(new DateOnly(2026, 5, 6), 55.6759142, 12.5691285);
        var instants = day.Instants!;
        var asr = instants.Dhuhr!.Value.AddMinutes(minutes);
        return new DailyPrayerTimes
        {
            Date = day.Date,
            FajrTime = day.FajrTime,
            SunriseTime = day.SunriseTime,
            DhuhrTime = day.DhuhrTime,
            AsrTime = asr.ToString("HH:mm", CultureInfo.InvariantCulture),
            AsrHanafiTime = day.AsrHanafiTime,
            MaghribTime = day.MaghribTime,
            IshaTime = day.IshaTime,
            FajrTimeUnavailable = day.FajrTimeUnavailable,
            IshaTimeUnavailable = day.IshaTimeUnavailable,
            IshaDayOffset = day.IshaDayOffset,
            Instants = instants with { Asr = asr }
        };
    }

    [Theory]
    [InlineData("aalborg", 11, 6, "12:08", "14:35")]
    [InlineData("aarhus", 12, 8, "12:15", "14:00")]
    public void RemovingTheFixedBufferMovesDhuhrAndHanafiAsrEarlier(string citySlug, int month, int day,
        string referenceDhuhr, string referenceHanafi)
    {
        var city = PrayerCities.Find(citySlug)!;
        var calculated = calculator.Calculate(new DateOnly(2026, month, day),
            double.Parse(city.Latitude, CultureInfo.InvariantCulture),
            double.Parse(city.Longitude, CultureInfo.InvariantCulture));

        foreach (var (actual, reference) in new[]
        {
            (calculated.DhuhrTime, referenceDhuhr),
            (calculated.AsrHanafiTime, referenceHanafi)
        })
        {
            var difference = TimeOnly.ParseExact(actual, "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan() -
                TimeOnly.ParseExact(reference, "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan();
            Assert.InRange(difference.TotalMinutes, -2, -1);
        }
    }

    [Fact]
    public void BrightNightsHaveNoEstimatedFajrOrIsha()
    {
        var day = calculator.Calculate(new DateOnly(2026, 6, 21), 55.6759142, 12.5691285);

        Assert.True(day.FajrTimeUnavailable);
        Assert.True(day.IshaTimeUnavailable);
        Assert.Empty(day.FajrTime);
        Assert.Empty(day.IshaTime);
        Assert.Null(day.IshaDayOffset);
    }

    [Fact]
    public void FajrAndIshaAnglesAreIndependentAndAcceptDecimalCommas()
    {
        var date = new DateOnly(2026, 12, 1);
        Assert.True(TwilightAngles.TryParse("18,5", "17", out var fajrOnly));
        Assert.True(TwilightAngles.TryParse("18", "15.5", out var ishaOnly));
        Assert.Equal("18.5:17", fajrOnly.PreferenceValue);
        Assert.Equal(fajrOnly, TwilightAngles.ReadPreference(fajrOnly.PreferenceValue));

        var baseline = calculator.Calculate(date, 55.6759142, 12.5691285);
        var morning = calculator.Calculate(date, 55.6759142, 12.5691285, fajrOnly);
        var evening = calculator.Calculate(date, 55.6759142, 12.5691285, ishaOnly);
        Assert.True(string.CompareOrdinal(morning.FajrTime, baseline.FajrTime) < 0);
        Assert.Equal(baseline.IshaTime, morning.IshaTime);
        Assert.Equal(baseline.FajrTime, evening.FajrTime);
        Assert.True(string.CompareOrdinal(evening.IshaTime, baseline.IshaTime) < 0);
        Assert.Equal(baseline.DhuhrTime, morning.DhuhrTime);
        Assert.Equal(baseline.MaghribTime, evening.MaghribTime);
    }

    [Theory]
    [InlineData("4.9", "17")]
    [InlineData("18", "30.1")]
    [InlineData("18.55", "17")]
    [InlineData("NaN", "17")]
    public void InvalidAnglePreferencesFallBackToTheDefaults(string fajr, string isha)
    {
        Assert.False(TwilightAngles.TryParse(fajr, isha, out _));
        Assert.Equal(TwilightAngles.Default, TwilightAngles.ReadPreference($"{fajr}:{isha}"));
    }

    [Theory]
    [InlineData(3, 28, 57, 60)]
    [InlineData(10, 24, -61, -58)]
    public void SunriseUsesDanishDaylightSavingTime(int month, int day, int minDelta, int maxDelta)
    {
        var before = new DateOnly(2026, month, day);
        var first = calculator.Calculate(before, 55.6759142, 12.5691285);
        var second = calculator.Calculate(before.AddDays(1), 55.6759142, 12.5691285);
        var firstClock = TimeOnly.ParseExact(first.SunriseTime, "HH:mm", CultureInfo.InvariantCulture);
        var secondClock = TimeOnly.ParseExact(second.SunriseTime, "HH:mm", CultureInfo.InvariantCulture);
        var change = secondClock.ToTimeSpan() - firstClock.ToTimeSpan();

        Assert.InRange(change.TotalMinutes, minDelta, maxDelta);
    }
}
