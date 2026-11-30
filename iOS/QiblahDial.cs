using System.Runtime.InteropServices;
using Calculation;
using CoreGraphics;
using UIKit;

namespace SalahTimes.iOS;

internal sealed class QiblahDial : UIView
{
    private readonly UILabel[] cardinals;
    private readonly UIImageView kaaba;
    private QiblahDialPosition position;

    public QiblahDial(string east, string west)
    {
        BackgroundColor = UIColor.Clear;
        Opaque = false;
        ContentMode = UIViewContentMode.Redraw;
        IsAccessibilityElement = false;
        AccessibilityElementsHidden = true;
        var square = HeightAnchor.ConstraintEqualTo(WidthAnchor);
        square.Priority = 999; // Let the stack collapse the dial while there is no bearing.
        square.Active = true;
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

    public void Present(QiblahDialPosition next)
    {
        if (position == next)
        {
            return;
        }
        position = next;
        SetNeedsLayout();
        SetNeedsDisplay();
    }

    private CGPoint CenterPoint => new(Bounds.GetMidX(), Bounds.GetMidY());
    private double Radius => Math.Max(0, Math.Min(Bounds.Width, Bounds.Height) / 2 - 15);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var north = position.NorthAngle;
        for (var index = 0; index < cardinals.Length; index++)
        {
            var label = cardinals[index];
            label.Hidden = north is null;
            if (north is { } angle)
            {
                label.Frame = Box(Point(angle + index * 90, Radius * 0.67), 28);
            }
        }
        kaaba.Hidden = position.MarkerAngle is null;
        if (position.MarkerAngle is { } markerAngle)
        {
            kaaba.Frame = Box(Point(markerAngle, Radius * 0.82), 14);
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
        var focus = Resolved(position.IsAligned ? PrayerTheme.CurrentAccent : PrayerTheme.Text);
        var gold = Resolved(PrayerTheme.Accent);
        context.SetLineCap(CGLineCap.Round);
        context.SetLineWidth(1);
        context.SetStrokeColor(!position.IsLive && position.Level is null ? Resolved(PrayerTheme.Warning) : outline);
        context.StrokeEllipseInRect(Box(CenterPoint, Radius * 2));
        context.SetStrokeColor(outline);
        context.StrokeEllipseInRect(Box(CenterPoint, Radius * 1.04));
        if (position.NorthAngle is { } north)
        {
            for (var index = 0; index < 72; index++)
            {
                var major = index % 6 == 0;
                var angle = index * 5 + north;
                context.SetStrokeColor(major ? muted : outline);
                context.SetLineWidth(major ? 1.5f : 1f);
                StrokeLine(context, Point(angle, Radius * (major ? 0.88 : 0.94)), Point(angle, Radius * 0.98));
            }
        }

        if (position.IsAligned)
        {
            context.SetStrokeColor(focus);
            context.SetLineWidth(3);
            const double topAngle = -Math.PI / 2;
            const double arcHalfWidth = 0.2;
            context.AddArc(CenterPoint.X, CenterPoint.Y, (NFloat)Radius, (NFloat)(topAngle - arcHalfWidth),
                (NFloat)(topAngle + arcHalfWidth), false);
            context.StrokePath();
        }

        if (position.IsLive)
        {
            var top = Point(0, Radius + 12);
            var tip = Point(0, Radius + 4);
            context.SetFillColor(focus);
            context.MoveTo(top.X - 5, top.Y);
            context.AddLineToPoint(top.X + 5, top.Y);
            context.AddLineToPoint(tip.X, tip.Y);
            context.ClosePath();
            context.FillPath();
        }

        if (position.MarkerAngle is { } angleToKaaba)
        {
            var marker = Point(angleToKaaba, Radius * 0.82);
            if (position.Level is null)
            {
                context.SetLineWidth(2);
                context.SetStrokeColor(gold);
                StrokeLine(context, Point(angleToKaaba, Radius * 0.08), Point(angleToKaaba, Radius * 0.82 - 11));
            }
            context.SetFillColor(gold);
            context.FillEllipseInRect(Box(marker, 24));
            if (position.Level is null)
            {
                context.FillEllipseInRect(Box(CenterPoint, 6));
            }
        }
        if (position.Level is { } level)
        {
            DrawLevel(context, level);
        }
    }

    private void DrawLevel(CGContext context, QiblahLevel level)
    {
        var center = CenterPoint;
        var radius = Radius;
        var warning = Resolved(PrayerTheme.Warning);
        context.SetStrokeColor(warning);
        context.SetLineWidth((NFloat)Math.Max(1, radius * 0.013));
        context.StrokeEllipseInRect(Box(center, radius * 0.60));
        context.StrokeEllipseInRect(Box(center, radius * 0.134));
        if (level.IsFaceUp)
        {
            var travel = radius * 0.22;
            var bubble = new CGPoint(center.X + level.OffsetX * travel, center.Y + level.OffsetY * travel);
            context.SetFillColor(warning);
            context.FillEllipseInRect(Box(bubble, radius * 0.10));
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
