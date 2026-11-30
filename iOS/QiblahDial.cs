using System.Runtime.InteropServices;
using CoreGraphics;
using UIKit;

namespace SalahTimes.iOS;

internal sealed class QiblahDial : UIView
{
    private readonly UILabel[] cardinals;
    private readonly UIImageView kaaba;
    private double? bearing;
    private double? turn;
    private bool aligned;

    public QiblahDial(string east, string west)
    {
        BackgroundColor = UIColor.Clear;
        Opaque = false;
        ContentMode = UIViewContentMode.Redraw;
        IsAccessibilityElement = false;
        AccessibilityElementsHidden = true;
        HeightAnchor.ConstraintEqualTo(WidthAnchor).Active = true;
        cardinals = new[] { "N", east, "S", west }.Select((cardinal, index) => new UILabel
        {
            Text = cardinal,
            Font = UIFont.SystemFontOfSize(13, UIFontWeight.Semibold)!,
            TextColor = index == 0 ? PrayerTheme.Text : PrayerTheme.Muted,
            TextAlignment = UITextAlignment.Center
        }).ToArray();
        foreach (var label in cardinals)
        {
            AddSubview(label);
        }
        kaaba = new UIImageView(UIImage.GetSystemImage("cube.fill"))
        {
            TintColor = PrayerTheme.SelectionInk,
            ContentMode = UIViewContentMode.ScaleAspectFit,
            Hidden = true
        };
        AddSubview(kaaba);
    }

    public void Present(double? trueBearing, double? relativeBearing, bool isAligned)
    {
        if (bearing == trueBearing && turn == relativeBearing && aligned == isAligned)
        {
            return;
        }
        bearing = trueBearing;
        turn = relativeBearing;
        aligned = isAligned;
        SetNeedsLayout();
        SetNeedsDisplay();
    }

    private CGPoint CenterPoint => new(Bounds.GetMidX(), Bounds.GetMidY());
    private double Radius => Math.Max(0, Math.Min(Bounds.Width, Bounds.Height) / 2 - 15);
    private double North => turn is { } relative && bearing is { } absolute ? relative - absolute : 0;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        for (var index = 0; index < cardinals.Length; index++)
        {
            var point = Point(North + index * 90, Radius * 0.67);
            cardinals[index].Frame = Box(point, 28);
        }
        kaaba.Hidden = bearing is null;
        if (bearing is { } degrees)
        {
            kaaba.Frame = Box(Point(turn ?? degrees, Radius * 0.82), 14);
        }
    }

    public override void Draw(CGRect rect)
    {
        using var context = UIGraphics.GetCurrentContext();
        if (context is null || Radius <= 0)
        {
            return;
        }

        var outline = Resolved(PrayerTheme.Outline);
        var muted = Resolved(PrayerTheme.Muted);
        var focus = Resolved(aligned ? PrayerTheme.CurrentAccent : PrayerTheme.Text);
        var gold = Resolved(PrayerTheme.Accent);
        context.SetLineCap(CGLineCap.Round);
        context.SetLineWidth(1);
        context.SetStrokeColor(outline);
        context.StrokeEllipseInRect(Box(CenterPoint, Radius * 2));
        context.StrokeEllipseInRect(Box(CenterPoint, Radius * 1.04));
        for (var index = 0; index < 72; index++)
        {
            var major = index % 6 == 0;
            var angle = index * 5 + North;
            context.SetStrokeColor(major ? muted : outline);
            context.SetLineWidth(major ? 1.5f : 1f);
            StrokeLine(context, Point(angle, Radius * (major ? 0.88 : 0.94)), Point(angle, Radius * 0.98));
        }

        if (aligned)
        {
            context.SetStrokeColor(focus);
            context.SetLineWidth(3);
            const double topAngle = -Math.PI / 2;
            const double arcHalfWidth = 0.2;
            context.AddArc(CenterPoint.X, CenterPoint.Y, (NFloat)Radius, (NFloat)(topAngle - arcHalfWidth),
                (NFloat)(topAngle + arcHalfWidth), false);
            context.StrokePath();
        }

        var top = Point(0, Radius + 12);
        var tip = Point(0, Radius + 4);
        context.SetFillColor(focus);
        context.MoveTo(top.X - 5, top.Y);
        context.AddLineToPoint(top.X + 5, top.Y);
        context.AddLineToPoint(tip.X, tip.Y);
        context.ClosePath();
        context.FillPath();

        if (bearing is { } degrees)
        {
            var angle = turn ?? degrees;
            var marker = Point(angle, Radius * 0.82);
            context.SetLineWidth(2);
            context.SetStrokeColor(gold);
            StrokeLine(context, Point(angle, Radius * 0.08), Point(angle, Radius * 0.82 - 11));
            context.SetFillColor(gold);
            context.FillEllipseInRect(Box(marker, 24));
            context.FillEllipseInRect(Box(CenterPoint, 6));
        }
    }

    private CGColor Resolved(UIColor color) => color.GetResolvedColor(TraitCollection).CGColor;

    private CGPoint Point(double degrees, double radius)
    {
        var radians = degrees * Math.PI / 180;
        var center = CenterPoint;
        return new CGPoint(center.X + Math.Sin(radians) * radius, center.Y - Math.Cos(radians) * radius);
    }

    private static CGRect Box(CGPoint center, double size) =>
        new(center.X - size / 2, center.Y - size / 2, size, size);

    private static void StrokeLine(CGContext context, CGPoint start, CGPoint end)
    {
        context.MoveTo(start.X, start.Y);
        context.AddLineToPoint(end.X, end.Y);
        context.StrokePath();
    }
}
