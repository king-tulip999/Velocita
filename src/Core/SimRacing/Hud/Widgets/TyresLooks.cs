using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class TyreLooks
{
    public static bool? InWindow(double? kpa, int low, int high)
    {
        if (kpa is not { } k || !double.IsFinite(k) || k <= 0) return null;
        if (low > high) (low, high) = (high, low);
        return k >= low - 0.05 && k <= high + 0.05;
    }

    public static float WindowShare(double kpa, int low, int high)
    {
        if (low > high) (low, high) = (high, low);
        double span = Math.Max(5, high - low);
        double from = low - span, to = high + span;
        return (float)Math.Clamp((kpa - from) / (to - from), 0, 1);
    }

    public static void Window(HudPainter p, RectangleF r, double? kpa, int low, int high)
    {
        float d = p.Density, cy = r.Y + r.Height / 2;
        var track = new RectangleF(r.X, cy - 1.5f * d, r.Width, 3 * d);
        p.Fill(track, HudPalette.Alpha(p.P.LineStrong, 110), p.CornerRadius(2));
        float a = r.X + r.Width * WindowShare(low, low, high), b = r.X + r.Width * WindowShare(high, low, high);
        var band = new RectangleF(a, cy - 3.5f * d, Math.Max(2 * d, b - a), 7 * d);
        p.Fill(band, HudPalette.Alpha(p.P.Good, p.P.Dark ? 90 : 120), p.CornerRadius(3));
        if (InWindow(kpa, low, high) is not { } inside) return;
        float x = r.X + r.Width * WindowShare(kpa!.Value, low, high);
        var mark = new RectangleF(x - 1.5f * d, cy - 5.5f * d, 3 * d, 11 * d);
        var c = inside ? p.P.Good : p.P.Warn;
        p.Glow(mark, c);
        p.Fill(mark, c);
    }

    public static float TireRadius(HudPainter p, RectangleF r, bool upright) =>
        p.Terminal || p.Look.Corner <= 0 ? 0 : upright ? Math.Min(r.Width * 0.3f, 7 * p.Density) : Math.Min(r.Height * 0.38f, 7 * p.Density);

    public static void Stripes(HudPainter p, RectangleF r, Color inner, Color middle, Color outer, bool upright)
    {
        if (r.Width < 4 || r.Height < 4) return;
        float d = p.Density;
        float radius = TireRadius(p, r, upright);
        var clip = p.ClipEnds(r, radius, true, true);
        float w = r.Width / 3;
        p.Fill(new RectangleF(r.X, r.Y, w + 0.5f, r.Height), inner);
        p.Fill(new RectangleF(r.X + w, r.Y, w + 0.5f, r.Height), middle);
        p.Fill(new RectangleF(r.X + w * 2, r.Y, r.Width - w * 2, r.Height), outer);
        var shade = HudPalette.Alpha(p.P.Bg, 70);
        float shoulder = Math.Max(1.5f * d, r.Width * 0.07f);
        p.Fill(new RectangleF(r.X, r.Y, shoulder, r.Height), shade);
        p.Fill(new RectangleF(r.Right - shoulder, r.Y, shoulder, r.Height), shade);
        var groove = HudPalette.Alpha(p.P.Bg, 150);
        float gw = Math.Max(1, 1.5f * d);
        p.Line(r.X + w, r.Y, r.X + w, r.Bottom, groove, gw);
        p.Line(r.X + w * 2, r.Y, r.X + w * 2, r.Bottom, groove, gw);
        if (upright)
        {
            var sipe = HudPalette.Alpha(p.P.Bg, 28);
            for (float y = r.Y + 5 * d; y < r.Bottom - 2 * d; y += 6 * d) p.Line(r.X + shoulder, y, r.Right - shoulder, y, sipe, 1);
        }
        p.Unclip(clip);
    }
}

internal sealed partial class TyresWidget
{
    private static readonly string[] OutlineParts = { "left", "car", "right" }, TreadParts = { "head", "tread", "pressure" };

    private void Stripes(HudPainter p, HudView v, RectangleF r, int low, int high, bool numbers)
    {
        TyreLooks.Stripes(p, r, HeatOf(p.P, _temps[0], low, high), HeatOf(p.P, _temps[1], low, high), HeatOf(p.P, _temps[2], low, high), false);
        if (!numbers || r.Height < 13 * p.Density) return;
        var font = p.Font(13f, true);
        float w = r.Width / 3;
        for (int k = 0; k < 3; k++)
            p.Text(TempNumber(_temps[k], v.TempUnits), font, HudPalette.On(HeatOf(p.P, _temps[k], low, high)), new RectangleF(r.X + k * w, r.Y, w, r.Height), HAlign.Center, VAlign.Center, false);
    }

    private static double? Average(double?[] values)
    {
        double sum = 0;
        int n = 0;
        foreach (var x in values)
            if (x is { } t && double.IsFinite(t)) { sum += t; n++; }
        return n > 0 ? sum / n : null;
    }

    private void DrawOutline(HudPainter p, HudView v, TelemetryFrame f, RectangleF area)
    {
        float d = p.Density;
        int low = v.Options.Int("low"), high = v.Options.Int("high");
        bool temps = v.Options.Bool("temps"), wearOn = v.Options.Bool("wear"), pressure = v.Options.Bool("pressure");
        bool byWear = v.Options.Choice("tireColor") == "wear" && wearOn || !temps;
        float carW = Math.Min(area.Height * 0.5f, area.Width * 0.34f);
        float side = (area.Width - carW) / 2;
        Span<RectangleF> cols = stackalloc RectangleF[3];
        p.Arrange(v, "tyres.outline", area, true, 0, OutlineParts, stackalloc float[] { side, carW, side }, cols);
        var car = cols[1].Inflated(-4 * d, -2 * d);
        float tw = car.Width * 0.2f, th = Math.Min(car.Height * 0.19f, tw * 2.3f), inset = car.Width * 0.035f;
        float frontY = car.Y + car.Height * FrontAxle - th / 2, rearY = car.Y + car.Height * RearAxle - th / 2;
        var (bodyPaint, roofPaint) = CarPaint(p, v);
        Body(p, car, tw, bodyPaint, roofPaint);
        for (int i = 0; i < 4; i++)
        {
            bool right = i % 2 == 1;
            var well = new RectangleF(right ? car.Right - tw - inset : car.X + inset, i < 2 ? frontY : rearY, tw, th).Inflated(2 * d, 2 * d);
            p.Fill(well, p.Sunken(p.P.Dark ? 0.5 : 0.25), TyreLooks.TireRadius(p, well, true));
        }
        for (int i = 0; i < 4; i++)
        {
            Fill(f, i);
            bool right = i % 2 == 1;
            var tire = new RectangleF(right ? car.Right - tw - inset : car.X + inset, i < 2 ? frontY : rearY, tw, th);
            double? wear = Lowest(_tread[0], _tread[1], _tread[2]);
            if (byWear) WearTire(p, tire, wear);
            else TyreLooks.Stripes(p, tire, HeatOf(p.P, _temps[0], low, high), HeatOf(p.P, _temps[1], low, high), HeatOf(p.P, _temps[2], low, high), true);
            p.Outline(tire, HudPalette.Alpha(p.P.Heading, 70), 1, TyreLooks.TireRadius(p, tire, true));
            var col = right ? cols[2] : cols[0];
            var block = new RectangleF(col.X + (right ? 8 * d : 2 * d), 0, col.Width - 10 * d, 0);
            OutlineLabel(p, v, f, i, block, tire.Y + tire.Height / 2, right, temps, wearOn, pressure, wear);
        }
    }

    private const float FrontAxle = 0.2f, RearAxle = 0.79f;
    private GraphicsPath? _carBody, _carScreen, _carRear;
    private (float W, float H) _carKey;
    private readonly PointF[] _carPoints = new PointF[37];

    private static readonly (float X, float Y)[] BodyCurve =
    {
        (0, 0.012f), (0.42f, 0), (0.76f, 0.025f), (0.88f, 0.09f),
        (0.97f, 0.14f), (1, 0.22f), (0.96f, 0.3f),
        (0.9f, 0.38f), (0.82f, 0.42f), (0.82f, 0.5f),
        (0.82f, 0.58f), (0.97f, 0.63f), (1, 0.72f),
        (1.02f, 0.84f), (0.98f, 0.95f), (0.86f, 0.982f),
        (0.6f, 1), (0.3f, 1), (0, 1),
    };

    private void CarPaths(float w, float h)
    {
        if (_carBody is not null && _carKey == (w, h)) return;
        _carBody?.Dispose();
        _carScreen?.Dispose();
        _carRear?.Dispose();
        _carKey = (w, h);
        float half = w / 2;
        int n = BodyCurve.Length;
        for (int k = 0; k < n; k++) _carPoints[k] = new PointF(half * BodyCurve[k].X, h * BodyCurve[k].Y);
        for (int k = 1; k < n; k++) _carPoints[n - 1 + k] = new PointF(-half * BodyCurve[n - 1 - k].X, h * BodyCurve[n - 1 - k].Y);
        _carBody = new GraphicsPath();
        _carBody.AddBeziers(_carPoints);
        _carBody.CloseFigure();
        _carScreen = new GraphicsPath();
        _carScreen.AddPolygon(new[] { new PointF(-half * 0.8f, h * 0.33f), new PointF(half * 0.8f, h * 0.33f), new PointF(half * 0.64f, h * 0.455f), new PointF(-half * 0.64f, h * 0.455f) });
        _carRear = new GraphicsPath();
        _carRear.AddPolygon(new[] { new PointF(-half * 0.64f, h * 0.625f), new PointF(half * 0.64f, h * 0.625f), new PointF(half * 0.76f, h * 0.71f), new PointF(-half * 0.76f, h * 0.71f) });
    }

    public override void Dispose()
    {
        _carBody?.Dispose();
        _carScreen?.Dispose();
        _carRear?.Dispose();
        _carBody = _carScreen = _carRear = null;
        base.Dispose();
    }

    private void Body(HudPainter p, RectangleF car, float tw, Color? bodyPaint = null, Color? roofPaint = null)
    {
        float d = p.Density;
        float bodyW = car.Width, cx = car.X + car.Width / 2;
        CarPaths(bodyW, car.Height);
        var g = p.G;
        var paint = bodyPaint ?? p.Raised(p.P.Dark ? 0.13 : 0.07);
        var edge = HudPalette.Alpha(p.P.Heading, 120);
        var glass = HudPalette.Mix(p.Sunken(p.P.Dark ? 0.5 : 0.25), p.P.Heading, 0.07);
        var state = g.Save();
        g.TranslateTransform(cx, car.Y);
        g.FillPath(p.Brush(paint), _carBody!);
        g.DrawPath(p.Pen(edge, Math.Max(1, d)), _carBody!);
        float half = bodyW / 2, h = car.Height;
        p.Line(0, h * 0.04f, 0, h * 0.32f, HudPalette.Alpha(p.P.Heading, 40), Math.Max(1, d));
        g.FillPath(p.Brush(glass), _carScreen!);
        g.DrawPath(p.Pen(HudPalette.Alpha(p.P.Heading, 70), 1), _carScreen!);
        var roof = RectangleF.FromLTRB(-half * 0.64f, h * 0.462f, half * 0.64f, h * 0.618f);
        p.Fill(roof, roofPaint ?? (bodyPaint is { } bp ? HudPalette.Mix(bp, p.P.Heading, 0.12) : p.Raised(p.P.Dark ? 0.2 : 0.11)), Math.Min(roof.Width, roof.Height) * 0.3f);
        g.FillPath(p.Brush(glass), _carRear!);
        g.DrawPath(p.Pen(HudPalette.Alpha(p.P.Heading, 70), 1), _carRear!);
        float lampW = half * 0.26f, lampH = Math.Max(1.5f * d, h * 0.012f);
        var lamp = HudPalette.Alpha(p.P.Heading, 150);
        p.Fill(new RectangleF(-half * 0.68f, h * 0.045f, lampW, lampH), lamp, lampH / 2);
        p.Fill(new RectangleF(half * 0.68f - lampW, h * 0.045f, lampW, lampH), lamp, lampH / 2);
        float mirror = Math.Max(2 * d, half * 0.13f);
        p.Fill(new RectangleF(-half * 0.86f - mirror, h * 0.355f, mirror, mirror * 0.7f), edge, mirror * 0.3f);
        p.Fill(new RectangleF(half * 0.86f, h * 0.355f, mirror, mirror * 0.7f), edge, mirror * 0.3f);
        float wingH = Math.Max(3 * d, h * 0.028f);
        var wing = new RectangleF(-half * 0.92f, h * 0.905f, half * 1.84f, wingH);
        p.Fill(wing, HudPalette.Alpha(p.P.Heading, 160), p.CornerRadius(2));
        float plate = Math.Max(1.5f * d, half * 0.05f);
        p.Fill(new RectangleF(wing.X - plate * 0.5f, wing.Y - wingH * 0.6f, plate, wingH * 2.2f), edge);
        p.Fill(new RectangleF(wing.Right - plate * 0.5f, wing.Y - wingH * 0.6f, plate, wingH * 2.2f), edge);
        p.Line(-half * 0.3f, h * 0.86f, -half * 0.3f, h * 0.905f, edge, Math.Max(1, d));
        p.Line(half * 0.3f, h * 0.86f, half * 0.3f, h * 0.905f, edge, Math.Max(1, d));
        g.Restore(state);
    }

    private static void WearTire(HudPainter p, RectangleF tire, double? wear)
    {
        var clip = p.ClipEnds(tire, TyreLooks.TireRadius(p, tire, true), true, true);
        p.Fill(tire, p.Sunken(0.35));
        if (wear is { } w)
        {
            float h = tire.Height * (float)Math.Clamp(w, 0, 1);
            p.Fill(new RectangleF(tire.X, tire.Bottom - h, tire.Width, h), WearBase(p, w));
        }
        p.Unclip(clip);
    }

    private void OutlineLabel(HudPainter p, HudView v, TelemetryFrame f, int i, RectangleF col, float cy, bool right, bool temps, bool wearOn, bool pressure, double? wear)
    {
        float d = p.Density;
        var big = p.Font(17f, true);
        float nameH = p.LineHeight(big), lineH = p.LineHeight(p.Small), barH = 18 * d;
        bool second = temps && wearOn;
        float h = nameH + (second ? lineH : 0) + (pressure ? barH : 0);
        float y = cy - h / 2;
        var align = right ? HAlign.Left : HAlign.Right;
        string main = !temps ? WearText(wear) : v.Options.Choice("tireColor") == "wear" && wearOn ? WearText(wear) : TempNumber(Average(_temps), v.TempUnits, "°");
        bool mainIsWear = !temps || v.Options.Choice("tireColor") == "wear" && wearOn;
        var mainInk = mainIsWear ? wear is { } ww ? WearColor(p, ww) : p.P.Faint : p.P.Heading;
        float nw = p.Measure(Names[i], p.SmallBold) + 6 * d;
        var row = new RectangleF(col.X, y, col.Width, nameH);
        bool three = !mainIsWear && v.Options.Choice("outlineTemps") == "all";
        var nameBox = right ? new RectangleF(row.X, row.Y, nw, row.Height) : new RectangleF(row.Right - nw, row.Y, nw, row.Height);
        var rest = right ? new RectangleF(row.X + nw, row.Y, Math.Max(0, row.Width - nw), row.Height) : new RectangleF(row.X, row.Y, Math.Max(0, row.Width - nw), row.Height);
        p.Text(Names[i], p.SmallBold, p.P.Muted, nameBox, right ? HAlign.Left : HAlign.Right, VAlign.Center, false);
        float cellsW = Math.Min(56 * d, rest.Width - 2 * d);
        bool drawn = three && ThreeTemps(p, v, rest, right);
        if (!drawn && mainIsWear && _wearBars && cellsW >= 24 * d)
        {
            WearCells(p, right ? new RectangleF(rest.X, rest.Y, cellsW, rest.Height) : new RectangleF(rest.Right - cellsW, rest.Y, cellsW, rest.Height), wear);
            drawn = true;
        }
        if (!drawn) p.Text(main, big, mainInk, rest, right ? HAlign.Left : HAlign.Right, VAlign.Center, false);
        y += nameH;
        if (second)
        {
            string other = mainIsWear ? TempNumber(Average(_temps), v.TempUnits, "°") : PooledText.Concat(WearText(wear), " " + TreadWord);
            p.Text(other, p.Small, p.P.Muted, new RectangleF(col.X, y, col.Width, lineH), align, VAlign.Center, false);
            y += lineH;
        }
        if (!pressure) return;
        double? kpa = f.TyreColdPressure[i];
        string value = PressureText(kpa, v.PressureUnits);
        var bar = new RectangleF(col.X, y + 2 * d, col.Width, barH - 2 * d);
        if (!v.Options.Bool("window"))
        {
            p.Number(value, p.SmallBold, p.P.Heading, bar, align, VAlign.Center);
            return;
        }
        float vw = p.Measure(value, p.SmallBold) + 2;
        var ink = TargetInk(p, v, i, kpa);
        var (low, high) = Target(v, i);
        var gauge = right ? new RectangleF(bar.X + vw + 6 * d, bar.Y, bar.Width - vw - 6 * d, bar.Height) : new RectangleF(bar.X, bar.Y, bar.Width - vw - 6 * d, bar.Height);
        if (gauge.Width >= 24 * d) TyreLooks.Window(p, gauge, kpa, low, high);
        p.Number(value, p.SmallBold, ink, right ? new RectangleF(bar.X, bar.Y, vw, bar.Height) : new RectangleF(bar.Right - vw, bar.Y, vw, bar.Height), right ? HAlign.Left : HAlign.Right, VAlign.Center);
    }

    private void DrawTread(HudPainter p, HudView v, TelemetryFrame f, RectangleF area)
    {
        float d = p.Density, gapX = 6 * d, gapY = 6 * d, between = 5 * d;
        float tw = (area.Width - gapX) / 2, th = (area.Height - gapY) / 2;
        bool pressure = v.Options.Bool("pressure"), wearOn = v.Options.Bool("wear");
        var inner = new RectangleF(area.X, area.Y, tw, th).Inflated(-7 * d, -6 * d);
        float headH = HeadHeight(p), pressH = p.LineHeight(p.Small);
        float room = inner.Height - headH;
        bool showPress = pressure && room >= pressH + between + 24 * d;
        if (showPress) room -= pressH + between;
        bool showTread = wearOn && room >= 20 * d + between;
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "tyres.tread", inner, false, between, TreadParts,
            stackalloc float[] { headH, showTread ? 0 : -1, showPress ? pressH : -1 }, parts);
        for (int i = 0; i < 4; i++)
        {
            float dx = i % 2 * (tw + gapX), dy = i / 2 * (th + gapY);
            p.Tile(new RectangleF(area.X + dx, area.Y + dy, tw, th));
            Fill(f, i);
            double? wear = wearOn ? Lowest(_tread[0], _tread[1], _tread[2]) : null;
            Head(p, Moved(parts[0], dx, dy), i, wear, wearOn);
            if (showTread) Grooves(p, Moved(parts[1], dx, dy));
            if (showPress) Pressure(p, v, Moved(parts[2], dx, dy), PressureWord, PressureText(f.TyreColdPressure[i], v.PressureUnits), f.TyreColdPressure[i], i);
        }
    }

    private void Grooves(HudPainter p, RectangleF r)
    {
        float d = p.Density;
        var font = p.Font(10f, true);
        float labelH = r.Height >= 34 * d ? p.LineHeight(font) : 0;
        var block = new RectangleF(r.X, r.Y, r.Width, r.Height - labelH);
        float baseH = Math.Max(3 * d, block.Height * 0.18f);
        var carcass = new RectangleF(block.X, block.Bottom - baseH, block.Width, baseH);
        p.Fill(carcass, p.Sunken(0.4), p.CornerRadius(3));
        float gap = Math.Max(3 * d, block.Width * 0.06f), rib = (block.Width - gap * 2) / 3, full = block.Height - baseH;
        var ghost = HudPalette.Alpha(p.P.LineStrong, 70);
        for (int k = 0; k < 3; k++)
        {
            float x = block.X + k * (rib + gap);
            var slot = new RectangleF(x, block.Y, rib, full);
            p.Fill(slot, ghost);
            p.Line(x, block.Y + 0.5f, x + rib, block.Y + 0.5f, HudPalette.Alpha(p.P.Muted, 120), 1);
            if (_tread[k] is { } w && double.IsFinite(w))
            {
                float h = full * (float)Math.Clamp(w, 0, 1);
                var lit = new RectangleF(x, carcass.Y - h, rib, h);
                var c = WearBase(p, w);
                p.Glow(lit, c);
                p.Fill(lit, c);
                var sipe = HudPalette.Alpha(p.P.Bg, 60);
                for (float sx = x + 5 * d; sx < x + rib - 2 * d; sx += 6 * d) p.Line(sx, lit.Y + 2 * d, sx, Math.Max(lit.Y + 2 * d, lit.Bottom - 2 * d), sipe, 1);
            }
            if (labelH > 0)
                p.Text(WearText(_tread[k]), font, _tread[k] is { } ww ? WearColor(p, ww) : p.P.Faint, new RectangleF(x - gap / 2, block.Bottom, rib + gap, labelH), HAlign.Center, VAlign.Center, false);
        }
    }
}
