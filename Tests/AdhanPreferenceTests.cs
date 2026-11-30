using Calculation;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class AdhanPreferenceTests
{
    [Theory]
    [InlineData(null, false, AdhanMode.Off)]
    [InlineData(null, true, AdhanMode.Standard)]
    [InlineData("future-mode", true, AdhanMode.Standard)]
    [InlineData("2", false, AdhanMode.Off)]
    [InlineData("Off", true, AdhanMode.Off)]
    [InlineData("Standard", false, AdhanMode.Standard)]
    [InlineData("Sound", false, AdhanMode.Sound)]
    public void ExplicitModeOverridesLegacyPreference(string? storedMode, bool legacyEnabled, AdhanMode expected) =>
        Assert.Equal(expected, AdhanPreference.Resolve(storedMode, legacyEnabled));
}
