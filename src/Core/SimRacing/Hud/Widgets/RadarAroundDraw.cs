using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class RadarAroundDraw
{
    public const double CarWidthShare = 0.42, ArrowReach = 2.2;
    public const int DotBody = 5;
    private const int GlowSteps = 8;

    public static Color CarColor(HudPainter p, TelemetryFrame f, int car, int side, double dist, double range, bool byClass)
    {
        if (side != 0) return p.P.Danger;
        if (byClass && f.Session.ByCar.TryGetValue(car, out var driver)) return p.ClassColor(f.Session, driver.ClassId);
        double t = Math.Clamp(1 - dist / range, 0, 1);
        var far = HudPalette.Mix(p.P.Surface, p.P.Text, 0.55);
        return t < 0.5 ? HudPalette.Mix(far, p.P.Warn, t * 2) : HudPalette.Mix(p.P.Warn, p.P.Danger, (t - 0.5) * 2);
    }

    public static Color Edge(HudPainter p) => HudPalette.Alpha(p.P.Bg, 235);

    public static void Car(HudPainter p, float x, float y, float degrees, float length, float width, Color fill, Color edge)
    {
        var g = p.G;
        var state = g.Save();
        g.TranslateTransform(x, y);
        if (degrees != 0) g.RotateTransform(degrees);
        var r = new RectangleF(-width / 2, -length / 2, width, length);
        float radius = Math.Min(width, length) * 0.25f;
        p.Fill(r, fill, radius);
        p.Outline(r, edge, Math.Max(1, 1.5f * p.Density), radius);
        g.Restore(state);
    }

    public static void Silhouette(HudPainter p, RectangleF r, Color fill, Color edge, Color? glass = null, int body = 0)
    {
        if (body == DotBody)
        {
            DotCar(p, r, fill, edge, glass);
            return;
        }
        if (body != 0 && RadarBodies.Draw(p, r, fill, edge, glass, body)) return;
        float d = p.Density, radius = Math.Min(r.Width, r.Height) * 0.3f;
        p.Fill(r.Inflated(-0.75f, -0.75f), fill, radius);
        p.Outline(r, edge, Math.Max(1, 1.2f * d), radius);
        if (r.Width < 7 * d || r.Height < 12 * d) return;
        float inset = Math.Max(1.5f * d, r.Width * 0.2f);
        var screen = new RectangleF(r.X + inset, r.Y + r.Height * 0.22f, r.Width - 2 * inset, Math.Max(2 * d, r.Height * 0.15f));
        p.Fill(screen, glass ?? HudPalette.Mix(fill, p.P.Bg, 0.55), Math.Min(screen.Width, screen.Height) * 0.4f);
    }

    private static void DotCar(HudPainter p, RectangleF r, Color fill, Color edge, Color? glass)
    {
        float radius = Math.Max(2 * p.Density, Math.Min(r.Width * 0.62f, r.Height / 2));
        float x = r.X + r.Width / 2, y = r.Y + r.Height / 2;
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        p.Dot(x, y, radius + Math.Max(1, 1.2f * p.Density), edge);
        p.Dot(x, y, radius, fill);
        if (glass is { } inner && radius > 4 * p.Density) p.Dot(x, y, radius * 0.45f, inner);
        g.SmoothingMode = old;
    }

    public static void Shape(HudPainter p, float x, float y, float degrees, float length, float width, Color fill, Color edge, Color? glass = null, int body = 0)
    {
        var g = p.G;
        var state = g.Save();
        g.TranslateTransform(x, y);
        if (degrees != 0) g.RotateTransform(degrees);
        Silhouette(p, new RectangleF(-width / 2, -length / 2, width, length), fill, edge, glass, body);
        g.Restore(state);
    }

    public static void OffRing(HudPainter p, float x, float y, float radius) =>
        p.G.DrawEllipse(p.Pen(p.P.Warn, Math.Max(1.5f, 2 * p.Density)), x - radius, y - radius, radius * 2, radius * 2);

    public static void Glow(HudPainter p, float cx, float cy, float r, float angle, double closeness, Color c)
    {
        double t = Math.Round(Math.Clamp(closeness, 0, 1) * GlowSteps) / GlowSteps;
        if (t <= 0) return;
        float sweep = (float)((0.18 + 0.35 * t) * 180 / Math.PI);
        float start = angle * 180 / MathF.PI - sweep / 2;
        var pen = p.Pen(HudPalette.Alpha(c, (int)(255 * (0.25 + 0.65 * t))), (float)(3 + 5 * t) * p.Density);
        p.G.DrawArc(pen, cx - r, cy - r, r * 2, r * 2, start, sweep);
    }

    public static void Arrow(HudPainter p, float cx, float cy, float r, float angle, double fade, PointF[] into, Color? color = null)
    {
        float d = p.Density, x = cx + MathF.Cos(angle) * r, y = cy + MathF.Sin(angle) * r;
        float c = MathF.Cos(angle), s = MathF.Sin(angle);
        PointF At(float ax, float ay) => new(x + ax * c - ay * s, y + ax * s + ay * c);
        into[0] = At(6 * d, 0);
        into[1] = At(-4 * d, -5 * d);
        into[2] = At(-1.5f * d, 0);
        into[3] = At(-4 * d, 5 * d);
        int alpha = (int)(255 * (0.25 + 0.6 * Math.Clamp(fade, 0, 1)));
        p.G.FillPolygon(p.Brush(color ?? HudPalette.Alpha(p.P.Text, alpha)), into);
    }

    private const float LabelAngle = -MathF.PI / 4;
    private const int RingAlpha = 120;

    public static void Rings(HudPainter p, float cx, float cy, float ppm, double range, Config.HudUnits units, RectangleF room, float within = 0, int count = RadarRingLook.AutoCount, int alpha = RingAlpha)
    {
        double step = RadarRingLook.Step(range, count), end = range - step * 0.01;
        bool auto = count <= 0;
        var pen = p.Pen(HudPalette.Alpha(p.P.Text, alpha), Math.Max(1, 1.25f * p.Density));
        for (double m = step; m < end; m += step)
        {
            float r = (float)(m * ppm);
            p.G.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
        }
        var font = p.Tiny;
        float d = p.Density, lh = p.LineHeight(font), pad = 3 * d;
        int every = 1;
        while (every < 4 && step * every * ppm * MathF.Sin(-LabelAngle) < lh + 2 * pad) every++;
        var back = HudPalette.Alpha(p.PanelColor, Math.Max(p.PanelAlpha, 200));
        float cos = MathF.Cos(LabelAngle), sin = MathF.Sin(LabelAngle);
        int n = 0;
        for (double m = step; m < end; m += step, n++)
        {
            if (auto && step == 5 && n % 2 == 0 || (n + 1) % every != 0) continue;
            string text = RaceFormat.Distance(m, units);
            float r = (float)(m * ppm), w = p.Measure(text, font) + 2 * pad;
            var box = new RectangleF(cx + r * cos - w / 2, cy + r * sin - lh / 2, w, lh);
            if (!room.Contains(box) || within > 0 && !Inside(box, cx, cy, within)) continue;
            p.Fill(box, back, lh / 2);
            p.Text(text, font, p.P.Muted, box, HAlign.Center, VAlign.Center, false);
        }
    }

    private static bool Inside(RectangleF box, float cx, float cy, float radius)
    {
        float x = Math.Max(Math.Abs(box.Left - cx), Math.Abs(box.Right - cx)), y = Math.Max(Math.Abs(box.Top - cy), Math.Abs(box.Bottom - cy));
        return x * x + y * y <= radius * radius;
    }

    public static float ScreenDegrees(PointF heading, float viewAngle)
    {
        float c = MathF.Cos(viewAngle), s = MathF.Sin(viewAngle);
        float x = c * heading.X - s * heading.Y, y = s * heading.X + c * heading.Y;
        return MathF.Atan2(x, -y) * 180 / MathF.PI;
    }

    public static GraphicsPath Line(PointF[] centerline)
    {
        var path = new GraphicsPath();
        if (centerline.Length > 1) path.AddPolygon(centerline);
        return path;
    }
}
