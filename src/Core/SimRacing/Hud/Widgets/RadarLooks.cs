using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class RadarWidget
{
    private const int ArcSectors = 9;
    private const double SampleOverlap = -1.6, SampleLoop = 8;
    private const int SampleCar = TelemetryFrame.MaxCars - 1;
    private readonly List<RadarCar> _withSample = new(TelemetryFrame.MaxCars);

    private static double SampleOffset(HudPainter p, double now) =>
        p.ReducedMotion ? SampleOverlap : -5.5 + 7 * Math.Sin(2 * Math.PI * now / SampleLoop);

    private static CarSides SampleSides(double offset, double length) => Math.Abs(offset) < length ? CarSides.Left : CarSides.Clear;

    private IReadOnlyList<RadarCar> WithSample(HudPainter p, HudView v, IReadOnlyList<RadarCar> cars)
    {
        if (!p.IsPreview || p.ReducedMotion) return cars;
        _withSample.Clear();
        for (int i = 0; i < cars.Count; i++) if (cars[i].CarIdx != SampleCar) _withSample.Add(cars[i]);
        double at = SampleOffset(p, v.Now);
        _withSample.Add(new RadarCar(SampleCar, at, Math.Abs(at) < (v.Race.Radar.CarLength ?? RadarAround.DefaultCarLength) * 1.2 ? RadarLane.Left : RadarLane.Inline));
        return _withSample;
    }
    private readonly double[] _arcHeat = new double[ArcSectors];
    private readonly bool[] _arcClosing = new bool[ArcSectors], _arcBeside = new bool[ArcSectors];
    private readonly RadarEase _sideEase = new(TelemetryFrame.MaxCars, 10), _arcEase = new(ArcSectors, 6);

    private static int Body(HudView v) => v.Options.Choice("carShape") switch { "gt" => 1, "proto" => 2, "open" => 3, "stock" => 4, "dot" => 5, _ => 0 };

    internal static double? OverlapLengths(double offset, double? carLength) =>
        carLength is > 0 and var l && Math.Abs(offset) < l * RadarAround.AlongsideReach ? offset / l : null;

    internal static string OverlapWords(double lengths) =>
        Math.Abs(lengths) < 0.1 ? "Level" : PooledText.Number("", Math.Abs(lengths), "0.0", Inv, lengths > 0 ? " car ahead" : " car back");

    private static string? Overlap(HudView v, IReadOnlyList<RadarCar> cars, double? length)
    {
        if (!v.Options.Bool("overlap") || length is null) return null;
        for (int i = 0; i < cars.Count; i++)
            if (cars[i].Lane != RadarLane.Inline && OverlapLengths(cars[i].Offset, length) is { } k) return OverlapWords(k);
        return null;
    }

    private void DrawSides(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        var cars = v.Race.Radar.Gather(f, v.Options.Number("range"));
        double? length = v.Race.Radar.CarLength;
        double l = length ?? RadarAround.DefaultCarLength;
        var parts = WordParts(p, v, "radar.sides", p.Bounds.Inflated(-2 * d, -4 * d));
        var area = parts.Radar;
        float barW = Math.Clamp(area.Width * 0.07f, 6 * d, 14 * d);
        var left = new RectangleF(area.X, area.Y, barW, area.Height);
        var right = new RectangleF(area.Right - barW, area.Y, barW, area.Height);
        bool any = false;
        for (int i = 0; i < cars.Count; i++) any |= cars[i].Lane != RadarLane.Inline;
        bool sample = !any && p.IsPreview;
        SideTrack(p, left, l);
        SideTrack(p, right, l);
        int leftN = 0, rightN = 0;
        _sideEase.Begin(v.Now, p.ReducedMotion);
        for (int i = 0; i < cars.Count; i++)
        {
            var c = cars[i];
            if (c.Lane == RadarLane.Inline || (uint)c.CarIdx >= TelemetryFrame.MaxCars) continue;
            double offset = _sideEase.Toward(c.CarIdx, c.Offset);
            if (c.Lane == RadarLane.Left) SideCar(p, left, offset, l, leftN++ > 0);
            else SideCar(p, right, offset, l, rightN++ > 0);
        }
        _sideEase.End();
        double sampleAt = SampleOffset(p, v.Now);
        if (sample) SideCar(p, left, sampleAt, l, false);
        var sides = sample ? SampleSides(sampleAt, l) : f.Sides;
        string? overlap = sample && v.Options.Bool("overlap") ? (sides == CarSides.Clear ? null : OverlapWords(sampleAt / l)) : Overlap(v, cars, length);
        Word(p, parts.Word, sides, false, overlap);
    }

    private static void SideTrack(HudPainter p, RectangleF bar, double length)
    {
        float d = p.Density, radius = p.CornerRadius(4);
        p.Fill(bar, HudPalette.Alpha(p.PanelColor, Math.Max(p.PanelAlpha, 150)), radius);
        p.Outline(bar, HudPalette.Alpha(p.P.LineStrong, 150), 1, radius);
        float half = bar.Height / 2, cy = bar.Y + half, me = half / 2;
        p.Fill(new RectangleF(bar.X + 2 * d, cy - me, bar.Width - 4 * d, me * 2), HudPalette.Alpha(p.P.Heading, 30), radius);
    }

    private static void SideCar(HudPainter p, RectangleF bar, double offset, double length, bool second)
    {
        float half = bar.Height / 2, cy = bar.Y + half, k = half / (float)(2 * length);
        float mid = cy - (float)(offset * k), span = (float)(length * k);
        var seg = RectangleF.Intersect(new RectangleF(bar.X, mid - span / 2, bar.Width, span), bar);
        if (seg.Height <= 0) return;
        float radius = p.CornerRadius(4);
        p.Fill(bar, HudPalette.Alpha(p.P.Danger, second ? 40 : 60), radius);
        p.Glow(seg, p.P.Danger, radius);
        p.Fill(seg, second ? HudPalette.Mix(p.P.Danger, p.P.Warn, 0.4) : p.P.Danger, radius);
    }

    private void DrawArc(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        double range = v.Options.Number("range"), now = v.Now;
        var cars = WithSample(p, v, v.Race.Radar.Gather(f, range));
        double? length = v.Race.Radar.CarLength;
        p.Panel();
        var parts = WordParts(p, v, "radar.arc", p.Bounds.Inflated(-6 * d, -6 * d));
        var b = parts.Radar;
        float carW = Math.Max(8 * d, Math.Min(b.Width * 0.1f, 18 * d)), carH = carW * 2.1f;
        var labelFont = p.Font(12, true);
        bool showGap = v.Options.Bool("distances");
        float labelH = showGap ? p.LineHeight(labelFont) + 4 * d : 0;
        float radius = Math.Min(b.Width / 2 - 8 * d, b.Height - carH / 2 - 8 * d - labelH);
        if (radius < 16 * d) return;
        float cx = b.X + b.Width / 2, cy = b.Y + (b.Height - (carH / 2 + radius + labelH)) / 2 + carH / 2;
        Array.Clear(_arcHeat);
        Array.Clear(_arcClosing);
        Array.Clear(_arcBeside);
        float ppm = (float)(radius / range);
        RadarCar? nearest = null;
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var ring = p.Pen(HudPalette.Alpha(p.P.LineStrong, 90), 1);
        g.DrawArc(ring, cx - radius * 0.5f, cy - radius * 0.5f, radius, radius, 0, 180);
        g.DrawLine(ring, cx - radius, cy, cx + radius, cy);
        for (int i = 0; i < cars.Count; i++)
        {
            var c = cars[i];
            bool beside = c.Lane != RadarLane.Inline;
            double rate = Rate(c.CarIdx, c.Offset, now);
            if (c.Offset > 0 && !beside) continue;
            double x = (int)c.Lane * RadarAround.LaneMetres, y = -c.Offset;
            double dist = Math.Sqrt(x * x + y * y);
            double deg = beside ? c.Lane == RadarLane.Right ? 0 : 180 : Math.Clamp(Math.Atan2(y, x) * 180 / Math.PI, 0, 180);
            int sector = Math.Clamp((int)(deg / 180 * ArcSectors), 0, ArcSectors - 1);
            double heat = beside ? 1 : Math.Clamp(1 - dist / range, 0, 1);
            _arcHeat[sector] = Math.Max(_arcHeat[sector], heat);
            _arcClosing[sector] |= rate > ClosingRate;
            _arcBeside[sector] |= beside;
            if (!beside && c.Lane == RadarLane.Inline && nearest is null) nearest = c;
            float px = cx + (float)(x * ppm), py = cy + (float)(Math.Max(0, y) * ppm);
            if (Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy)) <= radius - 8 * d)
                p.Dot(px, py, 3.5f * d, LaneColor(p, v, c.CarIdx, c.Offset, (int)c.Lane, range, length));
        }
        _arcEase.Begin(now, p.ReducedMotion);
        for (int i = 0; i < ArcSectors; i++) _arcHeat[i] = _arcEase.Toward(i, _arcHeat[i], true);
        _arcEase.End();
        float sweep = 180f / ArcSectors, gap = 2.5f, stroke = Math.Max(6 * d, radius * 0.12f), rr = radius - stroke / 2;
        for (int i = 0; i < ArcSectors; i++)
        {
            double t = _arcHeat[i] < 0.02 ? 0 : _arcHeat[i];
            Color color;
            if (t <= 0) color = HudPalette.Alpha(p.P.LineStrong, 70);
            else
            {
                var hue = _arcBeside[i] || t > 0.8 ? p.P.Danger : _arcClosing[i] ? p.P.Warn : HudPalette.Mix(p.P.Muted, p.P.Warn, 0.4);
                color = HudPalette.Alpha(hue, (int)(255 * (0.35 + 0.65 * t)));
            }
            float start = 180 - (i + 1) * sweep + gap / 2;
            if (t > 0 && p.P.Dark && !p.ReducedGlow) g.DrawArc(p.Pen(HudPalette.Alpha(color, 50), stroke + 6 * d), cx - rr, cy - rr, rr * 2, rr * 2, start, sweep - gap);
            g.DrawArc(p.Pen(color, stroke), cx - rr, cy - rr, rr * 2, rr * 2, start, sweep - gap);
        }
        g.SmoothingMode = old;
        RadarAroundDraw.Silhouette(p, new RectangleF(cx - carW / 2, cy - carH / 2, carW, carH), p.P.Heading, RadarAroundDraw.Edge(p), p.P.Player, Body(v));
        if (showGap && nearest is { } n)
        {
            double gapM = Math.Max(0, Math.Abs(n.Offset) - (length ?? RadarAround.DefaultCarLength));
            string text = RaceFormat.Distance(gapM, v.Units);
            if (length is null) text = RaceFormat.About(text);
            var ink = gapM < NearMetres ? p.P.DangerText : gapM < CloseMetres ? p.P.WarnText : p.P.Muted;
            p.Text(text, labelFont, ink, new RectangleF(cx - radius, cy + radius + 4 * d, radius * 2, labelH - 4 * d), HAlign.Center, VAlign.Center, false);
        }
        Word(p, parts.Word, f.Sides, true, Overlap(v, cars, length));
    }
}

internal sealed class RadarEase
{
    private readonly double[] _value;
    private readonly bool[] _seen, _touched;
    private readonly double _rate;
    private double _at = double.NaN, _k;

    public RadarEase(int count, double rate)
    {
        _value = new double[count];
        _seen = new bool[count];
        _touched = new bool[count];
        _rate = rate;
    }

    public void Begin(double now, bool snap)
    {
        double dt = double.IsNaN(_at) ? -1 : now - _at;
        _at = now;
        _k = snap || dt < 0 || dt > 1 ? 1 : 1 - Math.Exp(-dt * _rate);
        Array.Clear(_touched);
    }

    public double Toward(int i, double target, bool keep = false)
    {
        _touched[i] = true;
        if (!_seen[i] && !keep) _value[i] = target;
        else _value[i] += (target - _value[i]) * _k;
        _seen[i] = true;
        return _value[i];
    }

    public void End()
    {
        for (int i = 0; i < _seen.Length; i++) if (!_touched[i]) _seen[i] = false;
    }
}

internal static class RadarBodies
{
    private static readonly PointF[] Gt = { new(0.2f, 0), new(0.8f, 0), new(0.97f, 0.1f), new(1, 0.3f), new(1, 0.86f), new(0.9f, 1), new(0.1f, 1), new(0, 0.86f), new(0, 0.3f), new(0.03f, 0.1f) };
    private static readonly PointF[] Proto = { new(0.4f, 0), new(0.6f, 0), new(0.82f, 0.18f), new(1, 0.42f), new(1, 0.9f), new(0.88f, 1), new(0.12f, 1), new(0, 0.9f), new(0, 0.42f), new(0.18f, 0.18f) };
    private static readonly PointF[] Stock = { new(0.08f, 0), new(0.92f, 0), new(1, 0.06f), new(1, 0.95f), new(0.94f, 1), new(0.06f, 1), new(0, 0.95f), new(0, 0.06f) };
    private static readonly PointF[] OpenBody = { new(0.42f, 0.06f), new(0.58f, 0.06f), new(0.64f, 0.4f), new(0.68f, 0.62f), new(0.66f, 0.9f), new(0.34f, 0.9f), new(0.32f, 0.62f), new(0.36f, 0.4f) };
    private static readonly RectangleF[] OpenParts = { new(0.04f, 0, 0.92f, 0.07f), new(0.12f, 0.91f, 0.76f, 0.09f) };
    private static readonly RectangleF[] OpenWheels = { new(0, 0.13f, 0.2f, 0.17f), new(0.8f, 0.13f, 0.2f, 0.17f), new(0, 0.66f, 0.22f, 0.2f), new(0.78f, 0.66f, 0.22f, 0.2f) };

    public static bool Draw(HudPainter p, RectangleF r, Color fill, Color edge, Color? glass, int body)
    {
        float d = p.Density;
        if (r.Width < 6 * d || r.Height < 10 * d) return false;
        var g = p.G;
        var glassColor = glass ?? HudPalette.Mix(fill, p.P.Bg, 0.55);
        float e = Math.Max(1, 1.2f * d);
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (body == 3)
        {
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width, r.Height);
            var wheel = p.Brush(HudPalette.Mix(edge, fill, 0.15));
            foreach (var w in OpenWheels) g.FillRectangle(wheel, w);
            g.Restore(state);
            state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Outlined(p, r, OpenBody, fill, edge, e);
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width, r.Height);
            var brush = p.Brush(fill);
            foreach (var part in OpenParts) g.FillRectangle(brush, part);
            g.FillEllipse(p.Brush(glassColor), 0.43f, 0.44f, 0.14f, 0.1f);
            g.Restore(state);
            return true;
        }
        var shape = body switch { 1 => Gt, 2 => Proto, _ => Stock };
        Outlined(p, r, shape, fill, edge, e);
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width, r.Height);
        var pane = p.Brush(glassColor);
        switch (body)
        {
            case 1:
                g.FillRectangle(pane, 0.18f, 0.22f, 0.64f, 0.15f);
                g.FillRectangle(p.Brush(edge), 0.06f, 0.92f, 0.88f, 0.05f);
                break;
            case 2:
                g.FillEllipse(pane, 0.32f, 0.3f, 0.36f, 0.24f);
                g.FillRectangle(p.Brush(edge), 0.04f, 0.92f, 0.92f, 0.05f);
                break;
            default:
                g.FillRectangle(pane, 0.12f, 0.24f, 0.76f, 0.13f);
                g.FillRectangle(pane, 0.16f, 0.74f, 0.68f, 0.08f);
                break;
        }
        g.Restore(state);
        return true;
    }

    private static void Outlined(HudPainter p, RectangleF r, PointF[] shape, Color fill, Color edge, float e)
    {
        var g = p.G;
        var state = g.Save();
        g.TranslateTransform(r.X - e, r.Y - e);
        g.ScaleTransform(r.Width + 2 * e, r.Height + 2 * e);
        g.FillPolygon(p.Brush(edge), shape);
        g.Restore(state);
        state = g.Save();
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width, r.Height);
        g.FillPolygon(p.Brush(fill), shape);
        g.Restore(state);
    }
}
