using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal static class PedalDials
{
    private const float Start = 150, Span = 240;

    private static int Count(in PedalInput x) => (x.ShowClutch ? 1 : 0) + (x.ShowBrake ? 1 : 0) + (x.ShowThrottle ? 1 : 0);

    public static void DrawGauges(HudPainter p, RectangleF r, in PedalInput x)
    {
        int count = Count(x);
        if (count == 0) return;
        float u = x.Unit, gap = PedalLooks.GaugeGap * u;
        var word = p.Font(Math.Max(5, 8 * u), true);
        float labels = x.Labels ? p.LineHeight(word) + 1 * u : 0;
        float col = (r.Width - gap * (count - 1)) / count, d = Math.Min(col, r.Height - labels);
        if (d < 8) return;
        float y = r.Y + (r.Height - labels - d) / 2, left = r.X + (r.Width - (col * count + gap * (count - 1))) / 2;
        if (x.ShowClutch) { Gauge(p, new RectangleF(left + (col - d) / 2, y, d, d), x.Clutch, x.ClutchInk(p), 0, x, word, labels, 0); left += col + gap; }
        if (x.ShowBrake) { Gauge(p, new RectangleF(left + (col - d) / 2, y, d, d), x.Brake, x.BrakeColor, x.Peak, x, word, labels, 1); left += col + gap; }
        if (x.ShowThrottle) Gauge(p, new RectangleF(left + (col - d) / 2, y, d, d), x.Throttle, x.ThrottleInk(p), 0, x, word, labels, 2);
    }

    private static void Gauge(HudPainter p, RectangleF box, double? value, Color color, double peak, in PedalInput x, Font word, float labels, int which)
    {
        float u = x.Unit, w = Math.Max(2, box.Width * 0.1f);
        var ring = box.Inflated(-w / 2 - 1, -w / 2 - 1);
        float cx = ring.X + ring.Width / 2, cy = ring.Y + ring.Height / 2, rr = ring.Width / 2;
        Tach.Curve(p, p.FlatPen(HudPalette.Alpha(p.P.LineStrong, 90), w), ring, Start, Span);
        double v = Math.Clamp(value ?? 0, 0, 1);
        if (value is not null && v > 0.005)
        {
            if (p.P.Dark && !p.ReducedGlow && !p.Terminal) Tach.Curve(p, p.FlatPen(HudPalette.Alpha(color, 55), w + 3 * u), ring, Start, Span * (float)v);
            Tach.Curve(p, p.FlatPen(color, w), ring, Start, Span * (float)v);
        }
        if (peak > 0.03)
        {
            double a = (Start + Span * Math.Clamp(peak, 0, 1)) * Math.PI / 180;
            p.G.DrawLine(p.Pen(p.P.Heading, Math.Max(1.2f, 1.6f * u)), cx + (rr - w) * (float)Math.Cos(a), cy + (rr - w) * (float)Math.Sin(a), cx + (rr + w * 0.7f) * (float)Math.Cos(a), cy + (rr + w * 0.7f) * (float)Math.Sin(a));
        }
        if (value is not null)
        {
            double a = (Start + Span * v) * Math.PI / 180;
            float len = rr - w * 1.2f;
            p.G.DrawLine(p.Pen(p.P.Heading, Math.Max(1.2f, 1.5f * u)), cx, cy, cx + len * (float)Math.Cos(a), cy + len * (float)Math.Sin(a));
        }
        p.Dot(cx, cy, Math.Max(1.5f, 2.2f * u), p.P.Heading);
        var font = p.Font(Math.Max(5, box.Width * 0.2f), true);
        float nh = p.LineHeight(font);
        p.Text(PedalLooks.Percent(value), font, value is > 0.02 ? p.P.Heading : p.P.Muted, new RectangleF(box.X - 2 * u, box.Bottom - nh, box.Width + 4 * u, nh), HAlign.Center, VAlign.Center, false);
        if (x.Labels) p.Text(p.LabelText(PedalLooks.Words[which]), word, p.P.Faint, new RectangleF(box.X - 6 * u, box.Bottom + 1 * u, box.Width + 12 * u, labels), HAlign.Center, VAlign.Center, false);
    }

    public static void DrawDots(HudPainter p, RectangleF r, in PedalInput x)
    {
        int count = Count(x);
        if (count == 0) return;
        float u = x.Unit, gap = PedalLooks.DotGap * u;
        var font = p.Font(Math.Max(6, 11 * u), true);
        var word = p.Font(Math.Max(5, 8 * u), true);
        float numbers = p.LineHeight(font), labels = x.Labels ? p.LineHeight(word) : 0;
        float col = (r.Width - gap * (count - 1)) / count, d = Math.Min(col, r.Height - numbers - labels - 4 * u);
        if (d < 6) return;
        float top = r.Y + (r.Height - numbers - labels - 4 * u - d) / 2, left = r.X + (r.Width - (col * count + gap * (count - 1))) / 2;
        if (x.ShowClutch) { Dot(p, left, col, top, d, numbers, labels, x.Clutch, x.ClutchInk(p), 0, x, font, word, 0); left += col + gap; }
        if (x.ShowBrake) { Dot(p, left, col, top, d, numbers, labels, x.Brake, x.BrakeColor, x.Peak, x, font, word, 1); left += col + gap; }
        if (x.ShowThrottle) Dot(p, left, col, top, d, numbers, labels, x.Throttle, x.ThrottleInk(p), 0, x, font, word, 2);
    }

    internal static float DotRadius(double? value, float full) => value is { } v && v > 0.005 ? full * (float)Math.Sqrt(Math.Clamp(v, 0, 1)) : 0;

    private static void Dot(HudPainter p, float left, float col, float top, float d, float numbers, float labels, double? value, Color color, double peak, in PedalInput x, Font font, Font word, int which)
    {
        float u = x.Unit, cx = left + col / 2, cy = top + numbers + 2 * u + d / 2, full = d / 2 - 1;
        p.Text(PedalLooks.Percent(value), font, value is > 0.02 ? p.P.Heading : p.P.Muted, new RectangleF(left - 6 * u, top, col + 12 * u, numbers), HAlign.Center, VAlign.Center, false);
        p.Dot(cx, cy, full, HudPalette.Alpha(p.P.LineStrong, 70));
        float rad = DotRadius(value, full);
        if (rad > 0.5f)
        {
            if (p.P.Dark && !p.ReducedGlow && !p.Terminal) p.Dot(cx, cy, rad + 2.5f * u, HudPalette.Alpha(color, 60));
            p.Dot(cx, cy, rad, color);
        }
        if (peak > 0.03)
        {
            float pr = DotRadius(peak, full);
            p.G.DrawEllipse(p.Pen(p.P.Heading, Math.Max(1, 1.3f * u)), cx - pr, cy - pr, pr * 2, pr * 2);
        }
        if (x.Labels) p.Text(p.LabelText(PedalLooks.Words[which]), word, p.P.Faint, new RectangleF(left - 6 * u, cy + d / 2 + 2 * u, col + 12 * u, labels), HAlign.Center, VAlign.Center, false);
    }
}
