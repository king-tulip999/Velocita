using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal readonly record struct PedalInput(double? Throttle, double? Brake, double? Clutch, bool ShowThrottle, bool ShowBrake, bool ShowClutch,
    Color BrakeColor, double Peak, bool Labels, double Now, float Unit, Color? ThrottleColor = null, Color? ClutchColor = null)
{
    public Color ThrottleInk(HudPainter p) => ThrottleColor ?? p.P.ThrottleInput;

    public Color ClutchInk(HudPainter p) => ClutchColor ?? p.P.ClutchInput;
}

internal sealed class PedalSlosh
{
    private readonly double[] _last = new double[3];
    private readonly float[] _amp = new float[3];
    private double _at = double.NaN;

    public float Of(int which) => _amp[which];

    public void Update(double now, double? throttle, double? brake, double? clutch)
    {
        double dt = double.IsNaN(_at) ? 0 : now - _at;
        if (dt < 0 || dt > 1) dt = 0;
        _at = now;
        One(0, throttle, dt);
        One(1, brake, dt);
        One(2, clutch, dt);
    }

    private void One(int i, double? value, double dt)
    {
        double v = value ?? 0;
        if (dt > 0)
        {
            float push = (float)Math.Min(1, Math.Abs(v - _last[i]) / dt / 6);
            _amp[i] = Math.Max(push, _amp[i] * (float)Math.Exp(-dt * 2.2));
        }
        _last[i] = v;
    }
}

internal static class PedalLooks
{
    public const string Bars = "bars", Rings = "rings", Tubes = "tubes", Mirror = "mirror", Gauges = "gauges", Dots = "dots";
    public const float GaugeW = 40, GaugeGap = 6, DotW = 26, DotGap = 8;

    public const float PeakHoldSeconds = 2;

    public static readonly HudChoice[] Looks =
    {
        new(Bars, "Bars", "Upright bars with the numbers on top"),
        new(Rings, "Rings", "Brake and throttle as rings that fill, clutch as a thin inner ring"),
        new(Tubes, "Tubes", "Glass tubes with liquid that fills and sloshes a little"),
        new(Mirror, "Mirror bars", "Brake fills to the left and throttle to the right from a center line"),
        new(Gauges, "Gauges", "A small dial with a needle for each pedal"),
        new(Dots, "Dots", "A dot for each pedal that grows and lights as you press"),
    };

    internal static readonly string[] Words = { "Clu", "Brk", "Thr" };

    internal static double HoldPeak(double peak, double peakAt, double brake, double now, out double at)
    {
        if (brake >= peak || now - peakAt > PeakHoldSeconds || now < peakAt)
        {
            at = now;
            return brake;
        }
        at = peakAt;
        return peak;
    }

    public static void Draw(HudPainter p, TachScratch s, PedalSlosh slosh, string look, RectangleF r, in PedalInput x)
    {
        switch (look)
        {
            case Rings: DrawRings(p, r, x); break;
            case Tubes: DrawTubes(p, s, slosh, r, x); break;
            case Mirror: DrawMirror(p, r, x); break;
            case Gauges: PedalDials.DrawGauges(p, r, x); break;
            case Dots: PedalDials.DrawDots(p, r, x); break;
        }
    }

    internal static string Percent(double? v) => v is { } x ? PooledText.Number("", (long)Math.Round(Math.Clamp(x, 0, 1) * 100)) : RaceFormat.Missing;

    private static void DrawRings(HudPainter p, RectangleF r, in PedalInput x)
    {
        float u = x.Unit;
        bool left = x.ShowBrake || x.ShowClutch, right = x.ShowThrottle;
        int count = (left ? 1 : 0) + (right ? 1 : 0);
        if (count == 0) return;
        var word = p.Font(Math.Max(5, 8 * u), true);
        float labels = x.Labels ? p.LineHeight(word) + 1 * u : 0, gap = 6 * u;
        float d = Math.Min((r.Width - gap * (count - 1)) / count, r.Height - labels);
        if (d < 6) return;
        float y = r.Y + (r.Height - labels - d) / 2, x0 = r.X + (r.Width - (d * count + gap * (count - 1))) / 2;
        if (left)
        {
            Ring(p, new RectangleF(x0, y, d, d), x.ShowBrake ? x.Brake : null, x.BrakeColor, x.ShowClutch ? x.Clutch : null, x.ShowBrake ? x.Peak : 0, u, x.ClutchInk(p));
            if (x.Labels) p.Text(p.LabelText(Words[x.ShowBrake ? 1 : 0]), word, p.P.Faint, new RectangleF(x0 - 4 * u, y + d + 1 * u, d + 8 * u, labels), HAlign.Center, VAlign.Center, false);
            x0 += d + gap;
        }
        if (right)
        {
            Ring(p, new RectangleF(x0, y, d, d), x.Throttle, x.ThrottleInk(p), null, 0, u);
            if (x.Labels) p.Text(p.LabelText(Words[2]), word, p.P.Faint, new RectangleF(x0 - 4 * u, y + d + 1 * u, d + 8 * u, labels), HAlign.Center, VAlign.Center, false);
        }
    }

    private static void Ring(HudPainter p, RectangleF box, double? value, Color color, double? inner, double peak, float u, Color clutch = default)
    {
        float w = Math.Max(2, box.Width * 0.13f);
        var ring = box.Inflated(-w / 2 - 1, -w / 2 - 1);
        p.G.DrawEllipse(p.FlatPen(HudPalette.Alpha(p.P.LineStrong, 90), w), ring);
        if (value is { } v && v > 0.005)
        {
            float sweep = 360 * (float)Math.Clamp(v, 0, 1);
            if (p.P.Dark && !p.ReducedGlow && !p.Terminal) Tach.Curve(p, p.FlatPen(HudPalette.Alpha(color, 55), w + 3 * u), ring, -90, sweep);
            Tach.Curve(p, p.FlatPen(color, w), ring, -90, sweep);
        }
        if (peak > 0.03)
        {
            double a = (-90 + 360 * Math.Clamp(peak, 0, 1)) * Math.PI / 180;
            float cx = ring.X + ring.Width / 2, cy = ring.Y + ring.Height / 2, rr = ring.Width / 2;
            p.G.DrawLine(p.Pen(p.P.Heading, Math.Max(1.2f, 1.6f * u)), cx + (rr - w * 0.8f) * (float)Math.Cos(a), cy + (rr - w * 0.8f) * (float)Math.Sin(a), cx + (rr + w * 0.8f) * (float)Math.Cos(a), cy + (rr + w * 0.8f) * (float)Math.Sin(a));
        }
        float innerW = Math.Max(1.2f, w * 0.35f);
        var thin = ring.Inflated(-w / 2 - innerW / 2 - 1.5f * u, -w / 2 - innerW / 2 - 1.5f * u);
        if (inner is not null)
        {
            p.G.DrawEllipse(p.FlatPen(HudPalette.Alpha(p.P.LineStrong, 60), innerW), thin);
            if (inner is { } c && c > 0.005) Tach.Curve(p, p.FlatPen(clutch, innerW), thin, -90, 360 * (float)Math.Clamp(c, 0, 1));
        }
        var font = p.Font(Math.Max(6, box.Width * 0.24f), true);
        var shown = value ?? inner;
        p.Text(Percent(shown), font, shown is > 0.02 ? p.P.Heading : p.P.Muted, box, HAlign.Center, VAlign.Center, false);
    }

    private static void DrawTubes(HudPainter p, TachScratch s, PedalSlosh slosh, RectangleF r, in PedalInput x)
    {
        float u = x.Unit;
        int count = (x.ShowClutch ? 1 : 0) + (x.ShowBrake ? 1 : 0) + (x.ShowThrottle ? 1 : 0);
        if (count == 0) return;
        var font = p.Font(Math.Max(6, 11 * u), true);
        var word = p.Font(Math.Max(5, 8 * u), true);
        float numbers = p.LineHeight(font), labels = x.Labels ? p.LineHeight(word) : 0;
        float gap = 8 * u, w = Math.Min(18 * u, (r.Width - gap * (count - 1)) / count);
        float x0 = r.X + (r.Width - (w * count + gap * (count - 1))) / 2;
        if (x.ShowClutch) { Tube(p, s, slosh, x0, r, w, numbers, labels, x.Clutch, x.ClutchInk(p), 2, 0, x); x0 += w + gap; }
        if (x.ShowBrake) { Tube(p, s, slosh, x0, r, w, numbers, labels, x.Brake, x.BrakeColor, 1, x.Peak, x); x0 += w + gap; }
        if (x.ShowThrottle) Tube(p, s, slosh, x0, r, w, numbers, labels, x.Throttle, x.ThrottleInk(p), 0, 0, x);
    }

    private static void Tube(HudPainter p, TachScratch s, PedalSlosh slosh, float left, RectangleF r, float w, float numbers, float labels, double? value, Color color, int which, double peak, in PedalInput x)
    {
        float u = x.Unit;
        var font = p.Font(Math.Max(6, 11 * u), true);
        p.Text(Percent(value), font, value is > 0.02 ? p.P.Heading : p.P.Muted, new RectangleF(left - 6 * u, r.Y, w + 12 * u, numbers), HAlign.Center, VAlign.Center, false);
        var tube = new RectangleF(left, r.Y + numbers + 2 * u, w, r.Height - numbers - labels - 4 * u);
        float round = w / 2;
        p.Fill(tube, HudPalette.Alpha(p.P.LineStrong, 70), round);
        var inner = tube.Inflated(-1.6f * u, -1.6f * u);
        if (value is { } v && v > 0.005 && inner.Height > 2)
        {
            float level = inner.Bottom - (float)Math.Clamp(v, 0, 1) * inner.Height, ir = inner.Width / 2;
            float amp = slosh.Of(which) * inner.Width * 0.2f * (p.ReducedMotion ? 0 : 1);
            if (level > inner.Bottom - inner.Width || amp < 0.3f) p.Fill(RectangleF.FromLTRB(inner.Left, level, inner.Right, inner.Bottom), color, Math.Min(ir, (inner.Bottom - level) / 2));
            else
            {
                var path = s.Path;
                path.Reset();
                var bottom = new RectangleF(inner.X, inner.Bottom - inner.Width, inner.Width, inner.Width);
                path.AddLine(inner.Right, level, inner.Right, bottom.Y + ir);
                path.AddArc(bottom, 0, 180);
                path.AddLine(inner.Left, bottom.Y + ir, inner.Left, level);
                var wave = s.Wave;
                double phase = x.Now * 9 + which * 1.7;
                for (int i = 0; i < wave.Length; i++)
                {
                    float t = i / (float)(wave.Length - 1);
                    float clamp = Math.Min(amp, Math.Max(0, Math.Min(level - inner.Top, bottom.Y + ir - level)));
                    wave[i] = new PointF(inner.Left + t * inner.Width, level + clamp * (float)Math.Sin(phase + t * Math.PI * 1.6));
                }
                path.AddLines(wave);
                path.CloseFigure();
                p.G.FillPath(p.Brush(color), path);
            }
            if (p.P.Dark && !p.ReducedGlow && !p.Terminal) p.Fill(new RectangleF(inner.X, level, inner.Width, Math.Max(1, 1.2f * u)), HudPalette.Mix(color, p.P.Heading, 0.5));
        }
        p.Line(tube.X + w * 0.3f, tube.Y + round, tube.X + w * 0.3f, tube.Bottom - round, HudPalette.Alpha(p.P.Heading, 55), Math.Max(1, w * 0.12f));
        p.Outline(tube, HudPalette.Alpha(p.P.Heading, 60), 1, round);
        if (peak > 0.03)
        {
            float py = inner.Bottom - (float)Math.Clamp(peak, 0, 1) * inner.Height;
            p.Line(tube.X - 2 * u, py, tube.Right + 2 * u, py, p.P.Heading, Math.Max(1.2f, 1.6f * u));
        }
        if (x.Labels) p.Text(p.LabelText(Words[which == 2 ? 0 : which == 1 ? 1 : 2]), p.Font(Math.Max(5, 8 * u), true), p.P.Faint, new RectangleF(left - 6 * u, tube.Bottom + 2 * u, w + 12 * u, labels), HAlign.Center, VAlign.Center, false);
    }

    private static void DrawMirror(HudPainter p, RectangleF r, in PedalInput x)
    {
        float u = x.Unit;
        var font = p.Font(Math.Max(6, 12 * u), true);
        var word = p.Font(Math.Max(5, 8 * u), true);
        float numbers = p.LineHeight(font), labels = x.Labels ? p.LineHeight(word) : 0, clutch = x.ShowClutch ? 7 * u : 0;
        float barH = Math.Min(24 * u, r.Height - numbers - labels - clutch - 6 * u);
        if (barH < 3) return;
        float top = r.Y + (r.Height - numbers - barH - clutch - labels - 4 * u) / 2;
        float mid = r.X + r.Width / 2, half = r.Width / 2 - 1;
        if (x.ShowBrake) p.Text(Percent(x.Brake), font, x.Brake is > 0.02 ? x.BrakeColor : p.P.Muted, new RectangleF(r.X, top, half, numbers), HAlign.Left, VAlign.Center, false);
        if (x.ShowThrottle) p.Text(Percent(x.Throttle), font, x.Throttle is > 0.02 ? x.ThrottleInk(p) : p.P.Muted, new RectangleF(mid, top, half, numbers), HAlign.Right, VAlign.Center, false);
        var bar = new RectangleF(r.X, top + numbers + 2 * u, r.Width, barH);
        float radius = Math.Min(p.Look.Corner, 3 * u);
        p.Fill(bar, HudPalette.Alpha(p.P.LineStrong, 80), radius);
        bool glow = p.P.Dark && !p.ReducedGlow && !p.Terminal;
        if (x.ShowBrake && x.Brake is { } b && b > 0.005)
        {
            var lit = RectangleF.FromLTRB(mid - (float)Math.Clamp(b, 0, 1) * half, bar.Y, mid, bar.Bottom);
            if (glow) p.Glow(lit, x.BrakeColor, radius);
            p.Fill(lit, x.BrakeColor, radius);
        }
        if (x.ShowThrottle && x.Throttle is { } t && t > 0.005)
        {
            var lit = RectangleF.FromLTRB(mid, bar.Y, mid + (float)Math.Clamp(t, 0, 1) * half, bar.Bottom);
            if (glow) p.Glow(lit, x.ThrottleInk(p), radius);
            p.Fill(lit, x.ThrottleInk(p), radius);
        }
        if (x.ShowBrake && x.Peak > 0.03)
        {
            float px = mid - (float)Math.Clamp(x.Peak, 0, 1) * half;
            p.Line(px, bar.Y - 2 * u, px, bar.Bottom + 2 * u, p.P.Heading, Math.Max(1.2f, 1.6f * u));
        }
        p.Line(mid, bar.Y - 3 * u, mid, bar.Bottom + 3 * u, p.P.Heading, Math.Max(1, 1.4f * u));
        float y = bar.Bottom + 2 * u;
        if (x.ShowClutch)
        {
            var c = new RectangleF(r.X, y + 1 * u, r.Width, Math.Max(2, 3.5f * u));
            p.Fill(c, HudPalette.Alpha(p.P.LineStrong, 70), 1);
            if (x.Clutch is { } cl && cl > 0.005) p.Fill(new RectangleF(c.X, c.Y, c.Width * (float)Math.Clamp(cl, 0, 1), c.Height), x.ClutchInk(p), 1);
            y += clutch;
        }
        if (!x.Labels) return;
        if (x.ShowBrake) p.Text(p.LabelText(Words[1]), word, p.P.Faint, new RectangleF(r.X, y, half, labels), HAlign.Left, VAlign.Center, false);
        if (x.ShowClutch) p.Text(p.LabelText(Words[0]), word, p.P.Faint, new RectangleF(r.X, y, r.Width, labels), HAlign.Center, VAlign.Center, false);
        if (x.ShowThrottle) p.Text(p.LabelText(Words[2]), word, p.P.Faint, new RectangleF(mid, y, half, labels), HAlign.Right, VAlign.Center, false);
    }
}
