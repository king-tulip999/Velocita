using System.Drawing;
using System.Globalization;
using Core.Config;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class TyresWidget : HudWidget
{
    public const string RingsLook = "rings", BarsLook = "bars", StripLook = "strip", OutlineLook = "outline", TreadLook = "tread";
    public const string CellsShape = "cells", StripesShape = "stripes";
    private const float StintRoom = 22, HeaderRoom = 27, TilesW = 300, BarsW = 300, StripW = 460, KeyRoom = 20, OutlineW = 320, OutlineCar = 178;
    private static readonly string[] Names = { "LF", "RF", "LR", "RR" };
    private static readonly string[] TopParts = { "tiles", "key", "stint" }, TileParts = { "head", "temps", "wear", "pressure" }, BarParts = { "head", "bars", "wear", "pressure" }, StripParts = { "top", "wear", "stripe", "line" };
    private readonly double?[] _temps = new double?[3], _tread = new double?[3];

    private static RectangleF Moved(RectangleF r, float dx, float dy) => new(r.X + dx, r.Y + dy, r.Width, r.Height);

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("look", "Style", RingsLook,
            new HudChoice(RingsLook, "Tiles", "A tile per tire: tread left, three temperature cells, a tread bar and the pressure"),
            new HudChoice(BarsLook, "Temperature bars", "Inner, middle and outer temperature as bars colored cold to hot, with tread and pressure"),
            new HudChoice(StripLook, "Strip", "The four tires side by side in one low row"),
            new HudChoice(OutlineLook, "Car outline", "A car from above with each tire colored by temperature or wear"),
            new HudChoice(TreadLook, "Tread depth", "Each tire's tread as grooves that get shallower as it wears")),
        TitleRow,
        HudOption.Choice("tireColor", "Tires colored by", "temps", new HudChoice("temps", "Temperature"), new HudChoice("wear", "Wear")),
        HudOption.Choice("tempShape", "Temperature shape", CellsShape,
            new HudChoice(CellsShape, "Cells", "Three boxes side by side"),
            new HudChoice(StripesShape, "Tread stripes", "Inner, middle and outer as three stripes on a tire")),
        HudOption.Bool("window", "Pressure window", false, "Marks your target cold pressure range beside each pressure"),
        HudOption.Int("windowLow", "Target from", 165, 50, 400, Units.KPa),
        HudOption.Int("windowHigh", "Target to", 180, 50, 400, Units.KPa),
        HudOption.Bool("pressure", "Pressures", true),
        HudOption.Bool("temps", "Temperatures", true),
        HudOption.Bool("wear", "Wear", true),
        HudOption.Bool("source", "Reading tag", true, "Live in the pit box, or the lap of the last reading, in the title row"),
        HudOption.Bool("key", "Color key", true, "Cold / right / warm / hot under the tires"),
        HudOption.Int("low", "Cold below", 70, 20, 120, "°C"),
        HudOption.Int("high", "Hot above", 105, 60, 160, "°C"),
        HudOption.Int(StayKey, "Stays after the pits", 30, 0, 300),
        HudOption.Choice("tempScale", "Color scale", TyreHeat.ColdHot,
            new HudChoice(TyreHeat.ColdHot, "Cold to hot", "Blue when cold, green in range, amber then red when hot"),
            new HudChoice(TyreHeat.One, "One color", "One color from faint to full as the tire heats up"),
            new HudChoice(TyreHeat.Fire, "Heat", "Dark red to orange to bright as the tire heats up")),
        HudOption.Color("tempColor", "Color", "Empty uses the overlay accent"),
        HudOption.Choice("wearShow", "Tread shown as", "percent", new HudChoice("percent", "Percent"), new HudChoice(WearBars, "Bars")),
        HudOption.Choice("carPaint", "Car color", "plain", new HudChoice("plain", "Overlay colors"), new HudChoice(PaintPick, "Color you pick"),
            new HudChoice(PaintOwn, "Your paint colors", "The colors picked with Style > Use my paint colors")),
        HudOption.Color("carColor", "Car color you pick"),
        HudOption.Choice("outlineTemps", "Temperature numbers", "avg", new HudChoice("avg", "Average"), new HudChoice("all", "Inside, middle, outside")),
        HudOption.Bool("rearWindow", "Separate rear target", false),
        HudOption.Int("rearLow", "Rear target from", 165, 50, 400, Units.KPa),
        HudOption.Int("rearHigh", "Rear target to", 180, 50, 400, Units.KPa),
        HudOption.Int("windowFar", "Red when off by more than", 0, 0, 60, Units.KPa, "0 keeps it amber"),
        HudOption.Bool("stint", "Last stint summary", false, "After a stop: the laps in the stint and the tread each tire used. iRacing only reads the tires in the pits"),
    };

    public const string StayKey = "stay";

    public static SizeF Natural(HudOptions o)
    {
        float head = o.Bool(TitleRow.Key) ? HeaderRoom : 0;
        bool temps = o.Bool("temps"), wear = o.Bool("wear"), pressure = o.Bool("pressure");
        float key = (temps && o.Bool("key") ? KeyRoom : 0) + (o.Bool("stint") ? StintRoom : 0);
        float tile = 12 + 24 + (temps ? 25 : 0) + (wear ? 11 : 0) + (pressure ? 20 : 0);
        return o.Choice("look") switch
        {
            OutlineLook => new SizeF(OutlineW, head + 12 + Math.Max(OutlineCar, 2 * (14 + 24 + (temps || wear ? 18 : 0) + (pressure ? 20 : 0)) + 20) + key),
            TreadLook => new SizeF(TilesW, head + 12 + (12 + 24 + (wear ? 44 : 0) + (pressure ? 20 : 0)) * 2 + 6 + key),
            BarsLook => new SizeF(BarsW, head + 12 + (tile + (temps ? 36 : 0)) * 2 + 6 + key),
            StripLook => new SizeF(StripW, head + 12 + tile + key),
            _ => new SizeF(TilesW, head + 12 + tile * 2 + 6 + key),
        };
    }

    internal static Color Heat(HudPalette p, double? celsius, int low, int high)
    {
        if (celsius is not { } t || !double.IsFinite(t)) return HudPalette.Alpha(p.LineStrong, 200);
        var cold = HudPalette.Mix(p.Slate, p.Lapped, 0.5);
        if (t < low - 8) return cold;
        if (t < low) return HudPalette.Mix(cold, p.Good, (t - (low - 8)) / 8);
        if (t < high - 10) return p.Good;
        if (t < high) return HudPalette.Mix(p.Good, p.Warn, (t - (high - 10)) / 10);
        if (t < high + 5) return HudPalette.Mix(p.Warn, p.Danger, (t - high) / 5);
        return p.Danger;
    }

    internal static double? Lowest(double? a, double? b, double? c)
    {
        double? low = null;
        if (a is { } x && double.IsFinite(x)) low = x;
        if (b is { } y && double.IsFinite(y) && (low is null || y < low)) low = y;
        if (c is { } z && double.IsFinite(z) && (low is null || z < low)) low = z;
        return low;
    }

    private static Color WearColor(HudPainter p, double left) => left < 0.5 ? p.P.DangerText : left < 0.75 ? p.P.WarnText : p.P.GoodText;

    private static string WearText(double? left) => left is { } w ? PooledText.Number("", w * 100, "0", CultureInfo.InvariantCulture, "%") : RaceFormat.Missing;

    private static string TempNumber(double? celsius, HudUnits u, string suffix = "") =>
        celsius is { } c && double.IsFinite(c) ? PooledText.Number("", u == HudUnits.Imperial ? c * 9 / 5 + 32 : c, "0", CultureInfo.CurrentCulture, suffix) : RaceFormat.Missing;

    private static string PressureNumber(double? kpa, HudUnits u) =>
        kpa is { } k && double.IsFinite(k) && k > 0
            ? PooledText.Number("", u == HudUnits.Imperial ? k * 0.145038 : k, u == HudUnits.Imperial ? "0.0" : "0", CultureInfo.CurrentCulture)
            : RaceFormat.Missing;

    private static string PressureUnit(HudUnits u) => u == HudUnits.Imperial ? Units.Psi : Units.KPa;

    private void Fill(TelemetryFrame f, int i)
    {
        _temps[0] = f.TyreTempInner[i];
        _temps[1] = f.TyreTempMiddle[i];
        _temps[2] = f.TyreTempOuter[i];
        _tread[0] = f.TyreWearInner[i];
        _tread[1] = f.TyreWearMiddle[i];
        _tread[2] = f.TyreWearOuter[i];
    }

    private double _signature = double.NaN;
    private int? _readLap;

    private static bool Any(double?[] values)
    {
        foreach (var x in values) if (x is not null) return true;
        return false;
    }

    internal static double Signature(TelemetryFrame f)
    {
        double sum = 0;
        for (int i = 0; i < 4; i++)
            sum += (f.TyreColdPressure[i] ?? 0) + (f.TyreTempMiddle[i] ?? 0) * 7 + (f.TyreWearMiddle[i] ?? 0) * 1000
                + (f.TyreTempInner[i] ?? 0) * 3 + (f.TyreWearInner[i] ?? 0) * 300;
        return sum;
    }

    private string Source(TelemetryFrame f)
    {
        double now = Signature(f);
        if (!double.IsNaN(_signature) && Math.Abs(now - _signature) > 1e-6) _readLap = f.Lap;
        _signature = now;
        if (f.InPitStall) return "In the pit box";
        return _readLap is { } lap ? PooledText.Number("Pit stop, lap ", lap) : "Last pit reading";
    }

    private double _leftPits = double.NegativeInfinity;

    internal static bool AtPits(TelemetryFrame f) =>
        f.Status == SimStatus.Connected && !f.IsReplayPlaying && (f.IsInGarage || f.InPitStall || f.OnPitRoad);

    public override bool HasContent(HudView v)
    {
        if (AtPits(v.Frame))
        {
            _leftPits = v.Now;
            _stint.Update(v.Frame);
            return true;
        }
        return v.Now - _leftPits < v.Options.Int(StayKey);
    }

    private readonly double?[] _held = new double?[28];
    private TelemetryFrame? _setsOf;
    private double?[][] _sets = [];

    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        if (!(p.IsPreview || f.Simulated) || p.ReducedMotion)
        {
            DrawTires(p, v);
            return;
        }
        if (_setsOf != f)
        {
            _setsOf = f;
            _sets = new[] { f.TyreColdPressure, f.TyreTempInner, f.TyreTempMiddle, f.TyreTempOuter, f.TyreWearInner, f.TyreWearMiddle, f.TyreWearOuter };
        }
        var sets = _sets;
        for (int k = 0; k < 7; k++)
            for (int i = 0; i < 4; i++)
                _held[k * 4 + i] = sets[k][i];
        Drift(f, v.Now);
        try { DrawTires(p, v); }
        finally
        {
            for (int k = 0; k < 7; k++)
                for (int i = 0; i < 4; i++)
                    sets[k][i] = _held[k * 4 + i];
        }
    }

    private static void Drift(TelemetryFrame f, double now)
    {
        double lap = now / 12.0;
        double corner = Math.Sin(lap * Math.Tau);
        double wearCreep = (now % 60.0) / 60.0;
        for (int i = 0; i < 4; i++)
        {
            bool left = i % 2 == 0, front = i < 2;
            double load = (left ? corner : -corner) * (front ? 1.2 : 0.8) + 0.4 * Math.Sin(lap * Math.Tau * 2 + i);
            double heat = 6 * load;
            if (f.TyreTempInner[i] is { } a) f.TyreTempInner[i] = a + heat * 1.1;
            if (f.TyreTempMiddle[i] is { } b) f.TyreTempMiddle[i] = b + heat;
            if (f.TyreTempOuter[i] is { } c) f.TyreTempOuter[i] = c + heat * (front ? 1.3 : 0.9);
            if (f.TyreColdPressure[i] is { } pr) f.TyreColdPressure[i] = pr + 3 * load;
            double wear = wearCreep * (front ? 0.05 : 0.035);
            if (f.TyreWearInner[i] is { } wi) f.TyreWearInner[i] = Math.Max(0, wi - wear * 1.1);
            if (f.TyreWearMiddle[i] is { } wm) f.TyreWearMiddle[i] = Math.Max(0, wm - wear);
            if (f.TyreWearOuter[i] is { } wo) f.TyreWearOuter[i] = Math.Max(0, wo - wear * (left ? 1.2 : 0.9));
        }
    }

    private void DrawTires(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Tires")) return;
        var f = v.Frame;
        var area = p.Header("Tires");
        string source = Source(f);
        if (v.Options.Bool("source"))
        {
            if (f.InPitStall) HudBits.HeaderTag(p, "Live in the pit box", p.P.GoodText);
            else HudBits.HeaderTag(p, source, p.P.Muted, false);
        }
        if (!Any(f.TyreColdPressure) && !Any(f.TyreTempMiddle) && !Any(f.TyreWearMiddle))
        {
            p.Text("This car doesn't report tire data", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        float d = p.Density;
        Prepare(p, v);
        _stint.Update(f);
        bool temps = v.Options.Bool("temps");
        float keyH = p.LineHeight(p.Label) + 6 * d, stintH = StintHeight(p);
        bool key = temps && v.Options.Bool("key") && area.Height >= keyH + 70 * d;
        bool stint = v.Options.Bool("stint") && area.Height >= stintH + (key ? keyH : 0) + 70 * d;
        Span<RectangleF> top = stackalloc RectangleF[3];
        p.Arrange(v, "tyres", area, false, 0, TopParts, stackalloc float[] { 0, key ? keyH : -1, stint ? stintH : -1 }, top);
        var body = top[0];
        if (key) Key(p, v, top[1]);
        if (stint) StintRow(p, top[2]);
        string look = v.Options.Choice("look");
        float th = (body.Height - 6 * d) / 2;
        bool tooShort = look switch
        {
            StripLook => body.Height < HeadHeight(p) + 12 * d,
            _ => th < HeadHeight(p) + 12 * d,
        };
        if (look == OutlineLook) tooShort = body.Height < 110 * d || body.Width < 220 * d;
        if (tooShort) look = body.Width >= 300 * d && body.Height >= HeadHeight(p) + 12 * d ? StripLook : GridLook;
        if (look == StripLook && body.Width < 240 * d) look = GridLook;
        switch (look)
        {
            case BarsLook: DrawTiles(p, v, f, body, true); break;
            case StripLook: DrawStrip(p, v, f, body); break;
            case OutlineLook: DrawOutline(p, v, f, body); break;
            case TreadLook: DrawTread(p, v, f, body); break;
            case GridLook: DrawGrid(p, v, f, body); break;
            default: DrawTiles(p, v, f, body, false); break;
        }
    }

    private const string GridLook = "grid";
    private static readonly string[] KeyWords = { "Cold", "Right", "Warm", "Hot" };
    private const string KeyC = "Inside to outside, °C", KeyF = "Inside to outside, °F";

    private static Font WearFont(HudPainter p) => p.Font(19f, true);

    private static float HeadHeight(HudPainter p) => p.LineHeight(WearFont(p));

    private void Key(HudPainter p, HudView v, RectangleF r)
    {
        float d = p.Density, sw = 8 * d, x = r.X + 2 * d, cy = r.Y + r.Height / 2;
        var font = p.Font(10.5f, false);
        int low = v.Options.Int("low"), high = v.Options.Int("high");
        string note = v.TempUnits == HudUnits.Imperial ? KeyF : KeyC;
        float nw = p.Measure(note, font) + 2;
        for (int i = 0; i < 4; i++)
        {
            double t = i switch { 0 => low - 12, 1 => (low + high) / 2.0, 2 => high - 2, _ => high + 8 };
            float ww = p.Measure(KeyWords[i], font) + 2;
            if (x + sw + 4 * d + ww > r.Right - nw - 6 * d) break;
            p.Fill(new RectangleF(x, cy - sw / 2, sw, sw), HeatOf(p.P, t, low, high), p.CornerRadius(2));
            p.Text(KeyWords[i], font, p.P.Muted, new RectangleF(x + sw + 4 * d, r.Y, ww, r.Height), HAlign.Left, VAlign.Center, false);
            x += sw + 4 * d + ww + 8 * d;
        }
        p.Text(note, font, p.P.Faint, new RectangleF(r.Right - nw, r.Y, nw, r.Height), HAlign.Right, VAlign.Center, false);
    }

    private static Color WearBase(HudPainter p, double left) => left < 0.5 ? p.P.Danger : left < 0.75 ? p.P.Warn : p.P.Good;

    private const string TreadWord = "tread", PressureWord = "Cold pressure";

    private void Head(HudPainter p, RectangleF r, int i, double? wear, bool wearOn)
    {
        float d = p.Density;
        p.Text(Names[i], p.SmallBold, p.P.Muted, r, HAlign.Left, VAlign.Center, false);
        if (!wearOn) return;
        if (_wearBars)
        {
            float nameW = p.Measure(Names[i], p.SmallBold) + 8 * d;
            float barW = Math.Min(64 * d, r.Width - nameW);
            if (barW >= 24 * d) WearCells(p, new RectangleF(r.Right - barW, r.Y, barW, r.Height), wear);
            return;
        }
        var font = WearFont(p);
        string text = WearText(wear);
        float tw = p.Measure(TreadWord, p.Tiny) + 2, vw = p.Measure(text, font) + 2;
        if (p.Terminal)
        {
            float nameW = p.Measure(Names[i], p.SmallBold) + 8 * d;
            float barW = Math.Min(60 * d, r.Width - nameW - vw - 6 * d);
            if (barW >= 24 * d && wear is { } left)
            {
                const int cells = 6;
                float cg = 2 * d, cw = (barW - cg * (cells - 1)) / cells, ch = 9 * d;
                float bx = r.Right - vw - 6 * d - barW, by = r.Y + (r.Height - ch) / 2;
                int lit = (int)Math.Round(Math.Clamp(left, 0, 1) * cells);
                for (int c = 0; c < cells; c++)
                    p.Fill(new RectangleF(bx + c * (cw + cg), by, cw, ch), c < lit ? p.P.Text : HudPalette.Alpha(p.P.Text, 34), 0);
            }
            p.Text(text, font, wear is { } wt ? WearColor(p, wt) : p.P.Faint, new RectangleF(r.Right - vw, r.Y, vw, r.Height), HAlign.Right, VAlign.Center, false);
            return;
        }
        bool word = vw + tw + 4 * d + p.Measure(Names[i], p.SmallBold) + 8 * d <= r.Width;
        if (word) p.Text(TreadWord, p.Tiny, p.P.Faint, new RectangleF(r.Right - tw, r.Y, tw, r.Height - 3 * d), HAlign.Right, VAlign.Bottom, false);
        p.Text(text, font, wear is { } ww ? WearColor(p, ww) : p.P.Faint, new RectangleF(r.Right - (word ? tw + 3 * d : 0) - vw, r.Y, vw, r.Height), HAlign.Right, VAlign.Center, false);
    }

    private void Cells(HudPainter p, HudView v, RectangleF r, int low, int high)
    {
        if (v.Options.Choice("tempShape") == StripesShape)
        {
            Stripes(p, v, r, low, high, true);
            return;
        }
        float d = p.Density, gap = 2 * d, cw = (r.Width - gap * 2) / 3;
        var font = p.Font(13f, true);
        for (int k = 0; k < 3; k++)
        {
            var cell = new RectangleF(r.X + k * (cw + gap), r.Y, cw, r.Height);
            var heat = HeatOf(p.P, _temps[k], low, high);
            p.Fill(cell, heat, p.CornerRadius(3));
            p.Text(TempNumber(_temps[k], v.TempUnits), font, HudPalette.On(heat), cell, HAlign.Center, VAlign.Center, false);
        }
    }

    private void TempBars(HudPainter p, HudView v, RectangleF r, int low, int high)
    {
        float d = p.Density, gap = 3 * d, cw = (r.Width - gap * 2) / 3, textH = p.LineHeight(p.SmallBold);
        var track = HudPalette.Alpha(p.P.LineStrong, 80);
        for (int k = 0; k < 3; k++)
        {
            var col = new RectangleF(r.X + k * (cw + gap), r.Y + textH, cw, r.Height - textH);
            p.Fill(col, track, p.CornerRadius(3));
            double t = _temps[k] is { } x && double.IsFinite(x) ? x : double.NaN;
            float share = double.IsNaN(t) ? 0 : (float)Math.Clamp((t - (low - 20)) / Math.Max(1, high + 10 - (low - 20)), 0.1, 1);
            float h = col.Height * share;
            var heat = HeatOf(p.P, _temps[k], low, high);
            var bar = new RectangleF(col.X, col.Bottom - h, col.Width, h);
            if (h > 0.5f)
            {
                p.Glow(bar, heat, p.CornerRadius(3));
                p.Fill(bar, heat, p.CornerRadius(3));
            }
            p.Text(TempNumber(_temps[k], v.TempUnits), p.SmallBold, p.P.Heading, new RectangleF(col.X - 4 * d, bar.Y - textH, col.Width + 8 * d, textH), HAlign.Center, VAlign.Center, false);
        }
    }

    private static void Pressure(HudPainter p, HudView v, RectangleF r, string label, string value, double? kpa, int tire)
    {
        float d = p.Density, vw = p.Measure(value, p.SmallBold) + 2;
        bool window = v.Options.Bool("window");
        var ink = TargetInk(p, v, tire, kpa);
        var (low, high) = Target(v, tire);
        var rest = new RectangleF(r.X, r.Y, Math.Max(0, r.Width - vw - 6 * d), r.Height);
        if (window && rest.Width >= 30 * d) TyreLooks.Window(p, rest, kpa, low, high);
        else p.Text(label, p.Small, p.P.Muted, rest, HAlign.Left, VAlign.Center);
        p.Number(value, p.SmallBold, ink, new RectangleF(r.Right - vw, r.Y, vw, r.Height), HAlign.Right, VAlign.Center);
    }

    private static string PressureText(double? kpa, HudUnits u)
    {
        string n = PressureNumber(kpa, u);
        return n == RaceFormat.Missing ? n : PooledText.Concat(n, " ", PressureUnit(u));
    }

    private void DrawGrid(HudPainter p, HudView v, TelemetryFrame f, RectangleF area)
    {
        float d = p.Density, gapX = 8 * d;
        float cw = (area.Width - gapX) / 2, ch = area.Height / 2;
        int low = v.Options.Int("low"), high = v.Options.Int("high");
        bool pressure = v.Options.Bool("pressure"), temps = v.Options.Bool("temps"), wearOn = v.Options.Bool("wear");
        float lineH = p.LineHeight(p.SmallBold), stripeH = 3 * d;
        bool stripe = temps && ch >= lineH + stripeH + 2 * d;
        for (int i = 0; i < 4; i++)
        {
            var cell = new RectangleF(area.X + i % 2 * (cw + gapX), area.Y + i / 2 * ch, cw, ch);
            Fill(f, i);
            float y = cell.Y + Math.Max(0, (ch - lineH - (stripe ? stripeH + 2 * d : 0)) / 2);
            var line = new RectangleF(cell.X, y, cell.Width, lineH);
            p.Text(Names[i], p.SmallBold, p.P.Muted, line, HAlign.Left, VAlign.Center, false);
            if (wearOn)
            {
                double? wear = Lowest(_tread[0], _tread[1], _tread[2]);
                float barW = Math.Min(48 * d, cell.Width - p.Measure(Names[i], p.SmallBold) - 8 * d);
                if (_wearBars && barW >= 20 * d) WearCells(p, new RectangleF(line.Right - barW, line.Y, barW, line.Height), wear);
                else p.Number(WearText(wear), p.SmallBold, wear is { } ww ? WearColor(p, ww) : p.P.Faint, line, HAlign.Right, VAlign.Center);
            }
            else if (pressure) p.Text(PressureNumber(f.TyreColdPressure[i], v.PressureUnits), p.SmallBold, TargetInk(p, v, i, f.TyreColdPressure[i]), line, HAlign.Right, VAlign.Center, false);
            else if (temps) p.Text(TempNumber(_temps[1], v.TempUnits, "°"), p.SmallBold, p.P.Heading, line, HAlign.Right, VAlign.Center, false);
            if (!stripe) continue;
            float gap = 2 * d, sw = (cell.Width - gap * 2) / 3, sy = line.Bottom + 2 * d;
            for (int k = 0; k < 3; k++)
                p.Fill(new RectangleF(cell.X + k * (sw + gap), sy, sw, stripeH), HeatOf(p.P, _temps[k], low, high), p.CornerRadius(2));
        }
    }

    private void DrawTiles(HudPainter p, HudView v, TelemetryFrame f, RectangleF area, bool bars)
    {
        float d = p.Density, gapX = 6 * d, gapY = 6 * d, between = 5 * d;
        float tw = (area.Width - gapX) / 2, th = (area.Height - gapY) / 2;
        int low = v.Options.Int("low"), high = v.Options.Int("high");
        bool pressure = v.Options.Bool("pressure"), temps = v.Options.Bool("temps"), wearOn = v.Options.Bool("wear");
        var inner = new RectangleF(area.X, area.Y, tw, th).Inflated(-7 * d, -6 * d);
        float headH = HeadHeight(p), tempH = bars ? Math.Max(30 * d, 56 * d) : 20 * d, wearH = 6 * d, pressH = p.LineHeight(p.Small);
        float room = inner.Height - headH;
        bool showTemps = temps && room >= tempH + between;
        if (showTemps && bars) tempH = Math.Max(30 * d, Math.Min(66 * d, room - between - (wearOn ? wearH + between : 0) - (pressure ? pressH + between : 0)));
        if (showTemps) room -= tempH + between;
        bool showWear = wearOn && room >= wearH + between;
        if (showWear) room -= wearH + between;
        bool showPress = pressure && room >= pressH + between;
        Span<RectangleF> parts = stackalloc RectangleF[4];
        string group = bars ? "tyres.bars" : "tyres.rings";
        p.Arrange(v, group, inner, false, between, bars ? BarParts : TileParts,
            stackalloc float[] { headH, showTemps ? tempH : -1, showWear ? wearH : -1, showPress ? pressH : -1 }, parts);
        for (int i = 0; i < 4; i++)
        {
            float dx = i % 2 * (tw + gapX), dy = i / 2 * (th + gapY);
            p.Tile(new RectangleF(area.X + dx, area.Y + dy, tw, th));
            Fill(f, i);
            double? wear = wearOn ? Lowest(_tread[0], _tread[1], _tread[2]) : null;
            Head(p, Moved(parts[0], dx, dy), i, wear, wearOn);
            if (showTemps)
            {
                if (bars) TempBars(p, v, Moved(parts[1], dx, dy), low, high);
                else Cells(p, v, Moved(parts[1], dx, dy), low, high);
            }
            if (showWear) p.Bar(Moved(parts[2], dx, dy), wear ?? 0, wear is { } w ? WearBase(p, w) : p.P.Muted);
            if (showPress) Pressure(p, v, Moved(parts[3], dx, dy), PressureWord, PressureText(f.TyreColdPressure[i], v.PressureUnits), f.TyreColdPressure[i], i);
        }
    }

    private void DrawStrip(HudPainter p, HudView v, TelemetryFrame f, RectangleF area)
    {
        float d = p.Density, gap = 6 * d, cw = (area.Width - gap * 3) / 4, between = 4 * d;
        int low = v.Options.Int("low"), high = v.Options.Int("high");
        bool pressure = v.Options.Bool("pressure"), temps = v.Options.Bool("temps"), wearOn = v.Options.Bool("wear");
        var inner = new RectangleF(area.X, area.Y, cw, area.Height).Inflated(-7 * d, -6 * d);
        float headH = HeadHeight(p), wearH = 6 * d, stripeH = 20 * d, lineH = p.LineHeight(p.Small);
        float room = inner.Height - headH;
        bool showWear = wearOn && room >= wearH + between;
        if (showWear) room -= wearH + between;
        bool showStripe = temps && room >= stripeH + between;
        if (showStripe) room -= stripeH + between;
        bool showLine = pressure && room >= lineH + between;
        Span<RectangleF> parts = stackalloc RectangleF[4];
        p.Arrange(v, "tyres.strip", inner, false, between, StripParts,
            stackalloc float[] { headH, showWear ? wearH : -1, showStripe ? stripeH : -1, showLine ? lineH : -1 }, parts);
        string unit = PressureUnit(v.PressureUnits);
        for (int i = 0; i < 4; i++)
        {
            float dx = i * (cw + gap);
            p.Tile(new RectangleF(area.X + dx, area.Y, cw, area.Height));
            Fill(f, i);
            double? wear = wearOn ? Lowest(_tread[0], _tread[1], _tread[2]) : null;
            Head(p, Moved(parts[0], dx, 0), i, wear, wearOn);
            if (showWear) p.Bar(Moved(parts[1], dx, 0), wear ?? 0, wear is { } w ? WearBase(p, w) : p.P.Muted);
            if (showStripe) Cells(p, v, Moved(parts[2], dx, 0), low, high);
            if (showLine) Pressure(p, v, Moved(parts[3], dx, 0), unit, PressureNumber(f.TyreColdPressure[i], v.PressureUnits), f.TyreColdPressure[i], i);
        }
    }
}
