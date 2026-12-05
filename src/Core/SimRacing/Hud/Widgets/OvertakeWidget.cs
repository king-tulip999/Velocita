using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class OvertakeWidget : HudWidget
{
    public const string Banner = "banner", Edge = "edge", Card = "card", Chevrons = "chevrons", Mirror = "mirror";
    public const string RightEdge = "right", LeftEdge = "left";
    public const double W = 460, H = 44;
    private const float BannerH = 54, EdgeW = 84, CardW = 352;
    private const double SampleGap = -0.6, SampleGainPerLap = 0.4;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const string PerLap = "/lap";

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Banner,
            new HudChoice(Banner, "Top banner", "A banner with who's catching and the gap"),
            new HudChoice(Edge, "Edge glow", "A glowing bar down the screen edge"),
            new HudChoice(Card, "Who and when", "Who's coming, how fast and the corner they'll reach you in"),
            new HudChoice(Chevrons, "Edge chevrons", "Chevrons at the end of the side they're coming: make the widget as wide as your screen so its ends sit at the screen edges"),
            new HudChoice(Mirror, "Mirror", "The warning in a mirror shape, the car growing as it closes")),
        TitleRow,
        HudOption.Number("within", "Show a car within", 1.0, 0.3, 3, 0.1, Units.S, "Shows while a car behind is this close and catching you"),
        HudOption.Bool("sameClass", "Only my class", true),
        HudOption.Bool("gain", "Gaining a lap", true, "How much the car behind gains on you each lap, beside the gap"),
        HudOption.Bool("likely", "Where they reach you", true, "The corner the car behind will likely reach you in, beside their name"),
        HudOption.Choice("edge", "Screen edge", RightEdge,
            new HudChoice(RightEdge, "Right", "Place the widget on the right edge of the screen"),
            new HudChoice(LeftEdge, "Left", "Place the widget on the left edge of the screen")),
        HudOption.Int("length", "Bar length", 320, 120, 1200, "px"),
        HudOption.Bool("speed", "Closing speed", false, "How much faster the car behind is going than you, from how quickly the gap shrinks"),
    };

    internal static double? ClosingMetresPerSecond(double? trend, double? mySpeed) =>
        trend is < 0 and var t && mySpeed is > 1 and var v ? -t * v : null;

    private static string ClosingValue(double metresPerSecond, Config.HudUnits units)
    {
        double value = RaceFormat.SpeedValue(metresPerSecond, units);
        return PooledText.Number("", value, value < 10 ? "0.0" : "0", Inv);
    }

    private static string SpeedText(string lead, double metresPerSecond, Config.HudUnits units) =>
        PooledText.Concat(lead, ClosingValue(metresPerSecond, units), PooledText.Concat(" ", RaceFormat.SpeedUnit(units)));

    private static double? Closing(HudView v, OvertakeThreat t) => v.Options.Bool("speed") ? ClosingMetresPerSecond(t.Trend, v.Frame.Speed) : null;

    private long _seq = long.MinValue;
    private OvertakeThreat? _live;
    private int _held = -1;
    private readonly DuelSnapshot _duel = new();
    private long _duelSeq = long.MinValue;
    private int _duelCar = -1;
    private readonly PointF[] _spark = new PointF[DuelSnapshot.HistoryLaps + 1];
    private readonly PointF[] _chevron = new PointF[3];

    public override bool HasContent(HudView v) => Live(v) is not null;

    private OvertakeThreat? Live(HudView v)
    {
        var f = v.Frame;
        if (f.Sequence == _seq) return _live;
        _seq = f.Sequence;
        _live = f.Status == SimStatus.Connected && !f.IsReplayPlaying
            ? Overtake.Find(f, v.Race.Gaps, v.Race.Profile, v.Options.Bool("sameClass"), v.Options.Number("within"), _held)
            : null;
        _held = _live?.Car ?? -1;
        return _live;
    }

    private static OvertakeThreat? Sample(HudView v)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if ((uint)me >= TelemetryFrame.MaxCars) return null;
        int myClass = FieldOrder.ClassOf(f, me), best = -1;
        double bestGap = double.NegativeInfinity;
        for (int i = 0; i < TelemetryFrame.MaxCars; i++)
        {
            if (i == me || !f.CarActive(i) || f.CarOnPitRoad[i] || FieldOrder.ClassOf(f, i) != myClass) continue;
            if (FieldOrder.GapSeconds(f, me, i, v.Race.Profile) is not { } g || g >= 0) continue;
            if (g > bestGap) { bestGap = g; best = i; }
        }
        if (best < 0) return null;
        double lap = FieldOrder.LapTimeOf(f, me) ?? 100;
        return new OvertakeThreat(best, SampleGap, -SampleGainPerLap / lap, false, OvertakeSide.Unknown);
    }

    public override void Draw(HudPainter p, HudView v)
    {
        string style = v.Options.Choice("style");
        if (style == Card) { if (DrawWaiting(p, v, "Catching you")) return; }
        else if (DrawWaiting(p, v)) return;
        var threat = Live(v);
        if (threat is null && (p.IsPreview || v.Frame.Simulated)) threat = Sample(v);
        switch (style)
        {
            case Edge: DrawEdge(p, v, threat); break;
            case Card: DrawCard(p, v, threat); break;
            case Chevrons: DrawChevrons(p, v, threat); break;
            case Mirror: DrawMirror(p, v, threat); break;
            default: DrawBanner(p, v, threat); break;
        }
    }

    private static string WhenText(HudView v) => PooledText.Number("Shows when a car closes within ", v.Options.Number("within"), "0.0", Inv, " " + Core.Services.Units.S);

    private static string GapText(OvertakeThreat t) => t.Alongside ? "0.0" : PooledText.Number("", t.Behind, "0.0", Inv);

    private static string CarNumber(TelemetryFrame f, int car) =>
        f.Session.ByCar.TryGetValue(car, out var d) && d.CarNumber.Length > 0 ? PooledText.Concat("#", d.CarNumber) : RaceFormat.Missing;

    private static string SideWord(OvertakeSide side) => side switch
    {
        OvertakeSide.Left => "Car left",
        OvertakeSide.Right => "Car right",
        OvertakeSide.Both => "Both sides",
        _ => "Closing",
    };

    private void Arrow(HudPainter p, float cx, float cy, float size, Color c, bool up)
    {
        float w = size * 0.5f, h = size * 0.5f;
        float stroke = Math.Max(1.5f, size * 0.18f);
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (up)
        {
            p.Line(cx, cy - h, cx, cy + h, c, stroke);
            p.Line(cx - w, cy - h + w, cx, cy - h, c, stroke);
            p.Line(cx + w, cy - h + w, cx, cy - h, c, stroke);
        }
        else
        {
            _chevron[0] = new PointF(cx - w, cy - h);
            _chevron[1] = new PointF(cx + w, cy);
            _chevron[2] = new PointF(cx - w, cy + h);
            g.DrawLines(p.Pen(c, stroke), _chevron);
        }
        g.SmoothingMode = old;
    }

    private void Chevron(HudPainter p, float cx, float cy, float size, Color c, int direction)
    {
        float w = size * 0.5f, h = size * 0.32f;
        switch (direction)
        {
            case 0:
                _chevron[0] = new PointF(cx - w, cy + h);
                _chevron[1] = new PointF(cx, cy - h);
                _chevron[2] = new PointF(cx + w, cy + h);
                break;
            case 1:
                _chevron[0] = new PointF(cx - h, cy - w);
                _chevron[1] = new PointF(cx + h, cy);
                _chevron[2] = new PointF(cx - h, cy + w);
                break;
            default:
                _chevron[0] = new PointF(cx + h, cy - w);
                _chevron[1] = new PointF(cx - h, cy);
                _chevron[2] = new PointF(cx + h, cy + w);
                break;
        }
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawLines(p.Pen(c, Math.Max(2, size * 0.16f)), _chevron);
        g.SmoothingMode = old;
    }

    private static readonly string[] BannerParts = { "side", "driver", "gap", "gain", "speed" };

    private static string BannerWord(OvertakeThreat t) => !t.Alongside ? "Closing" : t.Side switch
    {
        OvertakeSide.Left => "Left",
        OvertakeSide.Right => "Right",
        OvertakeSide.Both => "Both sides",
        _ => "Alongside",
    };

    private void SideIcon(HudPainter p, OvertakeThreat t, float cx, float cy, float size, Color c)
    {
        if (!t.Alongside) Arrow(p, cx, cy, size, c, true);
        else if (t.Side == OvertakeSide.Left) Chevron(p, cx, cy, size, c, 2);
        else if (t.Side == OvertakeSide.Right) Chevron(p, cx, cy, size, c, 1);
        else Arrow(p, cx, cy, size, c, false);
    }

    private static void Figure(HudPainter p, RectangleF r, string value, string? unit, Color color, string label)
    {
        float d = p.Density;
        var font = p.Font(18f, true);
        float vh = p.LineHeight(font) - 2 * d, lh = p.LineHeight(p.Label), top = r.Y + (r.Height - vh - lh) / 2;
        var valueBox = new RectangleF(r.X, top, r.Width - 4 * d, vh);
        if (unit is null) p.Text(value, font, color, valueBox, HAlign.Right, VAlign.Center, false);
        else p.Number(value, unit, font, color, valueBox, HAlign.Right, VAlign.Center);
        p.Text(p.LabelText(label), p.Label, p.LabelColor, new RectangleF(r.X, top + vh, r.Width - 4 * d, lh), HAlign.Right, VAlign.Center, false);
    }

    private static double Pulse(HudPainter p, HudView v)
    {
        if (p.ReducedMotion || p.NoFlash) return 1;
        double phase = v.Now * 2 % 1;
        return 0.5 - 0.5 * Math.Cos(phase * Math.PI * 2);
    }

    private void DrawBanner(HudPainter p, HudView v, OvertakeThreat? threat)
    {
        var f = v.Frame;
        float d = p.Density, h = BannerH * d, pad = 4 * d, gap = 4 * d;
        p.Need(p.Bounds.Width, h);
        p.Panel(new RectangleF(p.Bounds.X, p.Bounds.Y, p.Bounds.Width, h));
        var inner = new RectangleF(p.Bounds.X + pad, p.Bounds.Y + pad, p.Bounds.Width - pad * 2, h - pad * 2);
        if (threat is not { } t)
        {
            p.Text(WhenText(v), p.Small, p.P.Faint, inner, HAlign.Center, VAlign.Center);
            return;
        }
        var font = p.Font(16f, true);
        var alarm = t.Alongside ? p.P.Danger : p.P.Warn;
        var ink = HudPalette.On(alarm);
        double pulse = Pulse(p, v);
        int chipA = (int)(175 + 65 * pulse);
        string word = p.LabelText(BannerWord(t));
        float icon = 16 * d;
        float chipW = MathF.Ceiling(12 * d + icon + 7 * d + p.Measure(word, font) + 14 * d);
        var figFont = p.Font(18f, true);
        float figW = MathF.Ceiling(Math.Max(p.Measure("00.0", figFont) + p.Measure(Units.S, p.SmallBold) + 4 * d, p.Measure(p.LabelText("Gaining a lap"), p.Label)) + 14 * d);
        double? lap = FieldOrder.LapTimeOf(f, f.PlayerCarIdx);
        double? gain = t.Alongside ? null : t.GainPerLap(lap);
        float minName = 90 * d;
        bool showWord = inner.Width >= chipW + gap + figW + gap + minName;
        if (!showWord) chipW = MathF.Ceiling(icon + 20 * d);
        bool showName = inner.Width >= chipW + gap + figW + gap + minName;
        bool showGain = gain is not null && v.Options.Bool("gain") && inner.Width >= chipW + gap + figW * 2 + gap * 2 + minName * 2.2f;
        double? closing = Closing(v, t);
        string speedUnit = RaceFormat.SpeedUnit(v.SpeedUnits);
        float speedW = MathF.Ceiling(Math.Max(p.Measure("00.0", figFont) + p.Measure(speedUnit, p.SmallBold) + 4 * d, p.Measure(p.LabelText("Closing speed"), p.Label)) + 14 * d);
        bool showSpeed = closing is not null && inner.Width >= chipW + gap + figW * (showGain ? 2 : 1) + speedW + gap * (showGain ? 3 : 2) + minName * 2.2f;
        string gapNum = GapText(t);
        if (inner.Width < chipW + gap + figW)
        {
            p.Fill(inner, p.Solid(alarm, chipA), p.CornerRadius(4));
            p.Number(gapNum, Units.S, font, ink, inner, HAlign.Center, VAlign.Center);
            return;
        }
        Span<RectangleF> parts = stackalloc RectangleF[5];
        p.Arrange(v, "overtake.banner", inner, true, gap, BannerParts, stackalloc float[] { chipW, showName ? 0 : -1, figW, showGain ? figW : -1, showSpeed ? speedW : -1 }, parts);
        var chip = new RectangleF(parts[0].X, inner.Y, chipW, inner.Height);
        p.Glow(chip, alarm, p.CornerRadius(5));
        if (p.P.Dark && !p.ReducedGlow) p.Fill(chip.Inflated(3 * d, 3 * d), HudPalette.Alpha(alarm, (int)(10 + 40 * pulse)), p.CornerRadius(5) + 3 * d);
        p.Gradient(chip, p.Solid(alarm, chipA), p.Solid(HudPalette.Mix(alarm, Color.White, 0.25 * pulse), chipA), p.CornerRadius(5));
        if (showWord)
        {
            SideIcon(p, t, chip.X + 12 * d + icon / 2, chip.Y + chip.Height / 2, icon, ink);
            p.Text(word, font, ink, new RectangleF(chip.X + 12 * d + icon + 7 * d, chip.Y, chip.Width - 12 * d - icon - 7 * d, chip.Height), HAlign.Left, VAlign.Center, false);
        }
        else SideIcon(p, t, chip.X + chip.Width / 2, chip.Y + chip.Height / 2, icon, ink);
        var gapBox = new RectangleF(parts[2].X, inner.Y, figW, inner.Height);
        if (t.Alongside) Figure(p, gapBox, p.LabelText("Side"), null, p.P.DangerText, "Behind you");
        else Figure(p, gapBox, gapNum, Units.S, p.P.WarnText, "Behind you");
        if (showGain) Figure(p, new RectangleF(parts[3].X, inner.Y, figW, inner.Height), PooledText.Number("", gain!.Value, "0.0", Inv), Units.S, p.P.Heading, "Gaining a lap");
        if (showSpeed) Figure(p, new RectangleF(parts[4].X, inner.Y, speedW, inner.Height), ClosingValue(closing!.Value, v.SpeedUnits), speedUnit, p.P.Heading, "Closing speed");
        for (int i = 2; i < 5; i++)
            if ((i == 2 || i == 3 && showGain || i == 4 && showSpeed) && parts[i].X > inner.X + 1) p.Divider(parts[i].X - gap / 2, inner.Y + 4 * d, inner.Bottom - 4 * d);
        if (!showName) return;
        var line = parts[1].Inflated(-6 * d, 0);
        string note = t.Alongside || !v.Options.Bool("likely") ? "" : CatchAt(v, t, lap);
        float noteW = 0;
        if (t.Alongside)
        {
            string pill = p.LabelText("Alongside");
            float pw = MathF.Ceiling(p.Measure(pill, p.Label) + 12 * d), ph = MathF.Ceiling(p.LineHeight(p.Label) + 4 * d);
            if (line.Width - pw - 8 * d >= minName * 0.6f)
            {
                p.Pill(new RectangleF(line.Right - pw, line.Y + (line.Height - ph) / 2, pw, ph), pill, p.Solid(p.P.DangerSoft, 240), p.Label, p.P.DangerText);
                noteW = pw + 8 * d;
            }
        }
        else if (note.Length > 0 && !ReferenceEquals(note, RaceFormat.Missing))
        {
            string likely = PooledText.Concat("likely at ", note);
            float lw = MathF.Ceiling(p.Measure(likely, p.Small) + 2);
            if (line.Width - lw - 8 * d >= minName * 1.8f)
            {
                p.Text(likely, p.Small, p.P.Muted, new RectangleF(line.Right - lw, line.Y, lw, line.Height), HAlign.Right, VAlign.Center, false);
                noteW = lw + 8 * d;
            }
        }
        line.Width -= noteW;
        DriverLine(p, f, t.Car, line, font, false);
    }

    private static float DriverLine(HudPainter p, TelemetryFrame f, int car, RectangleF box, Font font, bool badges)
    {
        float d = p.Density, x = box.X;
        f.Session.ByCar.TryGetValue(car, out var driver);
        if (driver is not null && f.Session.NumCarClasses > 1 && driver.ClassLabel.Length > 0)
        {
            var pillFont = p.Font(11f, true);
            float pw = MathF.Ceiling(p.Measure(driver.ClassLabel, pillFont) + 10 * d), ph = MathF.Ceiling(p.LineHeight(pillFont) + 2 * d);
            if (pw < box.Width * 0.4f)
            {
                p.Pill(new RectangleF(x, box.Y + (box.Height - ph) / 2, pw, ph), driver.ClassLabel, p.ClassColor(f.Session, driver.ClassId), pillFont);
                x += pw + 7 * d;
            }
        }
        float right = box.Right;
        if (badges && driver is not null)
        {
            float bw = 96 * d;
            if (right - x > bw + 80 * d)
            {
                HudTable.Badge(p, new RectangleF(right - bw, box.Y, bw, box.Height), driver.License, driver.IRating, "both", false);
                right -= bw + 6 * d;
            }
        }
        string number = CarNumber(f, car);
        float nw = p.Measure(number, font);
        p.Text(number, font, p.P.Heading, new RectangleF(x, box.Y, nw + 2, box.Height), HAlign.Left, VAlign.Center, false);
        x += nw + 6 * d;
        if (driver is not null && driver.Name.Length > 0 && right - x > 20 * d)
            p.Text(driver.Name, font, p.P.Text, new RectangleF(x, box.Y, right - x, box.Height), HAlign.Left, VAlign.Center);
        return x;
    }

    private static readonly string[] EdgeParts = { "arrows", "tile" };

    private void DrawEdge(HudPainter p, HudView v, OvertakeThreat? threat)
    {
        var f = v.Frame;
        float d = p.Density, w = EdgeW * d, h = v.Options.Int("length") * d;
        p.Need(w, h);
        bool right = v.Options.Choice("edge") != LeftEdge;
        var r = new RectangleF(p.Bounds.X, p.Bounds.Y, Math.Min(w, p.Bounds.Width), Math.Min(h, p.Bounds.Height));
        float barW = 5 * d, glowW = 36 * d;
        var bar = right ? new RectangleF(r.Right - barW, r.Y, barW, r.Height) : new RectangleF(r.X, r.Y, barW, r.Height);
        float lineH = p.LineHeight(p.Label), numH = p.LineHeight(p.SmallBold), valH = p.LineHeight(p.Big);
        float tileH = numH + valH + lineH * 2 + 12 * d;
        var column = right ? RectangleF.FromLTRB(r.X + 2 * d, r.Y + 6 * d, bar.X - 6 * d, r.Bottom - 6 * d) : RectangleF.FromLTRB(bar.Right + 6 * d, r.Y + 6 * d, r.Right - 2 * d, r.Bottom - 6 * d);
        bool tileFits = column.Height >= tileH + 40 * d && column.Width >= 44 * d;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "overtake.edge", column, false, 6 * d, EdgeParts, stackalloc float[] { 0, tileFits ? tileH : -1 }, parts);
        if (threat is not { } t)
        {
            p.Fill(bar, HudPalette.Alpha(p.P.Faint, 50));
            p.Text("Overtake alert", p.Tiny, p.P.Faint, column, HAlign.Center, VAlign.Center);
            return;
        }
        bool mySide = t.Alongside && (t.Side == OvertakeSide.Both || (t.Side == OvertakeSide.Right) == right);
        if (t.Alongside && !mySide) return;
        var color = mySide ? p.P.Danger : p.P.Warn;
        double within = Math.Max(0.1, v.Options.Number("within"));
        double k = mySide ? 1 : Math.Clamp(1 - t.Behind / within, 0.15, 1);
        int glowA = (int)(255 * (0.25 + 0.65 * k));
        var glow = right ? new RectangleF(bar.X - glowW, r.Y, glowW, r.Height) : new RectangleF(bar.Right, r.Y, glowW, r.Height);
        p.Gradient(glow, right ? HudPalette.Alpha(color, 0) : HudPalette.Alpha(color, glowA / 2), right ? HudPalette.Alpha(color, glowA / 2) : HudPalette.Alpha(color, 0));
        p.Fill(bar, color);
        var arrows = parts[0];
        float cx = right ? bar.X - 20 * d : bar.Right + 20 * d, size = 20 * d, step = 30 * d;
        double phase = p.ReducedMotion ? 0 : v.Now * 2 % 1;
        for (int i = 0; i < 4; i++)
        {
            float cy = mySide ? arrows.Y + size + i * step : arrows.Bottom - size - (float)((i + phase) * step);
            if (cy < arrows.Y + size / 2 || cy > arrows.Bottom - size / 2) continue;
            double fade = mySide ? 1 - i * 0.25 : Math.Clamp((cy - arrows.Y) / Math.Max(1, arrows.Height), 0, 1);
            int alpha = (int)(255 * Math.Clamp(fade * (0.4 + 0.6 * k), 0.15, 1));
            Chevron(p, cx, cy, size, HudPalette.Alpha(color, alpha), mySide ? right ? 1 : 2 : 0);
        }
        if (!tileFits) return;
        var tile = parts[1];
        p.Fill(tile, p.Solid(p.PanelColor, 235), p.CornerRadius(6));
        p.Outline(new RectangleF(tile.X + 0.5f, tile.Y + 0.5f, tile.Width - 1, tile.Height - 1), HudPalette.Alpha(p.P.LineStrong, 170), 1, p.CornerRadius(6));
        float y = tile.Y + 5 * d;
        p.Text(CarNumber(f, t.Car), p.SmallBold, p.P.Heading, new RectangleF(tile.X, y, tile.Width, numH), HAlign.Center, VAlign.Center, false);
        y += numH;
        var valBox = new RectangleF(tile.X, y, tile.Width, valH);
        if (mySide) p.Text(p.LabelText("Side"), p.Big, p.P.DangerText, valBox, HAlign.Center, VAlign.Center, false);
        else p.Text(GapText(t), p.Big, p.P.WarnText, valBox, HAlign.Center, VAlign.Center, false);
        y += valH;
        string unit = mySide ? p.LabelText(t.Side == OvertakeSide.Both ? "Both" : right ? "Right" : "Left") : p.LabelText(Units.S + " behind");
        p.Text(unit, p.Label, p.LabelColor, new RectangleF(tile.X, y, tile.Width, lineH), HAlign.Center, VAlign.Center, false);
        y += lineH;
        string state = !mySide && Closing(v, t) is { } edgeSpeed ? SpeedText("+", edgeSpeed, v.SpeedUnits) : mySide ? "Hold line" : "Closing";
        p.Text(p.LabelText(state), p.Label, mySide ? p.P.DangerText : p.P.WarnText, new RectangleF(tile.X, y, tile.Width, lineH), HAlign.Center, VAlign.Center, false);
    }

    private static readonly string[] Tiles = { "Behind you", "Gaining a lap", "Likely reaches you" };
    private static readonly string[] CardParts = { "driver", "stats", "trend", "sectors" };
    private static readonly string[] CardTileParts = { "behind", "gain", "at" };

    private void DrawCard(HudPainter p, HudView v, OvertakeThreat? threat)
    {
        var f = v.Frame;
        float d = p.Density;
        float nameH = 32 * d, tileH = p.BoxedStatHeight(p.Big), sparkH = 62 * d, footH = p.LineHeight(p.SmallBold) + 8 * d, gap = 6 * d;
        float body = nameH + gap + tileH + gap + sparkH + gap + footH;
        p.NeedWidth(260 * d);
        p.NeedBelow(p.HeaderBody(), body);
        string? stake = null;
        if (threat is { } st && Overtake.AtStake(f, st.Car) is var (from, to)) stake = PooledText.Number("P", from, " → P", to, " if they pass");
        var area = p.Header("Catching you", stake, p.P.WarnText, body);
        if (threat is not { } t)
        {
            p.Text(WhenText(v), p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        int me = f.PlayerCarIdx;
        double? lap = FieldOrder.LapTimeOf(f, me);
        Span<RectangleF> parts = stackalloc RectangleF[4];
        p.Arrange(v, "overtake.card", new RectangleF(area.X, area.Y, area.Width, Math.Max(area.Height, body)), false, gap, CardParts, stackalloc float[] { nameH, tileH, sparkH, footH }, parts);
        var nameRow = new RectangleF(area.X, parts[0].Y, area.Width, nameH);
        p.Fill(nameRow, p.Solid(p.Raised(p.P.Dark ? 0.08 : 0.05)), p.CornerRadius(4));
        var cardAlarm = t.Alongside ? p.P.Danger : p.P.Warn;
        double cardPulse = Pulse(p, v);
        p.Fill(new RectangleF(nameRow.X, nameRow.Y, 3 * d, nameRow.Height), HudPalette.Alpha(cardAlarm, (int)(120 + 135 * cardPulse)), p.CornerRadius(2));
        p.Outline(nameRow.Inflated(-0.5f, -0.5f), HudPalette.Alpha(cardAlarm, (int)(40 + 120 * cardPulse)), 1.5f * d, p.CornerRadius(4));
        DriverLine(p, f, t.Car, nameRow.Inflated(-8 * d, 0), p.Font(15f, true), true);

        string behind = t.Alongside ? p.LabelText(SideWord(t.Side)) : PooledText.Number("", t.Behind, "0.0", Inv, " " + Units.S);
        string gain = t.GainPerLap(lap) is { } g ? PooledText.Number("", g, "0.0", Inv, " " + Units.S) : RaceFormat.Missing;
        string at = CatchAt(v, t, lap);
        Span<RectangleF> tiles = stackalloc RectangleF[3];
        p.Arrange(v, "overtake.card.tiles", new RectangleF(area.X, parts[1].Y, area.Width, tileH), true, gap, CardTileParts, stackalloc float[] { 0, 0, 0 }, tiles);
        p.BoxedStat(tiles[0], Tiles[0], behind, t.Alongside ? p.P.DangerText : p.P.WarnText, p.Big);
        p.BoxedStat(tiles[1], Tiles[1], gain, t.GainPerLap(lap) is null ? p.P.Faint : p.P.Heading, p.Big);
        p.BoxedStat(tiles[2], Tiles[2], at, p.P.Heading, p.Big);

        FillDuel(v, t.Car);
        var spark = new RectangleF(area.X, parts[2].Y, area.Width, sparkH);
        Spark(p, spark);

        var foot = new RectangleF(area.X, parts[3].Y, area.Width, footH);
        if (foot.Y > area.Y) p.Line(foot.X, MathF.Round(foot.Y) + 0.5f, foot.Right, MathF.Round(foot.Y) + 0.5f, p.P.Line, 1);
        var text = new RectangleF(foot.X, foot.Y + 4 * d, foot.Width, footH - 4 * d);
        if (Closing(v, t) is { } cardSpeed)
        {
            string speedText = SpeedText("closing ", cardSpeed, v.SpeedUnits);
            float cw = MathF.Ceiling(p.Measure(speedText, p.SmallBold) + 2);
            if (cw < text.Width * 0.4f)
            {
                p.Text(speedText, p.SmallBold, p.P.WarnText, new RectangleF(text.Right - cw, text.Y, cw, text.Height), HAlign.Right, VAlign.Center, false);
                text.Width -= cw + 10 * d;
            }
        }
        if (t.Alongside)
        {
            string side = t.Side switch { OvertakeSide.Left => "Alongside on your left", OvertakeSide.Right => "Alongside on your right", OvertakeSide.Both => "Alongside on both sides", _ => "Alongside" };
            float sw = MathF.Ceiling(p.Measure(side, p.SmallBold) + 2);
            p.Text(side, p.SmallBold, p.P.DangerText, new RectangleF(text.X, text.Y, Math.Min(sw, text.Width), text.Height), HAlign.Left, VAlign.Center, false);
            p.Text("· hold your line", p.Small, p.P.Muted, RectangleF.FromLTRB(text.X + sw + 4 * d, text.Y, text.Right, text.Bottom), HAlign.Left, VAlign.Center);
        }
        else if (QuickerIn() is { } where)
        {
            const string lead = "Quicker than you in ";
            float lw = MathF.Ceiling(p.Measure(lead, p.Small)), ww = MathF.Ceiling(p.Measure(where, p.SmallBold) + 2);
            p.Text(lead, p.Small, p.P.Muted, new RectangleF(text.X, text.Y, Math.Min(lw + 2, text.Width), text.Height), HAlign.Left, VAlign.Center, false);
            p.Text(where, p.SmallBold, p.P.Heading, new RectangleF(text.X + lw, text.Y, Math.Max(0, Math.Min(ww, text.Right - text.X - lw)), text.Height), HAlign.Left, VAlign.Center, false);
            p.Text("last lap", p.Small, p.P.Muted, RectangleF.FromLTRB(text.X + lw + ww + 3 * d, text.Y, text.Right, text.Bottom), HAlign.Left, VAlign.Center);
        }
        else p.Text("Not quicker than you in any sector last lap", p.Small, p.P.Muted, text, HAlign.Left, VAlign.Center);
    }

    private string? QuickerIn()
    {
        if (!_duel.HasLastSectors) return null;
        string? list = null, last = null;
        for (int i = 0; i < _duel.Sectors; i++)
        {
            if (_duel.LastSector[i] <= 0.02) continue;
            string name = PooledText.Number("S", i + 1);
            if (last is not null) list = list is null ? last : PooledText.Concat(list, ", ", last);
            last = name;
        }
        if (last is null) return null;
        return list is null ? last : PooledText.Concat(list, " and ", last);
    }

    private static string CatchAt(HudView v, OvertakeThreat t, double? lap)
    {
        if (t.Alongside) return "Now";
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (t.TimeToCatch is not { } seconds || lap is not { } l || seconds > l) return RaceFormat.Missing;
        double est = f.HasCarEstTime ? f.CarEstTime[me] : 0;
        return Overtake.CatchPct(f.CarLapDistPct[me], est, l, seconds, v.Race.Profile) is { } pct ? v.Race.Turns.Where(pct, true) : RaceFormat.Missing;
    }

    private void FillDuel(HudView v, int car)
    {
        var f = v.Frame;
        if (f.Sequence == _duelSeq && car == _duelCar) return;
        _duelSeq = f.Sequence;
        _duelCar = car;
        v.Race.Duels.Fill(_duel, f.PlayerCarIdx, car, f.SessionKind == SessionKind.Race, f.SessionTime ?? 0, (uint)car < TelemetryFrame.MaxCars && f.CarOnPitRoad[car]);
    }

    private void Spark(HudPainter p, RectangleF r)
    {
        float d = p.Density;
        p.Tile(r);
        int n = _duel.HistoryCount;
        var labelBox = new RectangleF(r.X + 8 * d, r.Y + 3 * d, r.Width - 16 * d, p.LineHeight(p.Label));
        p.Text(p.LabelText(n >= 2 ? PooledText.Number("Gap at the line, last ", n, " laps") : "Gap at the line shows after a lap"), p.Label, p.LabelColor, labelBox, HAlign.Left, VAlign.Center);
        if (n < 2) return;
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        for (int i = 0; i < n; i++)
        {
            double gv = Math.Abs(_duel.HistoryGap[i]);
            lo = Math.Min(lo, gv);
            hi = Math.Max(hi, gv);
        }
        if (hi - lo < 0.2) { hi = lo + 0.2; }
        var tagFont = p.Tiny;
        string first = PooledText.Number("", Math.Abs(_duel.HistoryGap[0]), "0.0", Inv, " " + Units.S);
        float labelW = MathF.Ceiling(Math.Max(p.Measure(first, tagFont), p.Measure("00.0 S", tagFont)) + 6 * d);
        var plot = RectangleF.FromLTRB(r.X + labelW + 6 * d, labelBox.Bottom + 6 * d, r.Right - labelW - 6 * d, r.Bottom - 8 * d);
        if (plot.Width < 20 * d || plot.Height < 8 * d) return;
        double x0 = _duel.HistoryX[0], x1 = _duel.HistoryX[n - 1];
        double span = Math.Max(1e-6, x1 - x0);
        for (int i = 0; i < n; i++)
        {
            double gv = Math.Abs(_duel.HistoryGap[i]);
            _spark[i] = new PointF(plot.X + (float)((_duel.HistoryX[i] - x0) / span) * plot.Width, plot.Bottom - (float)((gv - lo) / (hi - lo)) * plot.Height);
        }
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var pen = p.Pen(p.P.Warn, 2.2f * d);
        if (p.P.Dark) for (int i = 1; i < n; i++) g.DrawLine(p.Pen(HudPalette.Alpha(p.P.Warn, 50), 5 * d), _spark[i - 1], _spark[i]);
        for (int i = 1; i < n; i++) g.DrawLine(pen, _spark[i - 1], _spark[i]);
        g.SmoothingMode = old;
        var last = _spark[n - 1];
        p.Dot(last.X, last.Y, 4.5f * d, p.P.Bg);
        p.Dot(last.X, last.Y, 3.5f * d, p.P.Warn);
        float th = p.LineHeight(tagFont);
        p.Text(first, tagFont, p.P.Muted, new RectangleF(r.X + 4 * d, _spark[0].Y - th / 2, labelW, th), HAlign.Right, VAlign.Center, false);
        string now = PooledText.Number("", Math.Abs(_duel.HistoryGap[n - 1]), "0.0", Inv, " " + Units.S);
        p.Text(now, tagFont, p.P.WarnText, new RectangleF(last.X + 6 * d, last.Y - th / 2, labelW, th), HAlign.Left, VAlign.Center, false);
    }
}
