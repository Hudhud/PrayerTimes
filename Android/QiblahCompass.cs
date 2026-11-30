using Android.Graphics;
using Android.Views;
using Path = Android.Graphics.Path;

namespace SalahTimes.AndroidApp;

public sealed partial class MainActivity
{
    private sealed class QiblahCompass : View
    {
        private readonly Paint paint = new(PaintFlags.AntiAlias) { StrokeCap = Paint.Cap.Round };
        private readonly Path marker = new();
        private readonly RectF arc = new();
        private readonly int maximumDiameter;
        private readonly string[] cardinals;
        private double? bearing;
        private double? turn;
        private bool aligned;

        internal QiblahCompass(MainActivity activity) : base(activity)
        {
            maximumDiameter = activity.Dp(385);
            cardinals = ["N", activity.T("Ø", "E"), "S", activity.T("V", "W")];
            ImportantForAccessibility = ImportantForAccessibility.No;
            Background = activity.Rounded(Surface, 18, Outline);
        }

        internal void SetPosition(double? trueBearing, double? turnFromHeading, bool isAligned)
        {
            if (bearing == trueBearing && turn == turnFromHeading && aligned == isAligned)
            {
                return;
            }
            bearing = trueBearing;
            turn = turnFromHeading;
            aligned = isAligned;
            Invalidate();
        }

        protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
        {
            var width = MeasureSpec.GetSize(widthMeasureSpec);
            SetMeasuredDimension(width, Math.Min(width, maximumDiameter));
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            var centerX = Width / 2f;
            var centerY = Height / 2f;
            var radius = Math.Min(centerX, centerY) * 0.84f;
            var rotation = turn is { } turnDegrees && bearing is { } bearingDegrees
                ? turnDegrees - bearingDegrees : 0;
            canvas.Save();
            canvas.Translate(centerX, centerY);

            paint.SetStyle(Paint.Style.Stroke);
            paint.StrokeWidth = radius * 0.010f;
            paint.Color = Outline;
            canvas.DrawCircle(0, 0, radius, paint);
            canvas.DrawCircle(0, 0, radius * 0.57f, paint);
            DrawTicks(canvas, radius, rotation);
            DrawCardinals(canvas, radius, rotation);

            if (bearing is { } degrees)
            {
                var markerAngle = turn ?? degrees;
                var markerCenter = CompassPoint(markerAngle, radius * 0.47f);
                paint.Color = AccentOutline;
                paint.StrokeWidth = radius * 0.012f;
                canvas.DrawLine(0, 0, markerCenter.X, markerCenter.Y, paint);
                DrawKaaba(canvas, markerCenter, radius * 0.12f);
            }

            paint.SetStyle(Paint.Style.Fill);
            paint.Color = Muted;
            canvas.DrawCircle(0, 0, radius * 0.022f, paint);
            DrawAlignmentMark(canvas, radius);
            canvas.Restore();
        }

        private void DrawTicks(Canvas canvas, float radius, double rotation)
        {
            for (var i = 0; i < 72; i++)
            {
                var strong = i % 6 == 0;
                var angle = i * 5 + rotation;
                var outside = CompassPoint(angle, radius * 0.95f);
                var inside = CompassPoint(angle, radius * (strong ? 0.84f : 0.90f));
                paint.Color = strong ? Muted : Outline;
                paint.StrokeWidth = radius * (strong ? 0.012f : 0.009f);
                canvas.DrawLine(inside.X, inside.Y, outside.X, outside.Y, paint);
            }
        }

        private void DrawCardinals(Canvas canvas, float radius, double rotation)
        {
            paint.SetStyle(Paint.Style.Fill);
            paint.TextAlign = Paint.Align.Center;
            paint.SetTypeface(Typeface.DefaultBold);
            var scale = Resources?.Configuration?.FontScale ?? 1;
            paint.TextSize = radius * 0.13f * Math.Clamp(scale, 1, 1.55f);
            var baseline = -(paint.Ascent() + paint.Descent()) / 2;
            for (var i = 0; i < cardinals.Length; i++)
            {
                var position = CompassPoint(i * 90 + rotation, radius * 0.70f);
                paint.Color = i == 0 ? Text : Muted;
                canvas.DrawText(cardinals[i], position.X, position.Y + baseline, paint);
            }
        }

        private void DrawKaaba(Canvas canvas, (float X, float Y) position, float size)
        {
            canvas.Save();
            canvas.Translate(position.X, position.Y);
            canvas.Scale(size, size);
            paint.SetStyle(Paint.Style.Fill);
            paint.Color = AccentSurface;
            canvas.DrawCircle(0, 0, 1.22f, paint);
            paint.Color = Accent;
            paint.SetStyle(Paint.Style.Stroke);
            paint.StrokeWidth = 0.095f;
            paint.StrokeJoin = Paint.Join.Round;
            marker.Reset();
            marker.MoveTo(-0.67f, -0.34f);
            marker.LineTo(0, -0.66f);
            marker.LineTo(0.67f, -0.34f);
            marker.LineTo(0.67f, 0.44f);
            marker.LineTo(0, 0.76f);
            marker.LineTo(-0.67f, 0.44f);
            marker.Close();
            marker.MoveTo(-0.67f, -0.34f);
            marker.LineTo(0, -0.02f);
            marker.LineTo(0.67f, -0.34f);
            marker.MoveTo(0, -0.02f);
            marker.LineTo(0, 0.76f);
            canvas.DrawPath(marker, paint);
            canvas.Restore();
        }

        private void DrawAlignmentMark(Canvas canvas, float radius)
        {
            paint.SetStyle(Paint.Style.Fill);
            paint.Color = aligned ? CurrentAccent : Text;
            marker.Reset();
            marker.MoveTo(-radius * 0.063f, -radius * 1.12f);
            marker.LineTo(radius * 0.063f, -radius * 1.12f);
            marker.LineTo(0, -radius * 1.02f);
            marker.Close();
            canvas.DrawPath(marker, paint);
            if (aligned)
            {
                arc.Set(-radius, -radius, radius, radius);
                paint.SetStyle(Paint.Style.Stroke);
                paint.StrokeWidth = radius * 0.029f;
                canvas.DrawArc(arc, -113, 46, false, paint);
            }
        }

        private static (float X, float Y) CompassPoint(double degrees, float radius)
        {
            var angle = degrees * Math.PI / 180;
            return ((float)(Math.Sin(angle) * radius), (float)(-Math.Cos(angle) * radius));
        }
    }
}
