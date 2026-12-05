using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Core.SimRacing.Race;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class GForceWidget : HudWidget
{
    public const string Circle = "circle", Bars = "bars", Compare = "compare", Level = "level";
    public const string TrailLine = "line", TrailDots = "dots", TrailOff = "off";
    public const double W = 340, H = 168;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] CircleParts = { "circle", "tiles" };
    private static readonly string[] CircleTiles = { "combined", "lateral", "long" };
    private static readonly string[] BarsParts = { "lateral", "long", "trace", "footer" };
    private static readonly string[] CompareParts = { "peaks", "footer" };
    private static readonly string[] ComparePeaks = { "circle", "table" };

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Compare,
            new HudChoice(Circle, "Friction circle", "A dot with a fading trail, rings and your best lap"),
            new HudChoice(Bars, "Bars and trace", "Bars from a center line and a 10 s trace"),
            new HudChoice(Compare, "Compare", "A small circle with this lap's peaks against your best lap"),
            new HudChoice(Level, "Bubble level", "A bubble that drifts like a spirit level toward the way the car is pushed, with the numbers beside it")),
        TitleRow,
        HudOption.Bool("best", "Best lap outline", true, "The dashed shape of your best lap's peaks on the circle"),
        HudOption.Bool("tiles", "Numbers beside the circle", true),
        HudOption.Bool("peak", "Peak marks", true, "The white mark on each bar at this lap's peak"),
        HudOption.Bool("footer", "Peak this lap", true, "The line under the trace"),
        HudOption.Bool("verdict", "Where you're softer", true, "The line under the table"),
        HudOption.Choice("trail", "Trail", TrailLine, new HudChoice(TrailLine, "Line"), new HudChoice(TrailDots, "Fading dots"), new HudChoice(TrailOff, "Off")),
        HudOption.Bool("maxRings", "Session highs", false, "Marks at your highest cornering left and right, braking and accelerating this session"),
    };

    public static bool Circled(string style) => style is Circle or Compare or Level;

    private readonly double[] _lat = new double[GForceLog.TraceCapacity], _lon = new double[GForceLog.TraceCapacity], _age = new double[GForceLog.TraceCapacity];
    private readonly PointF[] _points = new PointF[GForceLog.TraceCapacity];
    private object? _whereTurns;
    private int _whereKey = -1;
    private string _where = "";
    private readonly GraphicsPath _line = new();
    private Pen? _dash;
    private Color _dashColor;
    private float _dashWidth;

    public override void Dispose()
    {
        _dash?.Dispose();
        _line.Dispose();
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "G-force")) return;
        switch (v.Options.Choice("style"))
        {
            case Circle: DrawCircle(p, v); break;
            case Bars: DrawBars(p, v); break;
            case Level: DrawLevel(p, v); break;
            default: DrawCompare(p, v); break;
        }
    }

    private static bool Wide(HudPainter p) => p.Bounds.Width >= 220 * p.Density;

    private static double? LatG(HudView v) => v.Frame.LatAccel is { } a && double.IsFinite(a) ? a / GForceLog.Gravity : null;

    private static double? LongG(HudView v) => v.Frame.LongAccel is { } a && double.IsFinite(a) ? a / GForceLog.Gravity : null;

    private static double Scale(HudView v)
    {
        double most = Math.Max(v.Race.GForce.SessionPeak, Math.Max(Math.Abs(LatG(v) ?? 0), Math.Abs(LongG(v) ?? 0)));
        return Math.Max(2, Math.Ceiling(Math.Min(most, GForceLog.GlitchG)));
    }

    private static string G(double? g) => g is { } x && double.IsFinite(x) ? PooledText.Number("", Math.Abs(x), "0.00", Inv) : RaceFormat.Missing;

    private static string GUnit(double? g, string suffix = "") => g is { } x && double.IsFinite(x) ? PooledText.Number("", Math.Abs(x), "0.00", Inv, suffix) : RaceFormat.Missing;

    private string Where(HudView v, double pct)
    {
        var turns = v.Race.Turns;
        int key = (int)Math.Round((pct - Math.Floor(pct)) * 400);
        if (!ReferenceEquals(turns, _whereTurns) || key != _whereKey)
        {
            _whereTurns = turns;
            _whereKey = key;
            _where = turns.Where(pct);
        }
        return _where;
    }

    private Pen Dashed(Color c, float width)
    {
        if (_dash is null || _dashColor != c || Math.Abs(_dashWidth - width) > 0.01f)
        {
            _dash?.Dispose();
            _dash = new Pen(c, width) { DashStyle = DashStyle.Custom, DashPattern = new[] { 2f, 2f } };
            _dashColor = c;
            _dashWidth = width;
        }
        return _dash;
    }

    private static void Legend(HudPainter p)
    {
        if (!p.TitleRowShown || p.Bounds.Width < 300 * p.Density) return;
        float d = p.Density, h = p.PillHeight, cy = h / 2;
        var font = p.Label;
        string best = p.LabelText("Your best lap"), now = p.LabelText("Now");
        float bw = p.Measure(best, font) + 2, nw = p.Measure(now, font) + 2;
        float x = p.Bounds.Width - 8 * d - bw;
        p.Text(best, font, p.P.Heading, new RectangleF(x, 0, bw, h), HAlign.Left, VAlign.Center, false);
        x -= 11 * d;
        float r = 4 * d;
        for (int i = 0; i < 8; i++)
        {
            double a0 = i * Math.PI / 4, a1 = a0 + Math.PI / 8;
            p.Line(x + (float)Math.Cos(a0) * r, cy + (float)Math.Sin(a0) * r, x + (float)Math.Cos(a1) * r, cy + (float)Math.Sin(a1) * r, p.P.Heading, 1.5f * d);
        }
        x -= r + 12 * d + nw;
        p.Text(now, font, p.P.AccentText, new RectangleF(x, 0, nw, h), HAlign.Left, VAlign.Center, false);
        CarPanelKit.Dot(p, x - 8 * d, cy, 4 * d, p.P.AccentText);
    }

    private void DrawCircle(HudPainter p, HudView v)
    {
        float d = p.Density;
        var area = p.Header("G-force");
        bool best = v.Options.Bool("best");
        if (best) Legend(p);
        p.NeedBelow(area, 176 * d);
        float tileW = 120 * d, gap = 10 * d;
        float s = Math.Min(area.Height, area.Width);
        bool tiles = v.Options.Bool("tiles") && area.Width - s - gap >= tileW * 0.8f;
        if (tiles) s = Math.Min(area.Height, area.Width - gap - tileW);
        if (tiles) p.NeedWidth(area.X + 150 * d + gap + tileW + 8 * d);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "gforce.circle", area, true, gap, CircleParts, stackalloc float[] { tiles ? s : 0, tiles ? 0 : -1 }, parts);
        var box = tiles ? new RectangleF(parts[0].X, parts[0].Y + (area.Height - s) / 2, s, s) : new RectangleF(area.X + (area.Width - s) / 2, area.Y, s, s);
        Friction(p, v, box, true, true, best);
        if (!tiles) return;
        CircleNumbers(p, v, new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, area.Height), gap);
    }

    private static void CircleNumbers(HudPainter p, HudView v, RectangleF col, float gap)
    {
        float d = p.Density;
        float baseH = CarPanelKit.StatHeight(p, p.Font(17f, true));
        float th = Math.Min(baseH * 1.2f, (col.Height - gap * 2) / 3.15f), first = th * 1.15f;
        var big = th >= baseH ? p.Font(24f, true) : p.Font(18f, true);
        var mid = th >= baseH ? p.Font(19f, true) : p.Bold;
        float used = first + th * 2 + 8 * d * 2;
        var stack = new RectangleF(col.X, col.Y + Math.Max(0, (col.Height - used) / 2), col.Width, used);
        Span<RectangleF> cells = stackalloc RectangleF[3];
        p.Arrange(v, "gforce.circle.tiles", stack, false, 8 * d, CircleTiles, stackalloc float[] { first, th, th }, cells);
        double? lat = LatG(v), lon = LongG(v);
        double? combined = lat is { } a && lon is { } b ? Math.Sqrt(a * a + b * b) : null;
        CarPanelKit.Stat(p, cells[0], GUnit(combined, " g"), "Total grip in use", p.P.Heading, big, true);
        string latLabel = lat is > 0.02 ? "Cornering left" : lat is < -0.02 ? "Cornering right" : "Cornering";
        CarPanelKit.Stat(p, cells[1], GUnit(lat, " g"), latLabel, p.P.Heading, mid, true);
        bool braking = lon is < -0.02;
        CarPanelKit.Stat(p, cells[2], GUnit(lon, " g"), braking ? "Braking" : "Accelerating", braking ? p.P.DangerText : p.P.GoodText, mid, true);
    }

    private void Friction(HudPainter p, HudView v, RectangleF box, bool labels, bool trail, bool best)
    {
        float d = p.Density;
        double scale = Scale(v);
        float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2, outer = Math.Min(box.Width, box.Height) / 2;
        if (outer < 10 * d) return;
        float r = outer - Math.Min(12 * d, outer * 0.1f);
        var g = p.G;
        p.Dot(cx, cy, outer, p.Solid(p.Sunken(0.45), 240));
        var ringPen = p.Pen(HudPalette.Alpha(p.P.Text, 30), d);
        for (int ring = 1; ring <= scale; ring++)
        {
            float rr = (float)(r * ring / scale);
            g.DrawEllipse(ringPen, cx - rr, cy - rr, rr * 2, rr * 2);
        }
        p.Line(cx - outer + 4 * d, cy, cx + outer - 4 * d, cy, HudPalette.Alpha(p.P.Text, 30));
        p.Line(cx, cy - outer + 4 * d, cx, cy + outer - 4 * d, HudPalette.Alpha(p.P.Text, 30));
        var log = v.Race.GForce;
        if (best && log.HasBest) Envelope(p, cx, cy, r, scale, log.Best, Dashed(HudPalette.Alpha(p.P.Heading, 190), 1.5f * d));
        if (v.Options.Bool("maxRings") && log.Session.Any) Highs(p, cx, cy, r, scale, log.Session, false);
        if (labels && r >= 40 * d)
        {
            var tiny = p.Font(10f, true);
            float lh = p.LineHeight(tiny);
            p.Text(p.LabelText("Brake"), tiny, p.P.DangerText, new RectangleF(cx - 30 * d, cy - outer + 6 * d, 60 * d, lh), HAlign.Center, VAlign.Top, false);
            p.Text(p.LabelText("Accel"), tiny, p.P.GoodText, new RectangleF(cx - 30 * d, cy + outer - 6 * d - lh, 60 * d, lh), HAlign.Center, VAlign.Top, false);
            var small = p.Tiny;
            for (int ring = 1; ring <= Math.Min(2, (int)scale); ring++)
            {
                float rx = cx + (float)(r * ring / scale);
                p.Text(PooledText.Number("", ring, "g"), small, p.P.Faint, new RectangleF(rx - 4 * d, cy - lh - 1 * d, 24 * d, lh), HAlign.Left, VAlign.Top, false);
            }
        }
        PointF At(double lat, double lon)
        {
            double x = -lat / scale, y = lon / scale, len = Math.Sqrt(x * x + y * y);
            if (len > 1) { x /= len; y /= len; }
            return new PointF(cx + (float)(x * r), cy + (float)(y * r));
        }
        string mode = v.Options.Choice("trail");
        if (trail && mode != TrailOff)
        {
            int n = log.Trail(v.Now, _lat, _lon, _age);
            for (int i = 1; i < n; i++)
            {
                var b = At(_lat[i], _lon[i]);
                double fresh = Math.Round((1 - Math.Clamp(_age[i] / GForceLog.TrailSeconds, 0, 1)) * TrailSteps) / TrailSteps;
                if (mode == TrailDots)
                {
                    if (i % 2 == 0) p.Dot(b.X, b.Y, Math.Max(1f, 2.6f * d * (float)(0.35 + 0.65 * fresh)), HudPalette.Alpha(p.P.AccentText, (int)(15 + 200 * fresh)));
                    continue;
                }
                var a = At(_lat[i - 1], _lon[i - 1]);
                p.Line(a.X, a.Y, b.X, b.Y, HudPalette.Alpha(p.P.AccentText, (int)(20 + 180 * fresh)), MathF.Round(Math.Max(1f, 3.5f * d * (float)(0.3 + 0.7 * fresh)) * 2) / 2);
            }
        }
        if (LatG(v) is { } la && LongG(v) is { } lo)
        {
            var at = At(la, lo);
            float dr = Math.Max(3 * d, Math.Min(7 * d, r * 0.09f));
            if (p.P.Dark && !p.ReducedGlow) p.Dot(at.X, at.Y, dr + 4 * d, HudPalette.Alpha(p.P.Accent, 60));
            p.Dot(at.X, at.Y, dr, p.P.AccentText);
            g.DrawEllipse(p.Pen(Color.White, Math.Max(1, 1.5f * d)), at.X - dr, at.Y - dr, dr * 2, dr * 2);
        }
    }

    private const int TrailSteps = 6;

    private static void Highs(HudPainter p, float cx, float cy, float r, double scale, GLap high, bool flipLong)
    {
        float d = p.Density, half = 5 * d, w = 2 * d;
        var c = HudPalette.Alpha(p.P.Warn, 220);
        float Rad(double g) => (float)(r * Math.Clamp(g / scale, 0, 1));
        float up = flipLong ? -1 : 1;
        if (high.Left > 0.05) { float x = cx - Rad(high.Left); p.Line(x, cy - half, x, cy + half, c, w); }
        if (high.Right > 0.05) { float x = cx + Rad(high.Right); p.Line(x, cy - half, x, cy + half, c, w); }
        if (high.Brake > 0.05) { float y = cy - up * Rad(high.Brake); p.Line(cx - half, y, cx + half, y, c, w); }
        if (high.Accel > 0.05) { float y = cy + up * Rad(high.Accel); p.Line(cx - half, y, cx + half, y, c, w); }
        float rx = Math.Max(Rad(high.Left), Rad(high.Right)), ry = Math.Max(Rad(high.Brake), Rad(high.Accel));
        if (rx > 2 && ry > 2) p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Warn, 60), d), cx - rx, cy - ry, rx * 2, ry * 2);
    }

    private static readonly string[] LevelParts = { "level", "tiles" };
    private float _bubbleX, _bubbleY;
    private double _bubbleAt = double.NaN;

    internal static float Ease(float from, float to, double seconds, double settle) =>
        seconds <= 0 || double.IsNaN(seconds) ? from : from + (to - from) * (float)(1 - Math.Exp(-seconds / settle));

    private void DrawLevel(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 10 * d, tileW = 120 * d;
        var area = p.Header("G-force");
        p.NeedBelow(area, 150 * d);
        float s = Math.Min(area.Height, area.Width);
        bool tiles = v.Options.Bool("tiles") && area.Width - s - gap >= tileW * 0.8f;
        if (tiles) s = Math.Min(area.Height, area.Width - gap - tileW);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "gforce.level", area, true, gap, LevelParts, stackalloc float[] { tiles ? s : 0, tiles ? 0 : -1 }, parts);
        var box = tiles ? new RectangleF(parts[0].X, area.Y + (area.Height - s) / 2, s, s) : new RectangleF(area.X + (area.Width - s) / 2, area.Y, s, s);
        float cx = box.X + s / 2, cy = box.Y + s / 2, outer = s / 2 - d;
        if (outer >= 12 * d)
        {
            double scale = Scale(v);
            float rim = Math.Max(2, outer * 0.06f), r = outer - rim;
            p.Dot(cx, cy, outer, HudPalette.Mix(p.P.Surface, p.P.Heading, 0.18));
            p.Dot(cx, cy, r, p.Solid(HudPalette.Mix(p.Sunken(0.4), p.P.Good, 0.16), 240));
            var ringPen = p.Pen(HudPalette.Alpha(p.P.Text, 34), d);
            for (int ring = 1; ring <= scale; ring++)
            {
                float rr = (float)(r * ring / scale);
                p.G.DrawEllipse(ringPen, cx - rr, cy - rr, rr * 2, rr * 2);
            }
            float target = Math.Max(6 * d, r * 0.16f);
            p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Heading, 150), 1.5f * d), cx - target, cy - target, target * 2, target * 2);
            p.Line(cx - r + 3 * d, cy, cx - target - 3 * d, cy, HudPalette.Alpha(p.P.Text, 50));
            p.Line(cx + target + 3 * d, cy, cx + r - 3 * d, cy, HudPalette.Alpha(p.P.Text, 50));
            p.Line(cx, cy - r + 3 * d, cx, cy - target - 3 * d, HudPalette.Alpha(p.P.Text, 50));
            p.Line(cx, cy + target + 3 * d, cx, cy + r - 3 * d, HudPalette.Alpha(p.P.Text, 50));
            var log = v.Race.GForce;
            if (v.Options.Bool("maxRings") && log.Session.Any) Highs(p, cx, cy, r, scale, log.Session, true);
            PointF At(double lat, double lon)
            {
                double x = -lat / scale, y = -lon / scale, len = Math.Sqrt(x * x + y * y);
                if (len > 1) { x /= len; y /= len; }
                return new PointF(cx + (float)(x * (r - target)), cy + (float)(y * (r - target)));
            }
            string mode = v.Options.Choice("trail");
            if (mode != TrailOff)
            {
                int n = log.Trail(v.Now, _lat, _lon, _age);
                for (int i = 1; i < n; i += mode == TrailDots ? 2 : 1)
                {
                    double fresh = Math.Round((1 - Math.Clamp(_age[i] / GForceLog.TrailSeconds, 0, 1)) * TrailSteps) / TrailSteps;
                    var b = At(_lat[i], _lon[i]);
                    if (mode == TrailDots) p.Dot(b.X, b.Y, Math.Max(1f, 2.4f * d * (float)(0.35 + 0.65 * fresh)), HudPalette.Alpha(p.P.Heading, (int)(15 + 150 * fresh)));
                    else
                    {
                        var a = At(_lat[i - 1], _lon[i - 1]);
                        p.Line(a.X, a.Y, b.X, b.Y, HudPalette.Alpha(p.P.Heading, (int)(15 + 120 * fresh)), Math.Max(1f, 2.5f * d * (float)(0.3 + 0.7 * fresh)));
                    }
                }
            }
            if (LatG(v) is { } la && LongG(v) is { } lo)
            {
                var at = At(la, lo);
                double since = double.IsNaN(_bubbleAt) ? 1 : Math.Clamp(v.Now - _bubbleAt, 0, 1);
                if (p.ReducedMotion || double.IsNaN(_bubbleAt) || v.Now < _bubbleAt) { _bubbleX = at.X - cx; _bubbleY = at.Y - cy; }
                else
                {
                    _bubbleX = Ease(_bubbleX, at.X - cx, since, 0.08);
                    _bubbleY = Ease(_bubbleY, at.Y - cy, since, 0.08);
                }
                _bubbleAt = v.Now;
                float bx = cx + _bubbleX, by = cy + _bubbleY, br = Math.Max(5 * d, target * 0.85f);
                if (!p.ReducedGlow) p.Dot(bx, by, br + 3 * d, HudPalette.Alpha(p.P.Heading, 40));
                p.Dot(bx, by, br, HudPalette.Alpha(HudPalette.Mix(p.P.Text, p.P.Heading, 0.25), 205));
                p.Dot(bx - br * 0.3f, by - br * 0.32f, br * 0.32f, p.P.Text);
                p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Heading, 120), d), bx - br, by - br, br * 2, br * 2);
            }
        }
        if (tiles) CircleNumbers(p, v, new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, area.Height), gap);
    }

    private static void Envelope(HudPainter p, float cx, float cy, float r, double scale, GLap peaks, Pen pen)
    {
        float Rad(double g) => (float)(r * Math.Clamp(g / scale, 0, 1));
        float left = Rad(peaks.Left), right = Rad(peaks.Right), brake = Rad(peaks.Brake), accel = Rad(peaks.Accel);
        Quarter(p, pen, cx, cy, right, brake, 270);
        Quarter(p, pen, cx, cy, left, brake, 180);
        Quarter(p, pen, cx, cy, left, accel, 90);
        Quarter(p, pen, cx, cy, right, accel, 0);
    }

    private static void Quarter(HudPainter p, Pen pen, float cx, float cy, float rx, float ry, float start)
    {
        if (rx < 1 || ry < 1) return;
        p.G.DrawArc(pen, cx - rx, cy - ry, rx * 2, ry * 2, start, 90);
    }

    private void DrawBars(HudPainter p, HudView v)
    {
        float d = p.Density;
        var log = v.Race.GForce;
        var area = p.Header("G-force", Wide(p) ? "Last 10 " + Units.S : null);
        var valueFont = p.Font(18f, true);
        float rowH = p.LineHeight(valueFont), barH = 12 * d, rowGap = 10 * d;
        float rowBlock = rowH + 4 * d + barH;
        float footH = p.LineHeight(p.SmallBold) + 6 * d;
        p.NeedBelow(area, rowBlock * 2 + rowGap * 2 + 56 * d + rowGap + footH);
        double scale = Scale(v);
        double? lat = LatG(v), lon = LongG(v);
        bool footer = v.Options.Bool("footer");
        float traceH = area.Height - rowBlock * 2 - rowGap * 2 - (footer ? rowGap + footH : 0);
        bool trace = traceH >= 30 * d;
        bool second = area.Height >= rowBlock * 2 + rowGap - 1;
        bool showFoot = footer && area.Height >= rowBlock * 2 + rowGap * 2 + footH - 1;
        Span<RectangleF> parts = stackalloc RectangleF[4];
        p.Arrange(v, "gforce.bars", area, false, rowGap, BarsParts, stackalloc float[] { rowBlock, second ? rowBlock : -1, trace ? 0 : -1, showFoot ? trace ? footH : 0 : -1 }, parts);
        bool words = Wide(p);
        string latText = lat is not { } la ? RaceFormat.Missing : Math.Abs(la) < 0.02 || !words ? GUnit(la, " g") : GUnit(la, la > 0 ? " g left" : " g right");
        double? peak = log.Lap.Any && v.Options.Bool("peak") ? lat is < 0 ? log.Lap.Right : log.Lap.Left : null;
        BarRow(p, parts[0], "Cornering", latText, p.P.Heading, lat is { } l1 ? -l1 / scale : 0, p.P.AccentText, peak is { } pk ? (lat is < 0 ? pk : -pk) / scale : null);
        bool braking = lon is < -0.02;
        var lonColor = braking ? p.P.BrakeInput : p.P.ThrottleInput;
        if (second) BarRow(p, parts[1], braking ? "Braking" : "Accelerating", GUnit(lon, " g"), braking ? p.P.DangerText : p.P.GoodText, lon is { } l2 ? l2 / scale : 0, lonColor, null);
        string peakText = log.Lap.Any ? GUnit(log.Lap.Combined, " g") : RaceFormat.Missing;
        string where = log.Lap.Any && log.Lap.CombinedPct >= 0 ? Where(v, log.Lap.CombinedPct) : "";
        string tail = where.Length > 0 ? PooledText.Concat("at ", where) : "";
        bool legendBelow = showFoot && LegendFits(p, area.Width, peakText, tail);
        if (trace) Trace(p, v, parts[2], scale, !legendBelow);
        if (!showFoot) return;
        var foot = new RectangleF(parts[3].X, trace ? parts[3].Y : parts[3].Bottom - footH, parts[3].Width, footH);
        Footer(p, foot, peakText, tail, legendBelow);
    }

    private static void BarRow(HudPainter p, RectangleF area, string label, string value, Color valueColor, double signed, Color fill, double? peak)
    {
        float d = p.Density;
        var font = p.Font(18f, true);
        float rowH = p.LineHeight(font), barH = 12 * d;
        p.Text(p.LabelText(label), p.Label, p.P.Muted, new RectangleF(area.X, area.Y, area.Width * 0.5f, rowH), HAlign.Left, VAlign.Bottom);
        p.Number(value, font, valueColor, new RectangleF(area.X + area.Width * 0.4f, area.Y, area.Width * 0.6f, rowH), HAlign.Right, VAlign.Bottom);
        var bar = new RectangleF(area.X, area.Y + rowH + 4 * d, area.Width, barH);
        float radius = p.Look.Corner > 0 ? barH / 2 : 0;
        p.Fill(bar, HudPalette.Alpha(p.P.Text, 18), radius);
        float mid = bar.X + bar.Width / 2, w = (float)Math.Clamp(signed, -1, 1) * bar.Width / 2;
        if (Math.Abs(w) > 0.5f)
        {
            var lit = w > 0 ? new RectangleF(mid, bar.Y, w, barH) : new RectangleF(mid + w, bar.Y, -w, barH);
            p.Glow(lit, fill, radius);
            p.Fill(lit, fill, radius);
        }
        p.Fill(new RectangleF(mid - d, bar.Y - 3 * d, 2 * d, barH + 6 * d), HudPalette.Alpha(p.P.Text, 130));
        if (peak is { } pk)
        {
            float px = mid + (float)Math.Clamp(pk, -1, 1) * bar.Width / 2;
            p.Fill(new RectangleF(px - 1.5f * d, bar.Y - 3 * d, 3 * d, barH + 6 * d), Color.White, p.CornerRadius(2));
        }
    }

    private const string LegendLat = "— Cornering", LegendLong = "— Braking / accelerating";

    private static float FootRight(HudPainter p, string value, string tail) =>
        (tail.Length > 0 ? p.Measure(tail, p.SmallBold) + 6 * p.Density : 0) + p.Measure(value, p.SmallBold) + 8 * p.Density + p.Measure("Peak this lap", p.Small) + 16 * p.Density;

    private static bool LegendFits(HudPainter p, float width, string value, string tail) =>
        p.Measure(LegendLat, p.SmallBold) + 12 * p.Density + p.Measure(LegendLong, p.SmallBold) + FootRight(p, value, tail) <= width;

    private void Trace(HudPainter p, HudView v, RectangleF r, double scale, bool legend)
    {
        float d = p.Density;
        p.Fill(r, p.Solid(p.Sunken(0.45), 235), p.Look.Corner > 0 ? 6 * d : 0);
        float mid = r.Y + r.Height / 2;
        p.Line(r.X + 1, mid, r.Right - 1, mid, HudPalette.Alpha(p.P.Text, 22));
        int n = v.Race.GForce.Trace(v.Now, _lat, _lon, _age);
        var inner = r.Inflated(-2 * d, -4 * d);
        var clip = p.G.Save();
        p.G.SetClip(r);
        double most = 0.5;
        for (int i = 0; i < n; i++) most = Math.Max(most, Math.Max(Math.Abs(_lat[i]), Math.Abs(_lon[i])));
        scale = Math.Min(scale, Math.Ceiling(most * 2) / 2);
        Polyline(p, inner, n, _lon, false, scale, p.P.ClutchInput, 2 * d);
        Polyline(p, inner, n, _lat, true, scale, p.P.AccentText, 2 * d);
        p.G.Restore(clip);
        if (!legend || r.Height < 40 * d) return;
        var tiny = p.Font(10f, true);
        float lh = p.LineHeight(tiny), aw = p.Measure(LegendLat, tiny) + 2, bw = p.Measure(LegendLong, tiny) + 2;
        p.Text(LegendLat, tiny, p.P.AccentText, new RectangleF(r.X + 6 * d, r.Y + 3 * d, aw, lh), HAlign.Left, VAlign.Top, false);
        if (aw + bw + 20 * d < r.Width) p.Text(LegendLong, tiny, p.P.ClutchInput, new RectangleF(r.X + 14 * d + aw, r.Y + 3 * d, bw, lh), HAlign.Left, VAlign.Top, false);
    }

    private void Polyline(HudPainter p, RectangleF r, int n, double[] values, bool flip, double scale, Color c, float width)
    {
        if (n < 2) return;
        float mid = r.Y + r.Height / 2;
        for (int i = 0; i < n; i++)
        {
            double y = Math.Clamp(values[i] / scale, -1, 1) * (flip ? -1 : 1);
            float x = r.Right - (float)(Math.Clamp(_age[i] / GForceLog.TraceSeconds, 0, 1) * r.Width);
            _points[i] = new PointF(x, mid + (float)(y * r.Height / 2));
        }
        _line.Reset();
        for (int i = 1; i < n; i++) _line.AddLine(_points[i - 1], _points[i]);
        if (p.P.Dark && !p.ReducedGlow) p.G.DrawPath(p.Pen(HudPalette.Alpha(c, 50), width + 4 * p.Density), _line);
        p.G.DrawPath(p.Pen(c, width), _line);
    }

    private static void Footer(HudPainter p, RectangleF r, string value, string tail, bool legend)
    {
        float d = p.Density;
        var font = p.SmallBold;
        float tw = tail.Length > 0 ? p.Measure(tail, p.SmallBold) + 2 : 0, vw = p.Measure(value, font) + 2;
        string label = "Peak this lap";
        float lw = p.Measure(label, p.Small) + 2;
        float right = r.Right;
        if (tw > 0)
        {
            p.Text(tail, p.SmallBold, p.P.Heading, new RectangleF(right - tw, r.Y, tw, r.Height), HAlign.Right, VAlign.Center, false);
            right -= tw + 4 * d;
        }
        p.Number(value, font, p.P.Heading, new RectangleF(right - vw - 12 * d, r.Y, vw + 12 * d, r.Height), HAlign.Right, VAlign.Center);
        right -= vw + 6 * d;
        p.Text(label, p.Small, p.P.Muted, new RectangleF(right - lw, r.Y, lw, r.Height), HAlign.Right, VAlign.Center, false);
        if (!legend) return;
        float aw = p.Measure(LegendLat, p.SmallBold) + 2, bw = p.Measure(LegendLong, p.SmallBold) + 2;
        p.Text(LegendLat, p.SmallBold, p.P.AccentText, new RectangleF(r.X, r.Y, aw, r.Height), HAlign.Left, VAlign.Center, false);
        p.Text(LegendLong, p.SmallBold, p.P.ClutchInput, new RectangleF(r.X + aw + 12 * d, r.Y, bw, r.Height), HAlign.Left, VAlign.Center, false);
    }

    private static readonly string[] CompareRows = { "Cornering", "Braking", "Accelerating" };

    private void DrawCompare(HudPainter p, HudView v)
    {
        float d = p.Density;
        var log = v.Race.GForce;
        bool last = log.Lap.SeenCount < 3 && log.HasLast;
        var shown = last ? log.Last : log.Lap;
        var area = p.Header("G-force", Wide(p) ? last ? "Last lap against your best" : "This lap against your best" : null);
        var font = p.Font(15f, true);
        var nameFont = p.Font(12.5f, false);
        float rowH = p.LineHeight(font) + 6 * d, headH = p.LineHeight(p.Label) + 6 * d;
        float tableH = headH + rowH * 3;
        float footH = CarPanelKit.VerdictHeight(p);
        p.NeedBelow(area, tableH + 8 * d + footH);
        bool showCircle = area.Width >= 260 * d;
        bool showFoot = v.Options.Bool("verdict") && area.Height >= tableH + 8 * d + footH;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "gforce.compare", area, false, 8 * d, CompareParts, stackalloc float[] { 0, showFoot ? footH : -1 }, parts);
        var top = parts[0];
        rowH = Math.Clamp((top.Height - headH) / 3, rowH, rowH * 1.5f);
        tableH = headH + rowH * 3;
        var head = p.Label;
        string thisHead = p.LabelText(last ? "Last lap" : "This lap"), bestHead = p.LabelText("Best lap");
        float colW = Math.Max(48 * d, Math.Max(p.Measure(thisHead, head), p.Measure(bestHead, head)) + 8 * d), diffW = 54 * d, nameW = p.Measure("Accelerating", nameFont) + 6 * d;
        float circle = Math.Min(Math.Min(top.Height, 112 * d), top.Width - 12 * d - nameW - colW * 2 - diffW);
        if (circle < 72 * d) circle = Math.Min(Math.Min(top.Height, 112 * d), top.Width * 0.3f);
        showCircle &= circle >= 60 * d;
        Span<RectangleF> sides = stackalloc RectangleF[2];
        p.Arrange(v, "gforce.compare.peaks", top, true, 12 * d, ComparePeaks, stackalloc float[] { showCircle ? circle : -1, 0 }, sides);
        if (showCircle) Friction(p, v, new RectangleF(sides[0].X, top.Y + (top.Height - circle) / 2, circle, circle), circle >= 90 * d, true, v.Options.Bool("best"));
        var table = new RectangleF(sides[1].X, top.Y + Math.Max(0, (top.Height - tableH) / 2), sides[1].Width, tableH);
        int cols = 3;
        while (cols > 1 && nameW + colW * Math.Min(cols, 2) + (cols > 2 ? diffW : 0) > table.Width) cols--;
        float c0 = table.Right - colW * Math.Min(cols, 2) - (cols > 2 ? diffW : 0);
        p.Text(thisHead, head, p.P.AccentText, new RectangleF(c0, table.Y, colW, headH), HAlign.Right, VAlign.Center, false);
        if (cols > 1) p.Text(bestHead, head, p.P.Heading, new RectangleF(c0 + colW, table.Y, colW, headH), HAlign.Right, VAlign.Center, false);
        if (cols > 2) p.Text(p.LabelText("Diff"), p.Label, p.P.Muted, new RectangleF(c0 + colW * 2, table.Y, diffW, headH), HAlign.Right, VAlign.Center, false);
        float y = table.Y + headH;
        for (int i = 0; i < CompareRows.Length; i++)
        {
            if (y + rowH > top.Bottom + 1) break;
            double lap = i switch { 0 => shown.Corner, 1 => shown.Brake, _ => shown.Accel };
            double best = i switch { 0 => log.Best.Corner, 1 => log.Best.Brake, _ => log.Best.Accel };
            var row = new RectangleF(table.X, y, table.Width, rowH);
            p.Text(CompareRows[i], nameFont, p.P.Text, new RectangleF(row.X, row.Y, c0 - row.X, rowH), HAlign.Left, VAlign.Center);
            p.Text(shown.Any ? G(lap) : RaceFormat.Missing, font, p.P.AccentText, new RectangleF(c0 - 10 * d, row.Y, colW + 10 * d, rowH), HAlign.Right, VAlign.Center, false);
            if (cols > 1) p.Text(log.HasBest ? G(best) : RaceFormat.Missing, font, p.P.Heading, new RectangleF(c0 + colW - 10 * d, row.Y, colW + 10 * d, rowH), HAlign.Right, VAlign.Center, false);
            if (cols > 2)
            {
                bool both = log.HasBest && shown.Any;
                double delta = lap - best;
                var color = !both ? p.P.Muted : delta < -0.02 ? p.P.DangerText : p.P.GoodText;
                p.Text(both ? RaceFormat.Gap(delta, 2) : RaceFormat.Missing, font, color, new RectangleF(c0 + colW * 2 - 10 * d, row.Y, diffW + 10 * d, rowH), HAlign.Right, VAlign.Center, false);
            }
            y += rowH;
        }
        if (!showFoot) return;
        var foot = new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, footH);
        if (!log.HasBest)
        {
            CarPanelKit.Verdict(p, foot, "Best lap peaks after a clean lap", "", p.P.LineStrong, p.P.Muted);
            return;
        }
        if (log.Softest(v.Frame.LapDistPct) is not { } soft)
        {
            CarPanelKit.Verdict(p, foot, "Matching or beating your best lap so far", "", p.P.Good, p.P.GoodText);
            return;
        }
        string where = Where(v, GLap.PieceMiddle(soft.Piece));
        CarPanelKit.Verdict(p, foot, PooledText.Concat("Cornering ", PooledText.Number("", soft.Deficit, "0.00", Inv, " g softer at "), where),
            soft.FromLastLap ? "Last lap" : "This lap", p.P.Warn, p.P.WarnText);
    }
}
