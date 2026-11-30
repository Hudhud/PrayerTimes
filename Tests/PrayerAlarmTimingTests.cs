using Calculation;
using SalahTimes.AndroidApp;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class PrayerAlarmTimingTests
{
    private static readonly DateTimeOffset Due = new(2026, 5, 6, 0, 14, 0, TimeSpan.FromHours(2));

    [Fact]
    public void RecoveryFallsWithinTheGracePeriodAndMovesEarlierWithoutExactAccess()
    {
        var now = Due.AddHours(-1);
        Assert.Equal(Due.AddMinutes(2), PrayerAlarmTiming.RecoveryAt(now, Due, exactAvailable: true));
        Assert.Equal(Due, PrayerAlarmTiming.RecoveryAt(now, Due, exactAvailable: false));
        Assert.Equal(now.AddHours(12), PrayerAlarmTiming.RecoveryAt(now, null, exactAvailable: false));
    }

    [Fact]
    public void OnlyCurrentUndeliveredNoticesCanBeDispatched()
    {
        var expires = Due.AddMinutes(10);
        var callback = Due.ToUnixTimeMilliseconds();
        Assert.True(PrayerAlarmTiming.CanDeliver(Due, expires, Due.AddMinutes(2), callback, 0));
        Assert.False(PrayerAlarmTiming.CanDeliver(Due, expires, Due.AddMinutes(2), callback, callback));
        Assert.False(PrayerAlarmTiming.CanDeliver(Due, expires, expires, callback, 0));
        Assert.False(PrayerAlarmTiming.CanDeliver(Due, expires, Due.AddMinutes(2), callback + 1, 0));
        Assert.False(PrayerAlarmTiming.CanDeliver(Due, expires, Due.AddTicks(-1), callback, 0));
        Assert.False(PrayerAlarmTiming.CanDeliver(Due, expires, Due.AddMinutes(2), 0, 0));
    }

    [Fact]
    public void RefreshRetainsADelayedNoticeOnlyForTheSameScheduleAndClock()
    {
        var armed = Due.ToUnixTimeMilliseconds();
        Assert.Equal(armed, PrayerAlarmTiming.ArmedDue(armed, "copenhagen", "copenhagen", clockChanged: false));
        Assert.Equal(0, PrayerAlarmTiming.ArmedDue(armed, "copenhagen", "reykjavik", clockChanged: false));
        Assert.Equal(0, PrayerAlarmTiming.ArmedDue(armed, "copenhagen", "copenhagen", clockChanged: true));
    }

    [Theory]
    [InlineData(0, false, AdhanMode.Sound)]
    [InlineData(120_000, false, AdhanMode.Sound)]
    [InlineData(120_001, true, AdhanMode.Standard)]
    [InlineData(120_001, false, AdhanMode.Off)]
    public void LateAdhanSoundFallsBackOnlyWhenVibrationIsAllowed(int milliseconds, bool vibrationAllowed, AdhanMode expected)
    {
        Assert.Equal(expected, PrayerAlarmTiming.StartDeliveryMode(Due, Due.AddMilliseconds(milliseconds),
            AdhanMode.Sound, recordingsAvailable: true, vibrationAllowed));
    }

    [Theory]
    [InlineData(true, AdhanMode.Standard)]
    [InlineData(false, AdhanMode.Off)]
    public void MissingRecordingsUseVibrationOnlyWhenAllowed(bool vibrationAllowed, AdhanMode expected)
    {
        Assert.Equal(expected, PrayerAlarmTiming.StartDeliveryMode(Due, Due, AdhanMode.Sound,
            recordingsAvailable: false, vibrationAllowed));
    }

    [Fact]
    public void ExactAndRecoveryHaveTheSameDeliveryIdentityWhenRecoveryWouldVibrate()
    {
        var recovery = Due.AddMinutes(3);
        var expires = Due.AddMinutes(10);
        var armed = Due.ToUnixTimeMilliseconds();

        Assert.Equal(AdhanMode.Sound, PrayerAlarmTiming.StartDeliveryMode(Due, Due, AdhanMode.Sound,
            recordingsAvailable: true, vibrationAllowed: true));
        Assert.Equal(AdhanMode.Standard, PrayerAlarmTiming.StartDeliveryMode(Due, recovery, AdhanMode.Sound,
            recordingsAvailable: true, vibrationAllowed: true));
        Assert.True(PrayerAlarmTiming.CanDeliver(Due, expires, Due, armed, lastSent: 0));
        Assert.False(PrayerAlarmTiming.CanDeliver(Due, expires, recovery, armed, lastSent: armed));
    }
}
