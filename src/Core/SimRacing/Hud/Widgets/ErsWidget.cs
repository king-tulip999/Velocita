using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class ErsWidget : HudWidget
{
    public const string Battery = "battery", PushToPass = "p2p", Ring = "ring";
    public const double W = 320, H = 210;
    private const double Idle = 2000;
    private const int Segments = 12;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Battery,
            new HudChoice(Battery, "Battery", "Charge, deploy and regen this lap, mode and recent laps"),
            new HudChoice(PushToPass, "Push to pass", "What's left, ready / active and whether it lasts"),
            new HudChoice(Ring, "Ring", "A compact ring with deploy or regen, boost and mode"),
            new HudChoice(Cells, "Battery cells", "Charge as a row of cells that light up, with deploy, regen and mode"),
            new HudChoice(Flow, "Deploy / regen bar", "One bar from the middle: right while deploying, left while charging"),
            new HudChoice(P2PRing, "Push-to-pass ring", "A ring that empties as pushes run out, the count in the middle")),
        TitleRow,
        HudOption.Bool("status", "State", true, "Deploying / charging, or ready / active / empty"),
        HudOption.Bool("tiles", "Figure tiles", true),
        HudOption.Bool("chart", "Charge at each lap start", true),
        HudOption.Bool("boostLeft", "Boost left", true, "The seconds left and the bar of this push"),
        HudOption.Bool("drs", "DRS tag", true),
        HudOption.Bool("verdict", "Lasts to the flag", true, "Whether pushes last to the flag at this rate"),
    };

    private struct Energy
    {
        public double? Battery, Power, Mode, Deploy, Regen, Budget, Count, First, PerUse, LapsLeft, LapsToGo, Manifold, ManifoldMax, Net, BoostLeft;
        public bool? Active, Drs;
        public int Uses, Starts;
        public bool CountsDown;
        public int? Lap;

        public readonly bool Hybrid => Battery is not null || Power is not null;
        public readonly bool P2P => Count is not null || Active is not null;
        public readonly bool Boost => Manifold is not null && ManifoldMax is > ErsLog.BoostSeen;
    }

    private readonly double[] _starts = new double[ErsLog.LapStarts];

    public override bool HasContent(HudView v) => Reports(v.Frame, v.Race.Ers);

    private static bool HybridLive(TelemetryFrame f) =>
        ErsLog.Battery(f) is > 0.002 || f.MguKPower is { } w && double.IsFinite(w) && Math.Abs(w) > 1;

    private static bool Reports(TelemetryFrame f, ErsLog log) =>
        HybridLive(f) || f.DeployMode is not null || log.HasP2P || log.HasDrs || log.HasBoost;

    private Energy Read(HudPainter p, HudView v, out bool sample)
    {
        var f = v.Frame;
        var log = v.Race.Ers;
        sample = (p.IsPreview && !p.ReducedMotion) || !Reports(f, log) && (p.IsPreview || f.Simulated);
        if (sample) return Sample(f.Lap, p.ReducedMotion ? 0 : v.Now);
        bool hybrid = HybridLive(f) || f.DeployMode is not null;
        bool active = log.HasP2P && f.PushToPassActive == true;
        var e = new Energy
        {
            Battery = hybrid ? ErsLog.Battery(f) : null,
            Power = hybrid && f.MguKPower is { } w && double.IsFinite(w) ? w : null,
            Mode = f.DeployMode,
            Deploy = hybrid ? log.DeployThisLap(f) : null,
            Regen = hybrid && f.MguKPower is not null ? log.RegenMJ : null,
            Budget = ErsLog.Budget(f),
            Count = log.HasP2P ? f.PushToPassCount : null,
            First = log.P2PFirst,
            Active = log.HasP2P ? f.PushToPassActive : null,
            Uses = log.Uses,
            PerUse = log.SecondsPerUse,
            LapsLeft = log.P2PLapsLeft(f),
            LapsToGo = log.HasP2P ? v.Race.LapsToGo(f) : null,
            CountsDown = log.P2PCountsDown,
            Drs = log.HasDrs ? f.DrsActive ?? false : null,
            Manifold = log.Manifold,
            ManifoldMax = log.ManifoldMax,
            Net = log.NetPerLap,
            Starts = log.StartCount,
            Lap = f.Lap,
            BoostLeft = active && log.SecondsPerUse is { } per && log.Uses > 1 ? Math.Max(0, per - log.ActiveFor(v.Now)) : null,
        };
        for (int i = 0; i < log.StartCount; i++) _starts[i] = log.Start(i);
        return e;
    }

    private Energy Sample(int? lap, double now)
    {
        const double cycle = 8, per = 3;
        long use = (long)Math.Floor(now / cycle);
        double phase = now - use * cycle;
        bool active = phase < per;
        int count = 33 - (int)(use % 6);
        double charge = 0.58 + 0.12 * Math.Sin(now * 0.7);
        ReadOnlySpan<double> starts = stackalloc double[] { 0.48, 0.52, 0.44, 0.41, 0.6, 0.55 };
        starts.CopyTo(_starts);
        return new Energy
        {
            Battery = charge, Power = active ? 42000 + 8000 * Math.Sin(now * 2.1) : -16000 - 8000 * Math.Sin(now * 1.3), Mode = 3, Deploy = 0.1, Regen = 0, Count = count, First = 50, Active = active, Uses = 17, PerUse = per, BoostLeft = active ? per - phase : null,
            LapsLeft = 11, LapsToGo = 25, CountsDown = true, Manifold = 1.42, ManifoldMax = 2, Net = -0.062, Starts = 6, Lap = lap ?? 8,
        };
    }

    public override void Draw(HudPainter p, HudView v)
    {
        string style = v.Options.Choice("style");
        string title = style switch { PushToPass or P2PRing => "Push to pass", Ring => "Energy", _ => "Hybrid" };
        if (DrawWaiting(p, v, title)) return;
        var e = Read(p, v, out _);
        if (!e.Hybrid && !e.P2P && !e.Boost && e.Drs is null && e.Mode is null)
        {
            var area = p.Header(title);
            p.Text("Shows for cars with hybrid, push to pass or boost", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        if (style == PushToPass && !e.P2P) style = e.Hybrid ? Battery : Ring;
        if (style == Battery && !e.Hybrid) style = e.P2P ? PushToPass : Ring;
        if (style == P2PRing && !e.P2P) style = e.Hybrid ? Battery : Ring;
        if (style is Cells or Flow && !e.Hybrid) style = e.P2P ? PushToPass : Ring;
        if (p.Bounds.Height < 110 * p.Density)
        {
            Compact(p, e, style == P2PRing ? PushToPass : style);
            return;
        }
        switch (style)
        {
            case PushToPass: DrawP2P(p, v, e); break;
            case Ring: DrawRing(p, v, e); break;
            case Cells: DrawCells(p, v, e); break;
            case Flow: DrawFlow(p, v, e); break;
            case P2PRing: DrawP2PRing(p, v, e); break;
            default: DrawBattery(p, v, e); break;
        }
    }

    private static void Fit(HudView v, string group, string[] ids, float start, float end, float gap, Span<float> sizes, int always, bool stop)
    {
        var order = v.Options.Arranged(group, ids);
        float at = start;
        bool cut = false;
        for (int k = 0; k < order.Count; k++)
        {
            int i = order[k];
            if (sizes[i] < 0) continue;
            if (i != always && (cut || at + sizes[i] > end + 1))
            {
                sizes[i] = -1;
                cut |= stop;
                continue;
            }
            at += sizes[i] + gap;
        }
    }

    private static void Compact(HudPainter p, in Energy e, string style)
    {
        float d = p.Density;
        p.Panel();
        var r = p.Bounds.Inflated(-10 * d, -4 * d);
        string value, label;
        Color color = p.P.Heading;
        if ((style == PushToPass || e.Battery is null) && e.P2P)
        {
            value = e.Count is { } c ? PooledText.Number("", (long)Math.Round(c)) : RaceFormat.Missing;
            label = e.Active == true ? "Push active" : e.CountsDown ? "Pushes left" : "Pushes used";
            if (e.Active == true) color = p.P.Attack;
        }
        else if (e.Battery is { } b)
        {
            value = Pct(b);
            label = State(p, e)?.Text ?? "Charge";
            color = State(p, e)?.Color ?? p.P.Heading;
        }
        else if (e.Boost)
        {
            value = PooledText.Number("", e.Manifold!.Value, "0.00", Inv);
            label = "bar";
        }
        else
        {
            value = e.Mode is { } m ? ControlLog.Format(m) : e.Drs == true ? "Open" : RaceFormat.Missing;
            label = e.Mode is not null ? "Deploy mode" : "DRS";
        }
        float px = Math.Min(30f, r.Height * 0.62f / d);
        var size = p.DisplaySize(value, px);
        float lw = p.Measure(label, p.SmallBold) + 2, total = size.Width + 8 * d + lw;
        float x = r.X + Math.Max(0, (r.Width - total) / 2);
        p.Display(value, px, ChargeOr(p, e, style), new RectangleF(x, r.Y, size.Width + 2, r.Height), HAlign.Left, VAlign.Center);
        x += size.Width + 8 * d;
        p.Text(label, p.SmallBold, color == p.P.Heading ? p.P.Muted : color, new RectangleF(x, r.Y, Math.Max(0, r.Right - x), r.Height), HAlign.Left, VAlign.Center);
    }

    private static Color ChargeOr(HudPainter p, in Energy e, string style) =>
        e.Battery is { } b && !(style == PushToPass && e.P2P) && b <= 0.25 ? p.P.DangerText : p.P.Heading;

    private static (string Text, Color Color)? State(HudPainter p, in Energy e) => e.Power switch
    {
        > Idle => ("Deploying", p.P.Attack),
        < -Idle => ("Charging", p.P.GoodText),
        not null => ("Holding", p.P.Faint),
        _ => null,
    };

    private static string Pct(double? x) => x is { } b ? PooledText.Number("", (long)Math.Round(b * 100), "%") : RaceFormat.Missing;

    private static string MJ(double? x, string format = "0.0") => x is { } m && double.IsFinite(m) ? PooledText.Number("", m, format, Inv, " MJ") : RaceFormat.Missing;

    private static Color ChargeColor(HudPainter p, double b) => b > 0.5 ? p.P.Good : b > 0.25 ? p.P.Warn : p.P.Danger;

    private static readonly string[] BatteryParts = { "charge", "stats" };
    private static readonly string[] BatteryStatParts = { "tiles", "chart" };
    private static readonly string[] BatteryTileParts = { "used", "charged", "mode" };

    private void DrawBattery(HudPainter p, HudView v, in Energy e)
    {
        float d = p.Density;
        var area = p.Header("Hybrid");
        if (v.Options.Bool("status") && State(p, e) is { } state) CarPanelKit.Status(p, state.Text, state.Color);
        float gap = 8 * d, cellW = 74 * d;
        float tileH = CarPanelKit.StatHeight(p);
        float chartH = p.LineHeight(p.Label) + 6 * d + 24 * d;
        bool hasTiles = v.Options.Bool("tiles") && (e.Deploy is not null || e.Power is not null || e.Mode is not null);
        bool hasChart = v.Options.Bool("chart") && e.Battery is not null && e.Starts > 0;
        p.NeedBelow(area, Math.Max((hasTiles ? tileH : 0) + (hasChart ? gap + chartH : 0), e.Battery is not null ? 150 * d : 0));
        bool strip = p.Terminal && e.Battery is not null;
        if (strip)
        {
            float rowH = p.DisplaySize("0", 20f).Height + 6 * d;
            ChargeStrip(p, new RectangleF(area.X, area.Y, area.Width, rowH), e.Battery!.Value);
            area = RectangleF.FromLTRB(area.X, area.Y + rowH + 6 * d, area.Right, area.Bottom);
        }
        Span<RectangleF> sides = stackalloc RectangleF[2];
        p.Arrange(v, "ers.battery", area, true, 12 * d, BatteryParts, stackalloc float[] { e.Battery is not null && !strip ? cellW : -1, 0 }, sides);
        if (!strip && e.Battery is { } b)
        {
            BatteryIcon(p, new RectangleF(sides[0].X, area.Y, cellW, area.Height), b);
            p.NeedWidth(area.X + cellW + 12 * d + 170 * d);
        }
        var col = sides[1];
        Span<float> stack = stackalloc float[] { hasTiles ? tileH : -1, hasChart ? chartH : -1 };
        Fit(v, "ers.battery.stats", BatteryStatParts, col.Y, col.Bottom, gap, stack, -1, false);
        if (stack[1] >= 0) stack[1] = 0;
        Span<RectangleF> rows = stackalloc RectangleF[2];
        p.Arrange(v, "ers.battery.stats", col, false, gap, BatteryStatParts, stack, rows);
        if (stack[0] >= 0)
        {
            Span<RectangleF> tiles = stackalloc RectangleF[3];
            var row = new RectangleF(col.X, rows[0].Y, col.Width, tileH);
            p.Arrange(v, "ers.battery.tiles", row, true, 6 * d, BatteryTileParts,
                stackalloc float[] { e.Deploy is not null ? 0 : -1, e.Power is not null ? 0 : -1, e.Mode is not null ? 0 : -1 }, tiles);
            if (e.Deploy is not null) CarPanelKit.Stat(p, tiles[0], MJ(e.Deploy), "Used");
            if (e.Power is not null) CarPanelKit.Stat(p, tiles[1], e.Regen is { } rg ? PooledText.Concat("+", MJ(rg)) : RaceFormat.Missing, "Charged", p.P.GoodText);
            if (e.Mode is { } mode) CarPanelKit.Stat(p, tiles[2], ControlLog.Format(mode), "Deploy mode");
        }
        if (stack[1] >= 0) StartChart(p, new RectangleF(col.X, rows[1].Y, col.Width, Math.Max(chartH, rows[1].Height)), e);
    }

    private static void ChargeStrip(HudPainter p, RectangleF r, double charge)
    {
        float d = p.Density;
        const float px = 20f;
        string label = p.LabelText("Charge"), pct = Pct(charge);
        float lw = p.Measure(label, p.Label) + 2, pw = p.DisplaySize(pct, px).Width + 2;
        p.Text(label, p.Label, p.P.Muted, new RectangleF(r.X, r.Y, lw, r.Height), HAlign.Left, VAlign.Center, false);
        p.Display(pct, px, charge <= 0.25 ? p.P.DangerText : p.P.Heading, new RectangleF(r.Right - pw, r.Y, pw, r.Height), HAlign.Right, VAlign.Center);
        var bar = RectangleF.FromLTRB(r.X + lw + 10 * d, r.Y + r.Height / 2 - 7 * d, r.Right - pw - 10 * d, r.Y + r.Height / 2 + 7 * d);
        if (bar.Width < 30 * d) return;
        const int cells = 16;
        float cg = 2 * d, cw = (bar.Width - cg * (cells - 1)) / cells;
        int lit = (int)Math.Round(Math.Clamp(charge, 0, 1) * cells);
        var color = ChargeColor(p, charge);
        for (int i = 0; i < cells; i++)
            p.Fill(new RectangleF(bar.X + i * (cw + cg), bar.Y, cw, bar.Height), i < lit ? color : HudPalette.Alpha(p.P.Text, 30), 0);
    }

    private static void BatteryIcon(HudPainter p, RectangleF r, double charge)
    {
        float d = p.Density;
        const float px = 26f;
        float pctH = p.DisplaySize("0", px).Height, lh = p.LineHeight(p.Label);
        float capH = 5 * d, bodyW = 46 * d;
        float bodyH = Math.Min(112 * d, r.Height - capH - 6 * d - pctH - 4 * d - lh);
        if (bodyH < 30 * d)
        {
            p.Display(Pct(charge), px, p.P.Heading, r, HAlign.Center, VAlign.Center);
            return;
        }
        float bx = r.X + (r.Width - bodyW) / 2;
        float block = capH + bodyH + 6 * d + pctH + 4 * d + lh;
        float y = r.Y + Math.Max(0, (r.Height - block) / 2);
        var edge = HudPalette.Alpha(p.P.Text, 50);
        p.Fill(new RectangleF(bx + bodyW / 2 - 8 * d, y, 16 * d, capH), edge, p.CornerRadius(3));
        var body = new RectangleF(bx, y + capH, bodyW, bodyH);
        p.Outline(body, edge, 2 * d, p.Look.Corner > 0 ? 7 * d : 0);
        var inside = body.Inflated(-4 * d, -4 * d);
        float h = (float)Math.Clamp(charge, 0, 1) * inside.Height;
        if (h > 0.5f)
        {
            var level = new RectangleF(inside.X, inside.Bottom - h, inside.Width, h);
            var color = ChargeColor(p, charge);
            float radius = p.Look.Corner > 0 ? 4 * d : 0;
            p.Glow(level, color, radius);
            p.Fill(level, color, radius);
            const int steps = 12;
            float slice = level.Height / steps;
            for (int i = 0; i < steps - 1; i++)
                p.Fill(new RectangleF(level.X, level.Bottom - (i + 1) * slice, level.Width, slice + 0.5f), HudPalette.Alpha(Color.Black, 6), i == 0 ? radius : 0);
        }
        float ty = body.Bottom + 6 * d;
        p.Display(Pct(charge), px, charge <= 0.25 ? p.P.DangerText : p.P.Heading, new RectangleF(r.X, ty, r.Width, pctH), HAlign.Center, VAlign.Top);
        p.Text(p.LabelText("Charge"), p.Label, p.P.Muted, new RectangleF(r.X, ty + pctH + 4 * d, r.Width, lh), HAlign.Center, VAlign.Center, false);
    }

    private void StartChart(HudPainter p, RectangleF r, in Energy e)
    {
        float d = p.Density;
        float lh = p.LineHeight(p.Label);
        string title = p.LabelText("Charge at each lap start, this lap in green");
        if (p.Measure(title, p.Label) > r.Width) title = p.LabelText("Charge at lap starts, now in green");
        if (p.Measure(title, p.Label) > r.Width) title = p.LabelText("Charge at lap starts");
        p.Text(title, p.Label, p.P.Muted, new RectangleF(r.X, r.Y, r.Width, lh), HAlign.Left, VAlign.Top);
        var bars = RectangleF.FromLTRB(r.X, r.Y + lh + 6 * d, r.Right, p.Terminal ? r.Bottom : Math.Min(r.Bottom, r.Y + lh + 6 * d + 34 * d));
        int n = e.Starts + 1;
        float gap = 3 * d, bw = (bars.Width - gap * (n - 1)) / n;
        for (int i = 0; i < n; i++)
        {
            double value = Math.Clamp(i < e.Starts ? _starts[i] : e.Battery ?? 0, 0, 1);
            if (p.Terminal) value = Math.Ceiling(value * 6) / 6;
            float h = Math.Max(bars.Height * 0.08f, (float)value * bars.Height);
            var bar = new RectangleF(bars.X + i * (bw + gap), bars.Bottom - h, bw, h);
            if (i == n - 1)
            {
                p.Glow(bar, p.P.Good, p.CornerRadius(3));
                p.Fill(bar, p.P.Good, p.CornerRadius(3));
            }
            else p.Fill(bar, HudPalette.Mix(p.P.Muted, p.P.Surface, 0.45), p.CornerRadius(3));
        }
    }

    private static readonly string[] P2PParts = { "count", "stats", "lasting" };
    private static readonly string[] P2PCountParts = { "number", "cells" };
    private static readonly string[] P2PStatParts = { "uses", "peruse", "lapsleft" };

    private static void DrawP2P(HudPainter p, HudView v, in Energy e)
    {
        float d = p.Density;
        bool empty = e.Count is <= 0 && e.CountsDown;
        var area = p.Header("Push to pass");
        if (v.Options.Bool("status"))
        {
            if (e.Active == true) CarPanelKit.Pill(p, "Active", p.P.Attack, p.P.Attack);
            else if (empty) CarPanelKit.Pill(p, "Empty", p.P.Danger, p.P.DangerText);
            else CarPanelKit.Pill(p, "Ready", p.P.Good, p.P.GoodText);
        }
        const float px = 50f;
        bool boost = v.Options.Bool("boostLeft"), showTiles = v.Options.Bool("tiles");
        float heroH = CarPanelKit.HeroHeight(p, px);
        float tileH = CarPanelKit.StatHeight(p), footH = CarPanelKit.VerdictHeight(p), gap = 8 * d, cellsH = boost ? 8 * d : -1;
        float topH = heroH + (boost ? gap + cellsH : 0);
        bool lasting = v.Options.Bool("verdict") && e.LapsToGo is not null && e.CountsDown;
        p.NeedBelow(area, topH + (showTiles ? gap + tileH : 0) + (lasting ? gap + footH : 0));
        Span<float> stack = stackalloc float[] { topH, showTiles ? tileH : -1, lasting ? footH : -1 };
        Fit(v, "ers.p2p", P2PParts, area.Y, area.Bottom, gap, stack, 0, true);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "ers.p2p", area, false, gap, P2PParts, stack, parts);
        var top = new RectangleF(area.X, parts[0].Y, area.Width, topH);
        Span<RectangleF> rows = stackalloc RectangleF[2];
        p.Arrange(v, "ers.p2p.count", top, false, gap, P2PCountParts, stackalloc float[] { heroH, cellsH }, rows);
        string count = e.Count is { } c ? PooledText.Number("", (long)Math.Round(c)) : RaceFormat.Missing;
        var hero = new RectangleF(area.X, rows[0].Y, area.Width, heroH);
        CarPanelKit.Hero(p, hero, count, "", e.CountsDown ? "Pushes left" : "Pushes used", empty ? p.P.DangerText : p.P.Heading, px, HAlign.Left);
        const float side = 30f;
        float sideH = CarPanelKit.HeroHeight(p, side);
        var right = new RectangleF(area.X + area.Width * 0.45f, hero.Bottom - sideH, area.Width * 0.55f, sideH);
        bool active = e.Active == true;
        if (boost)
        {
            string left = active && e.BoostLeft is { } bl ? PooledText.Number("", bl, "0.0", Inv) : RaceFormat.Missing;
            CarPanelKit.Hero(p, right, left, active && e.BoostLeft is not null ? Units.S : "", active ? "Boost left" : "Not in use",
                HudPalette.Mix(p.P.Heading, p.P.Muted, 0.35), side, HAlign.Right);
        }
        if (e.Drs is { } drs && v.Options.Bool("drs"))
        {
            string text = drs ? "DRS open" : "DRS";
            float w = p.Measure(text, p.SmallBold) + 14 * d, ph = 20 * d;
            p.Pill(new RectangleF(area.X + area.Width * 0.42f - w / 2, hero.Y + (p.DisplaySize("0", px).Height - ph) / 2, w, ph), text, drs ? p.P.Attack : p.Solid(p.Raised(0.12)), p.SmallBold, drs ? null : p.P.Muted);
        }
        if (boost)
        {
            var cellsBox = new RectangleF(area.X, rows[1].Y, area.Width, cellsH);
            float cg = 3 * d, cw = (cellsBox.Width - cg * (Segments - 1)) / Segments;
            int lit = !active ? 0 : e.BoostLeft is { } bleft && e.PerUse is > 0 and var per ? (int)Math.Ceiling(Math.Clamp(bleft / per, 0, 1) * Segments) : Segments;
            for (int i = 0; i < Segments; i++)
            {
                var cell = new RectangleF(cellsBox.X + i * (cw + cg), cellsBox.Y, cw, cellsBox.Height);
                if (i < lit)
                {
                    p.Glow(cell, p.P.Attack, p.CornerRadius(2));
                    p.Fill(cell, p.P.Attack, p.CornerRadius(2));
                }
                else p.Fill(cell, HudPalette.Alpha(p.P.Text, 22), p.CornerRadius(2));
            }
        }
        if (stack[1] >= 0)
        {
            Span<RectangleF> tiles = stackalloc RectangleF[3];
            p.Arrange(v, "ers.p2p.stats", new RectangleF(area.X, parts[1].Y, area.Width, tileH), true, 6 * d, P2PStatParts, stackalloc float[] { 0, 0, 0 }, tiles);
            CarPanelKit.Stat(p, tiles[0], PooledText.Number("", e.Uses), "Used");
            CarPanelKit.Stat(p, tiles[1], e.PerUse is { } s ? PooledText.Number("", s, "0", Inv, " " + Units.S) : RaceFormat.Missing, "Per push");
            string lasts = e.LapsLeft is { } l && double.IsFinite(l) ? RaceFormat.About(PooledText.Number("", l, "0", Inv, " laps")) : RaceFormat.Missing;
            CarPanelKit.Stat(p, tiles[2], lasts, "Lasts", e.LapsLeft is { } ll && e.LapsToGo is { } go && ll < go ? p.P.WarnText : p.P.Heading);
        }
        if (stack[2] < 0) return;
        var foot = new RectangleF(area.X, parts[2].Y, area.Width, footH);
        string toGo = PooledText.Number("", e.LapsToGo!.Value, "0", Inv, " laps to go");
        if (e.LapsLeft is { } at)
        {
            bool short_ = double.IsFinite(at) && at < e.LapsToGo!.Value;
            if (short_) CarPanelKit.Verdict(p, foot, "Runs out before the flag at this rate", toGo, p.P.Warn, p.P.WarnText);
            else CarPanelKit.Verdict(p, foot, "Enough to use every lap", toGo, p.P.Good, p.P.GoodText);
        }
        else CarPanelKit.Verdict(p, foot, "Use rate after a lap", toGo, p.P.LineStrong, p.P.Muted);
    }

    private static readonly string[] RingBodyParts = { "ring", "tiles" };
    private static readonly string[] RingTileParts = { "boost", "mode", "p2p", "change" };

    private void DrawRing(HudPainter p, HudView v, in Energy e)
    {
        float d = p.Density;
        var area = p.Header("Energy", e.Lap is { } lap ? PooledText.Number("Lap ", lap) : null);
        float gap = 6 * d, ring = 150 * d;
        float tileH = CarPanelKit.StatHeight(p);
        double? change = e.Battery is { } now && e.Starts > 0 ? now - _starts[e.Starts - 1] : null;
        int tiles = !v.Options.Bool("tiles") ? 0 : (e.Boost ? 1 : 0) + (e.Mode is not null ? 1 : 0) + (e.P2P ? 1 : 0) + (change is not null ? 1 : 0);
        p.NeedBelow(area, Math.Max(Math.Min(tiles, 3) * (tileH + gap) - gap, 130 * d));
        ring = Math.Min(ring, area.Height);
        bool side = tiles > 0 && area.Width - ring - 10 * d >= 110 * d;
        Span<RectangleF> halves = stackalloc RectangleF[2];
        p.Arrange(v, "ers.ring.body", area, true, 10 * d, RingBodyParts, stackalloc float[] { side ? Math.Max(ring, float.Epsilon) : 0, side ? 0 : -1 }, halves);
        var box = side ? new RectangleF(halves[0].X, area.Y + (area.Height - ring) / 2, ring, ring) : new RectangleF(area.X + (area.Width - ring) / 2, area.Y, ring, ring);
        RingFace(p, box, e, v.Options.Bool("status"));
        if (!side) return;
        var col = halves[1];
        int fit = Math.Max(0, (int)((col.Height + gap) / (tileH + gap)));
        float th = fit > 0 ? Math.Min(tileH * 1.15f, (col.Height - gap * (Math.Min(fit, tiles) - 1)) / Math.Min(fit, tiles)) : 0;
        Span<float> sizes = stackalloc float[] { e.Boost ? th : -1, e.Mode is not null ? th : -1, e.P2P ? th : -1, change is not null ? th : -1 };
        var order = v.Options.Arranged("ers.ring.tiles", RingTileParts);
        for (int k = 0; k < order.Count; k++)
            if (sizes[order[k]] >= 0 && fit-- <= 0) sizes[order[k]] = -1;
        Span<RectangleF> cells = stackalloc RectangleF[4];
        float used = 0;
        int shown = 0;
        foreach (float s in sizes) if (s >= 0) { used += s; shown++; }
        var stackBox = new RectangleF(col.X, col.Y + Math.Max(0, (col.Height - used - gap * Math.Max(0, shown - 1)) / 2), col.Width, used + gap * Math.Max(0, shown - 1));
        p.Arrange(v, "ers.ring.tiles", stackBox, false, gap, RingTileParts, sizes, cells);
        if (sizes[0] >= 0)
        {
            var r = cells[0];
            CarPanelKit.Stat(p, r, PooledText.Number("", e.Manifold!.Value, "0.00", Inv, " bar"), "Manifold pressure");
            p.Bar(new RectangleF(r.X + 8 * d, r.Bottom - 6 * d, r.Width - 16 * d, 3 * d), e.Manifold.Value / e.ManifoldMax!.Value, p.P.Warn);
        }
        if (sizes[1] >= 0 && e.Mode is { } mode) CarPanelKit.Stat(p, cells[1], ControlLog.Format(mode), "Deploy mode");
        if (sizes[2] >= 0)
        {
            string count = e.Count is { } c ? PooledText.Number("", (long)Math.Round(c)) : RaceFormat.Missing;
            string label = e.Active == true ? "Push to pass active" : e.CountsDown ? "Push to pass left" : "Push to pass used";
            CarPanelKit.Stat(p, cells[2], count, label, e.Active == true ? p.P.Attack : null);
        }
        if (sizes[3] >= 0 && change is { } ch)
        {
            string text = PooledText.Number(ch >= 0 ? "+" : "−", (long)Math.Round(Math.Abs(ch) * 100), "%");
            CarPanelKit.Stat(p, cells[3], text, "Change this lap", ch >= 0 ? p.P.GoodText : p.P.WarnText);
        }
    }

    private static void RingFace(HudPainter p, RectangleF box, in Energy e, bool status)
    {
        float d = p.Density;
        float size = Math.Min(box.Width, box.Height), thick = Math.Max(5 * d, size * 0.08f);
        if (size < 24 * d) return;
        var r = new RectangleF(box.X + (box.Width - size) / 2 + thick, box.Y + (box.Height - size) / 2 + thick, size - thick * 2, size - thick * 2);
        p.G.DrawArc(p.Pen(HudPalette.Alpha(p.P.Text, 22), thick), r, 135, 270);
        string big;
        double fill;
        Color color;
        if (e.Battery is { } b)
        {
            fill = b;
            color = ChargeColor(p, b);
            big = Pct(b);
        }
        else if (e.Boost)
        {
            fill = Math.Clamp(e.Manifold!.Value / e.ManifoldMax!.Value, 0, 1);
            color = p.P.Warn;
            big = PooledText.Number("", e.Manifold.Value, "0.00", Inv);
        }
        else
        {
            fill = e.Count is { } n && e.First is > 0 and var first ? Math.Clamp(n / first, 0, 1) : 0;
            color = p.P.Attack;
            big = e.Count is { } c ? PooledText.Number("", (long)Math.Round(c)) : RaceFormat.Missing;
        }
        float sweep = (float)(270 * Math.Clamp(fill, 0, 1));
        if (sweep > 0.5f)
        {
            if (p.P.Dark && !p.ReducedGlow)
            {
                p.G.DrawArc(p.Pen(HudPalette.Alpha(color, 30), thick + 6 * d), r, 135, sweep);
                p.G.DrawArc(p.Pen(HudPalette.Alpha(color, 50), thick + 3 * d), r, 135, sweep);
            }
            p.G.DrawArc(p.Pen(color, thick), r, 135, sweep);
        }
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, rad = r.Width / 2;
        float t0 = rad - thick * 0.5f - 7 * d, t1 = t0 - 4 * d;
        var tick = HudPalette.Alpha(p.P.Text, 75);
        for (int i = 0; i <= 10; i++)
        {
            double a = (135 + 27.0 * i) * Math.PI / 180;
            float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
            p.G.DrawLine(p.Pen(tick, 1.5f * d), cx + ca * t1, cy + sa * t1, cx + ca * t0, cy + sa * t0);
        }
        float px = Math.Min(34f, size * 0.23f / d);
        var bs = p.DisplaySize(big, px);
        var state = status ? State(p, e) : null;
        var word = p.Font(12f, true);
        float th = state is not null && size >= 90 * d ? p.LineHeight(word) + 2 * d : 0;
        float top = cy - (bs.Height + th) / 2;
        p.Display(big, px, p.P.Heading, new RectangleF(r.X, top, r.Width, bs.Height), HAlign.Center, VAlign.Top);
        if (th <= 0 || state is not { } s) return;
        float ww = p.Measure(s.Text, word) + 2, dotR = 3.5f * d, total = dotR * 2 + 5 * d + ww;
        float x = cx - total / 2, wy = top + bs.Height + 4 * d;
        CarPanelKit.Dot(p, x + dotR, wy + p.LineHeight(word) / 2, dotR, s.Color);
        p.Text(s.Text, word, s.Color, new RectangleF(x + dotR * 2 + 5 * d, wy, ww, p.LineHeight(word)), HAlign.Left, VAlign.Center, false);
    }
}

internal static class CarPanelKit
{
    public static float StatHeight(HudPainter p, Font? font = null) => p.LineHeight(font ?? p.Font(18f, true)) + p.LineHeight(p.Label) + 10 * p.Density;

    public static void Stat(HudPainter p, RectangleF r, string value, string label, Color? color = null, Font? font = null, bool labelFirst = false, HAlign align = HAlign.Left)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        float d = p.Density;
        p.Tile(r);
        var f = font ?? p.Font(18f, true);
        float lh = p.LineHeight(p.Label);
        if (p.LineHeight(f) + lh > r.Height - 2 * d) f = p.Bold;
        float vh = p.LineHeight(f);
        var inner = r.Inflated(-8 * d, 0);
        var ink = color ?? p.P.Heading;
        if (vh + lh > r.Height + 1)
        {
            p.Number(value, f, ink, inner, align, VAlign.Center);
            return;
        }
        float top = r.Y + (r.Height - vh - lh) / 2;
        float vy = labelFirst ? top + lh : top, ly = labelFirst ? top : top + vh;
        p.Number(value, f, ink, new RectangleF(inner.X, vy, inner.Width, vh), align, VAlign.Center);
        p.Text(p.LabelText(label), p.Label, p.P.Muted, new RectangleF(inner.X, ly, inner.Width, lh), align, VAlign.Center);
    }

    public static float VerdictHeight(HudPainter p) => p.LineHeight(p.Bold) + 10 * p.Density;

    public static void Verdict(HudPainter p, RectangleF r, string text, string right, Color tone, Color ink)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        float d = p.Density;
        p.Soft(r, tone, 110);
        var inner = r.Inflated(-10 * d, 0);
        float rw = right.Length > 0 ? p.Measure(right, p.Bold) + 2 : 0;
        if (rw > inner.Width * 0.5f) rw = 0;
        if (rw > 0) p.Text(right, p.Bold, ink, new RectangleF(inner.Right - rw, inner.Y, rw, inner.Height), HAlign.Right, VAlign.Center, false);
        p.Text(text, p.SmallBold, ink, new RectangleF(inner.X, inner.Y, Math.Max(0, inner.Width - rw - 8 * d), inner.Height), HAlign.Left, VAlign.Center);
    }

    public static void Dot(HudPainter p, float cx, float cy, float r, Color c)
    {
        if (p.P.Dark && !p.ReducedGlow) p.Dot(cx, cy, r + 2.5f * p.Density, HudPalette.Alpha(c, 55));
        p.Dot(cx, cy, r, c);
    }

    public static void Status(HudPainter p, string text, Color color)
    {
        if (!p.TitleRowShown) return;
        float d = p.Density, h = p.PillHeight;
        float tw = p.Measure(text, p.Small) + 2;
        float x = p.Bounds.Width - 8 * d - tw;
        if (x < p.Bounds.Width * 0.45f) return;
        p.Text(text, p.Small, color, new RectangleF(x, 0, tw, h), HAlign.Left, VAlign.Center, false);
        Dot(p, x - 7 * d, h / 2, 3.5f * d, color);
    }

    public static float Pill(HudPainter p, string text, Color tone, Color ink)
    {
        if (!p.TitleRowShown) return 0;
        float d = p.Density, h = Math.Max(14 * d, p.PillHeight - 12 * d);
        string caps = p.LabelText(text);
        float w = p.Measure(caps, p.Label) + 14 * d;
        var r = new RectangleF(p.Bounds.Width - 8 * d - w, (p.PillHeight - h) / 2, w, h);
        if (r.X < p.Bounds.Width * 0.4f) return 0;
        p.Fill(r, HudPalette.Alpha(tone, p.P.Dark ? 52 : 40), p.Look.Corner > 0 ? h / 2 : 0);
        p.Text(caps, p.Label, ink, r, HAlign.Center, VAlign.Center, false);
        return w;
    }

    public static float HeroHeight(HudPainter p, float px, bool label = true) =>
        p.DisplaySize("0", px).Height + (label ? 6 * p.Density + p.LineHeight(p.Label) : 0);

    public static void Hero(HudPainter p, RectangleF r, string number, string unit, string label, Color color, float px, HAlign align)
    {
        float d = p.Density;
        float nh = p.DisplaySize("0", px).Height;
        float nw = number.Length > 0 ? p.DisplaySize(number, px).Width : 0;
        var uf = p.Font(Math.Clamp(px * 0.4f, 11f, 22f), false);
        float uw = unit.Length > 0 ? p.Measure(unit, uf) + 3 * d : 0;
        float total = nw + uw;
        float x = align switch { HAlign.Right => r.Right - total, HAlign.Center => r.X + (r.Width - total) / 2, _ => r.X };
        p.Display(number, px, color, new RectangleF(x, r.Y, nw + 2, nh), HAlign.Left, number == RaceFormat.Missing ? VAlign.Center : VAlign.Bottom);
        if (uw > 0)
            p.Text(unit, uf, HudPalette.Mix(color, p.P.Muted, 0.45), new RectangleF(x + nw + 3 * d, r.Y + nh - p.Ascent(uf), uw, p.LineHeight(uf)), HAlign.Left, VAlign.Top, false);
        if (label.Length > 0)
            p.Text(p.LabelText(label), p.Label, p.P.Muted, new RectangleF(r.X, r.Y + nh + 6 * d, r.Width, p.LineHeight(p.Label)), align, VAlign.Center);
    }
}
