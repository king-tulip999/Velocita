using System.Drawing;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class MapMarker
{
    public const float TipReach = 1.45f;

    private readonly PointF[] _tip = new PointF[3];

    public static float Ring(float density) => Math.Max(1.5f, 2 * density);

    public static float Halo(float density) => Math.Max(1, 1.5f * density);

    public static float Outer(float r, float density) => r + Ring(density) + Halo(density);

    public void Draw(HudPainter p, float x, float y, float r, float dx, float dy, Color fill, Color? ring = null)
    {
        float d = p.Density;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        bool point = len > 0.0001f && float.IsFinite(len);
        if (point)
        {
            dx /= len;
            dy /= len;
        }
        float inner = r + Ring(d);
        Shape(p, x, y, inner + Halo(d), dx, dy, point, p.P.Bg);
        Shape(p, x, y, inner, dx, dy, point, ring ?? p.P.Heading);
        p.Dot(x, y, r, fill);
    }

    private void Shape(HudPainter p, float x, float y, float radius, float dx, float dy, bool point, Color c)
    {
        p.Dot(x, y, radius, c);
        if (!point) return;
        float cos = 1 / TipReach, sin = MathF.Sqrt(1 - cos * cos);
        float bx = dx * cos * radius, by = dy * cos * radius, px = -dy * sin * radius, py = dx * sin * radius;
        _tip[0] = new PointF(x + dx * radius * TipReach, y + dy * radius * TipReach);
        _tip[1] = new PointF(x + bx + px, y + by + py);
        _tip[2] = new PointF(x + bx - px, y + by - py);
        p.G.FillPolygon(p.Brush(c), _tip);
    }
}

internal sealed class MapMarks : IDisposable
{
    private Pen? _dash;
    private (int Color, float Width) _dashKey;

    public void Dispose()
    {
        _dash?.Dispose();
        _dash = null;
    }

    public static void Ring(HudPainter p, float x, float y, float r, Color c, float width) => p.G.DrawEllipse(p.Pen(c, width), x - r, y - r, r * 2, r * 2);

    public void BestRing(HudPainter p, float x, float y, float r)
    {
        float width = Math.Max(1.5f, 2 * p.Density);
        var color = p.P.Heading;
        var key = (color.ToArgb(), width);
        if (_dash is null || _dashKey != key)
        {
            _dash?.Dispose();
            _dash = new Pen(color, width) { DashPattern = new[] { 1.4f, 1.2f } };
            _dashKey = key;
        }
        p.Dot(x, y, r, HudPalette.Alpha(p.P.Bg, 150));
        p.G.DrawEllipse(_dash, x - r, y - r, r * 2, r * 2);
    }

    public static void NowDot(HudPainter p, float x, float y, float r)
    {
        float d = p.Density;
        if (p.P.Dark && !p.ReducedGlow)
        {
            p.Dot(x, y, r + 4 * d, HudPalette.Alpha(p.P.Accent, 30));
            p.Dot(x, y, r + 2.5f * d, HudPalette.Alpha(p.P.Accent, 60));
        }
        p.Dot(x, y, r + Math.Max(1, 1.5f * d), p.P.Heading);
        p.Dot(x, y, r, p.P.AccentText);
    }

    public static void Pulse(HudPainter p, float x, float y, float r, Color c, double now)
    {
        if (p.ReducedMotion || p.IsPreview) return;
        float ph = (float)(now % 1.4 / 1.4);
        int alpha = (int)(180 * (1 - ph)) / 12 * 12;
        if (alpha <= 0) return;
        float rr = r + 2 * p.Density + MathF.Round(ph * 10 * p.Density * 2) / 2;
        Ring(p, x, y, rr, HudPalette.Alpha(c, alpha), 2 * p.Density);
    }

    public static Font TagFont(HudPainter p) => p.Font(10.5f, true);

    public static float TagHeight(HudPainter p) => MathF.Round(17 * p.Density);

    public static float TagWidth(HudPainter p, string text) => p.Measure(text, TagFont(p)) + 10 * p.Density;

    public static RectangleF Tag(HudPainter p, float x, float centerY, string text, Color bg, HAlign align = HAlign.Left, Color? ink = null)
    {
        float w = TagWidth(p, text), h = TagHeight(p);
        float x0 = align switch { HAlign.Center => x - w / 2, HAlign.Right => x - w, _ => x };
        var box = new RectangleF(x0, centerY - h / 2, w, h);
        p.Fill(box, bg, Math.Min(4 * p.Density, h / 2));
        p.Text(text, TagFont(p), ink ?? HudPalette.On(bg), box, HAlign.Center, VAlign.Center, false);
        return box;
    }
}

internal static class Rivals
{
    public static (int Ahead, int Behind) Of(HudView v)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (me < 0 || me >= TelemetryFrame.MaxCars || f.CarLapDistPct[me] < 0) return (-1, -1);
        var s = f.Session;
        int cls = FieldOrder.ClassOf(f, me), pos = f.CarClassPosition[me];
        int ahead = -1, behind = -1;
        double aheadD = double.MaxValue, behindD = double.MaxValue, myPct = f.CarLapDistPct[me];
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            if (car == me || f.CarLapDistPct[car] < 0 || !s.ByCar.TryGetValue(car, out var driver) || !driver.Races || driver.ClassId != cls) continue;
            if (!v.ClassShown(car)) continue;
            if (pos > 0)
            {
                int theirs = f.CarClassPosition[car];
                if (theirs == pos - 1) ahead = car;
                else if (theirs == pos + 1) behind = car;
                continue;
            }
            if (f.CarOnPitRoad[car]) continue;
            double dd = FieldOrder.Wrap(f.CarLapDistPct[car], myPct);
            if (dd > 0 && dd < aheadD) { aheadD = dd; ahead = car; }
            if (dd < 0 && -dd < behindD) { behindD = -dd; behind = car; }
        }
        return (ahead, behind);
    }
}
