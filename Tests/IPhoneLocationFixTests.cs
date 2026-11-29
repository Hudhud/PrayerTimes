using SalahTimes.iOS;
using Xunit;

namespace PrayerTimes.Tests;

public sealed class IPhoneLocationFixTests
{
    [Theory]
    [InlineData(0, 8)]
    [InlineData(60, 1000)]
    public void RecentPreciseFixesCanSelectACityAutomatically(double ageSeconds, double accuracyMetres)
    {
        Assert.Equal(LocationFixQuality.Precise, LocationFix.Classify(ageSeconds, accuracyMetres, true));
    }

    [Theory]
    [InlineData(1001, true)]
    [InlineData(8, false)]
    public void CoarseFixesOrReducedPermissionRequireConfirmation(double accuracyMetres, bool precisePermission)
    {
        Assert.Equal(LocationFixQuality.Approximate, LocationFix.Classify(2, accuracyMetres, precisePermission));
    }

    [Theory]
    [InlineData(61, 8)]
    [InlineData(-2, 8)]
    [InlineData(double.NaN, 8)]
    [InlineData(2, -1)]
    [InlineData(2, 0)]
    [InlineData(2, double.NaN)]
    [InlineData(2, double.PositiveInfinity)]
    public void StaleOrInvalidFixesCannotSuggestACity(double ageSeconds, double accuracyMetres)
    {
        Assert.Equal(LocationFixQuality.Invalid, LocationFix.Classify(ageSeconds, accuracyMetres, true));
    }
}
