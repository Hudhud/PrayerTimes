namespace Calculation;

public enum AdhanMode { Off, Standard, Sound }

public static class AdhanPreference
{
    public static AdhanMode Resolve(string? storedMode, bool legacyEnabled) => storedMode switch
    {
        nameof(AdhanMode.Off) => AdhanMode.Off,
        nameof(AdhanMode.Standard) => AdhanMode.Standard,
        nameof(AdhanMode.Sound) => AdhanMode.Sound,
        _ => legacyEnabled ? AdhanMode.Standard : AdhanMode.Off
    };
}
