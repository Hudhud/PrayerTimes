using CoreAnimation;
using CoreGraphics;
using UIKit;

namespace SalahTimes.iOS;

internal static class PrayerTheme
{
    public static readonly UIColor Background = UIColor.FromRGB(0x10, 0x19, 0x17);
    public static readonly UIColor Surface = UIColor.FromRGB(0x18, 0x26, 0x22);
    public static readonly UIColor Outline = Contrast(0x35483F, 0x80978A);
    public static readonly UIColor Text = Contrast(0xF6F0E7, 0xFFFFFF);
    public static readonly UIColor Muted = Contrast(0xB0C2B8, 0xE0EBE4);
    public static readonly UIColor Accent = Contrast(0xFFDA87, 0xFFECBB);
    public static readonly UIColor AccentSurface = UIColor.FromRGB(0x36, 0x2E, 0x20);
    public static readonly UIColor AccentOutline = Contrast(0x8D7447, 0xDCB96F);
    public static readonly UIColor CurrentAccent = Contrast(0xA7E5CE, 0xD4FFED);
    public static readonly UIColor CurrentSurface = UIColor.FromRGB(0x22, 0x43, 0x37);
    public static readonly UIColor CurrentOutline = Contrast(0x598D79, 0xA3CFBB);
    public static readonly UIColor Warning = Contrast(0xFFB3A1, 0xFFD0C3);
    public static readonly UIColor SelectionInk = Background;
    public static readonly UIColor SwitchOn = Contrast(0x39745E, 0x437E68);

    private static UIColor Contrast(int normal, int high)
    {
        static UIColor Color(int rgb) => UIColor.FromRGB((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        var standard = Color(normal);
        var increased = Color(high);
        return UIColor.FromDynamicProvider(traits => traits.AccessibilityContrast == UIAccessibilityContrast.High
            ? increased : standard);
    }
}

internal sealed class PrayerPanel : UIStackView
{
    private UIColor outline;
    private readonly CAGradientLayer? gradient;

    public PrayerPanel(UIColor surface, UIColor outline, int radius, int inset, bool nextPrayer = false)
    {
        this.outline = outline;
        Axis = UILayoutConstraintAxis.Vertical;
        Spacing = 10;
        BackgroundColor = surface;
        LayoutMarginsRelativeArrangement = true;
        DirectionalLayoutMargins = new NSDirectionalEdgeInsets(inset, inset, inset, inset);
        Layer.CornerRadius = radius;
        Layer.BorderWidth = 1;
        ClipsToBounds = true;
        if (nextPrayer)
        {
            gradient = new CAGradientLayer
            {
                Colors = [UIColor.FromRGB(0x24, 0x43, 0x37).CGColor, UIColor.FromRGB(0x25, 0x27, 0x1B).CGColor],
                StartPoint = new CGPoint(0, 0), EndPoint = new CGPoint(1, 1)
            };
            Layer.InsertSublayer(gradient, 0);
        }
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        Layer.BorderColor = outline.GetResolvedColor(TraitCollection).CGColor;
        if (gradient is not null)
        {
            gradient.Frame = Bounds;
        }
    }

    public void UpdateAppearance(UIColor surface, UIColor border)
    {
        BackgroundColor = surface;
        outline = border;
        SetNeedsLayout();
    }
}
