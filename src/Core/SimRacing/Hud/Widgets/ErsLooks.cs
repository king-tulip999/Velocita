using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class ErsWidget
{
    public const string Cells = "cells", Flow = "flow", P2PRing = "p2pring";
    private const string Kw = "KW";
    private const int CellCount = 10;
    private static readonly string[] CellParts = { "charge", "cells", "tiles" };
    private static readonly string[] FlowParts = { "power", "bar", "tiles" };
    private static readonly string[] P2PRingParts = { "ring", "stats" };
    private static readonly string[] P2PRingStatParts = { "uses", "lapsleft" };
    private double _peak;

    private static void EnergyTiles(HudPainter p, HudView v, string group, RectangleF row, in Energy e)
    {
        float d = p.Density;
        Span<RectangleF> tiles = stackalloc RectangleF[3];
        p.Arrange(v, group, row, true, 6 * d, BatteryTileParts,
            stackalloc float[] { e.Deploy is not null ? 0 : -1, e.Power is not null ? 0 : -1, e.Mode is not null ? 0 : -1 }, tiles);
        if (e.Deploy is not null) CarPanelKit.Stat(p, tiles[0], MJ(e.Deploy), "Used");
        if (e.Power is not null) CarPanelKit.Stat(p, tiles[1], e.Regen is { } rg ? PooledText.Concat("+", MJ(rg)) : RaceFormat.Missing, "Charged", p.P.GoodText);
        if (e.Mode is { } mode) CarPanelKit.Stat(p, tiles[2], ControlLog.Format(mode), "Deploy mode");
    }

    private static bool HasTiles(HudView v, in Energy e) =>
        v.Options.Bool("tiles") && (e.Deploy is not null || e.Power is not null || e.Mode is not null);

    private static void DrawCells(HudPainter p, HudView v, in Energy e)
    {
        float d = p.Density;
        var area = p.Header("Hybrid");
        if (v.Options.Bool("status") && State(p, e) is { } state) CarPanelKit.Status(p, state.Text, state.Color);
        const float px = 34f;
        float gap = 8 * d, heroH = CarPanelKit.HeroHeight(p, px, false), cellsH = 40 * d, tileH = CarPanelKit.StatHeight(p);
        bool tiles = HasTiles(v, e);
        p.NeedBelow(area, heroH + gap + cellsH + (tiles ? gap + tileH : 0));
        p.NeedWidth(240 * d);
        Span<float> stack = stackalloc float[] { heroH, cellsH, tiles ? tileH : -1 };
        Fit(v, "ers.cells", CellParts, area.Y, area.Bottom, gap, stack, 1, false);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "ers.cells", area, false, gap, CellParts, stack, parts);
        double charge = Math.Clamp(e.Battery ?? 0, 0, 1);
        if (stack[0] >= 0)
        {
            var hero = new RectangleF(area.X, parts[0].Y, area.Width, heroH);
            string pct = Pct(e.Battery);
            var size = p.DisplaySize(pct, px);
            p.Display(pct, px, e.Battery is <= 0.25 ? p.P.DangerText : p.P.Heading, new RectangleF(hero.X, hero.Y, size.Width + 2, heroH), HAlign.Left, VAlign.Center);
            string label = p.LabelText("Charge");
            p.Text(label, p.Label, p.P.Muted, new RectangleF(hero.X + size.Width + 8 * d, hero.Y, Math.Max(0, hero.Width - size.Width - 8 * d), heroH), HAlign.Left, VAlign.Center);
        }
        CellRow(p, new RectangleF(area.X, parts[1].Y, area.Width, cellsH), charge);
        if (stack[2] >= 0) EnergyTiles(p, v, "ers.cells.tiles", new RectangleF(area.X, parts[2].Y, area.Width, tileH), e);
    }

    private static void CellRow(HudPainter p, RectangleF r, double charge)
    {
        float d = p.Density, nub = 6 * d, cg = 4 * d;
        var body = new RectangleF(r.X, r.Y, r.Width - nub - 2 * d, r.Height);
        var edge = HudPalette.Alpha(p.P.Text, 60);
        p.Outline(body, edge, 2 * d, p.CornerRadius(6));
        p.Fill(new RectangleF(body.Right + 2 * d, r.Y + r.Height * 0.3f, nub, r.Height * 0.4f), edge, p.CornerRadius(2));
        var inside = body.Inflated(-5 * d, -5 * d);
        float cw = (inside.Width - cg * (CellCount - 1)) / CellCount;
        if (cw < 3 * d) return;
        var color = ChargeColor(p, charge);
        double lit = charge * CellCount;
        for (int i = 0; i < CellCount; i++)
        {
            var cell = new RectangleF(inside.X + i * (cw + cg), inside.Y, cw, inside.Height);
            p.Fill(cell, HudPalette.Alpha(p.P.Text, 22), p.CornerRadius(3));
            double part = Math.Clamp(lit - i, 0, 1);
            if (part <= 0.02) continue;
            var fill = new RectangleF(cell.X, cell.Y, (float)(cell.Width * part), cell.Height);
            if (part >= 0.98) p.Glow(fill, color, p.CornerRadius(3));
            p.Fill(fill, color, p.CornerRadius(3));
        }
    }

    private void DrawFlow(HudPainter p, HudView v, in Energy e)
    {
        float d = p.Density;
        var area = p.Header("Hybrid");
        if (v.Options.Bool("status") && State(p, e) is { } state) CarPanelKit.Status(p, state.Text, state.Color);
        const float px = 30f;
        float gap = 8 * d, heroH = CarPanelKit.HeroHeight(p, px), barH = 22 * d + 6 * d + p.LineHeight(p.Label), tileH = CarPanelKit.StatHeight(p);
        bool tiles = HasTiles(v, e);
        p.NeedBelow(area, heroH + gap + barH + (tiles ? gap + tileH : 0));
        p.NeedWidth(240 * d);
        if (e.Power is { } w && double.IsFinite(w)) _peak = Math.Max(_peak, Math.Abs(w));
        Span<float> stack = stackalloc float[] { heroH, barH, tiles ? tileH : -1 };
        Fit(v, "ers.flow", FlowParts, area.Y, area.Bottom, gap, stack, 1, false);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "ers.flow", area, false, gap, FlowParts, stack, parts);
        double watts = e.Power ?? 0;
        bool deploying = watts > Idle, charging = watts < -Idle;
        var tone = deploying ? p.P.Attack : charging ? p.P.Good : p.P.Muted;
        if (stack[0] >= 0)
        {
            var hero = new RectangleF(area.X, parts[0].Y, area.Width, heroH);
            string kw = e.Power is { } pw ? PooledText.Number("", Math.Abs(pw) / 1000, "0", Inv) : RaceFormat.Missing;
            string label = deploying ? "Deploying" : charging ? "Charging" : e.Power is null ? "Power" : "Holding";
            CarPanelKit.Hero(p, hero, kw, e.Power is null ? "" : Kw, label, deploying ? p.P.Attack : charging ? p.P.GoodText : p.P.Heading, px, HAlign.Left);
        }
        FlowBar(p, new RectangleF(area.X, parts[1].Y, area.Width, barH), WidgetMath.PowerShare(watts, _peak), tone, v.Now);
        if (stack[2] >= 0) EnergyTiles(p, v, "ers.flow.tiles", new RectangleF(area.X, parts[2].Y, area.Width, tileH), e);
    }

    private void FlowBar(HudPainter p, RectangleF r, double share, Color tone, double now)
    {
        float d = p.Density, lh = p.LineHeight(p.Label);
        var track = new RectangleF(r.X, r.Y, r.Width, 22 * d);
        p.Fill(track, HudPalette.Alpha(p.P.Text, 22), p.CornerRadius(4));
        float mid = track.X + track.Width / 2;
        float reach = (float)(share * track.Width / 2);
        if (Math.Abs(reach) > 0.5f)
        {
            var fill = reach > 0 ? new RectangleF(mid, track.Y, reach, track.Height) : new RectangleF(mid + reach, track.Y, -reach, track.Height);
            p.Glow(fill, tone, p.CornerRadius(4));
            p.Fill(fill, tone, p.CornerRadius(4));
            if (!p.ReducedMotion) FlowDashes(p, fill, reach > 0, now);
        }
        p.Fill(new RectangleF(mid - d, track.Y - 3 * d, 2 * d, track.Height + 6 * d), p.P.Heading);
        float y = track.Bottom + 6 * d;
        p.Text(p.LabelText("Regen"), p.Label, p.P.GoodText, new RectangleF(r.X, y, r.Width / 3, lh), HAlign.Left, VAlign.Center, false);
        p.Text(p.LabelText("Deploy"), p.Label, p.P.Attack, new RectangleF(r.Right - r.Width / 3, y, r.Width / 3, lh), HAlign.Right, VAlign.Center, false);
        if (_peak > Idle)
            p.Text(PooledText.Number("Most seen ", _peak / 1000, "0", Inv, " " + Kw), p.Small, p.P.Faint, new RectangleF(r.X + r.Width / 3, y, r.Width / 3, lh), HAlign.Center, VAlign.Center);
    }

    private static void FlowDashes(HudPainter p, RectangleF fill, bool outward, double now)
    {
        float d = p.Density, spacing = 14 * d, w = 4 * d;
        if (fill.Width < spacing) return;
        float shift = (float)(now * 30 * d % spacing);
        var color = HudPalette.Alpha(p.P.Heading, 70);
        var g = p.G;
        var state = g.Save();
        g.SetClip(fill);
        for (float x = -spacing; x < fill.Width + spacing; x += spacing)
        {
            float at = outward ? fill.X + x + shift : fill.Right - x - shift - w;
            p.Fill(new RectangleF(at, fill.Y + 3 * d, w, fill.Height - 6 * d), color);
        }
        g.Restore(state);
    }

    private static void DrawP2PRing(HudPainter p, HudView v, in Energy e)
    {
        float d = p.Density;
        bool empty = e.Count is <= 0 && e.CountsDown, active = e.Active == true;
        var area = p.Header("Push to pass");
        if (v.Options.Bool("status"))
        {
            if (active) CarPanelKit.Pill(p, "Active", p.P.Attack, p.P.Attack);
            else if (empty) CarPanelKit.Pill(p, "Empty", p.P.Danger, p.P.DangerText);
            else CarPanelKit.Pill(p, "Ready", p.P.Good, p.P.GoodText);
        }
        float gap = 8 * d, tileH = CarPanelKit.StatHeight(p), statsW = 120 * d;
        bool tiles = v.Options.Bool("tiles");
        p.NeedBelow(area, Math.Max(120 * d, tiles ? tileH * 2 + gap : 0));
        float ring = Math.Min(area.Height, 150 * d);
        bool side = tiles && area.Width - ring - 12 * d >= statsW;
        Span<RectangleF> halves = stackalloc RectangleF[2];
        p.Arrange(v, "ers.p2pring", area, true, 12 * d, P2PRingParts, stackalloc float[] { side ? ring : 0, side ? 0 : -1 }, halves);
        var box = side ? new RectangleF(halves[0].X, area.Y + (area.Height - ring) / 2, ring, ring) : new RectangleF(area.X + (area.Width - ring) / 2, area.Y, ring, ring);
        P2PFace(p, box, e, active, empty);
        if (!side) return;
        var col = halves[1];
        float used = tileH * 2 + gap;
        var stackBox = new RectangleF(col.X, col.Y + Math.Max(0, (col.Height - used) / 2), col.Width, Math.Min(used, col.Height));
        Span<RectangleF> cells = stackalloc RectangleF[2];
        p.Arrange(v, "ers.p2pring.stats", stackBox, false, gap, P2PRingStatParts, stackalloc float[] { tileH, tileH }, cells);
        CarPanelKit.Stat(p, cells[0], PooledText.Number("", e.Uses), "Used");
        string lasts = e.LapsLeft is { } l && double.IsFinite(l) ? RaceFormat.About(PooledText.Number("", l, "0", Inv, " laps")) : RaceFormat.Missing;
        CarPanelKit.Stat(p, cells[1], lasts, "Lasts", e.LapsLeft is { } ll && e.LapsToGo is { } go && ll < go ? p.P.WarnText : p.P.Heading);
    }

    private static void P2PFace(HudPainter p, RectangleF box, in Energy e, bool active, bool empty)
    {
        float d = p.Density;
        float size = Math.Min(box.Width, box.Height), thick = Math.Max(6 * d, size * 0.085f);
        if (size < 40 * d) return;
        var r = new RectangleF(box.X + (box.Width - size) / 2 + thick, box.Y + (box.Height - size) / 2 + thick, size - thick * 2, size - thick * 2);
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Text, 22), thick), r);
        double? share = e.Count is { } n && e.First is > 0 and var first ? Math.Clamp(e.CountsDown ? n / first : 1 - n / first, 0, 1) : null;
        var color = active ? p.P.Attack : empty ? p.P.Danger : p.P.Good;
        float sweep = (float)(360 * (share ?? 0));
        if (sweep > 0.5f)
        {
            if (p.P.Dark && !p.ReducedGlow) p.G.DrawArc(p.Pen(HudPalette.Alpha(color, 45), thick + 5 * d), r, -90, sweep);
            p.G.DrawArc(p.Pen(color, thick), r, -90, sweep);
        }
        if (active && e.BoostLeft is { } left && e.PerUse is > 0 and var per)
        {
            float inset = thick + 5 * d;
            var inner = r.Inflated(-inset, -inset);
            float boost = (float)(360 * Math.Clamp(left / per, 0, 1));
            if (inner.Width > 10 * d && boost > 0.5f) p.G.DrawArc(p.Pen(HudPalette.Alpha(p.P.Attack, 160), 3 * d), inner, -90, boost);
        }
        string count = e.Count is { } c ? PooledText.Number("", (long)Math.Round(c)) : RaceFormat.Missing;
        float px = Math.Min(40f, size * 0.26f / d);
        var bs = p.DisplaySize(count, px);
        var word = p.Font(11f, true);
        string label = p.LabelText(active ? "Active" : e.CountsDown ? "Left" : "Used");
        float wh = p.LineHeight(word), top = r.Y + (r.Height - bs.Height - wh) / 2;
        p.Display(count, px, empty ? p.P.DangerText : p.P.Heading, new RectangleF(r.X, top, r.Width, bs.Height), HAlign.Center, VAlign.Top);
        p.Text(label, word, active ? p.P.Attack : p.P.Muted, new RectangleF(r.X, top + bs.Height, r.Width, wh), HAlign.Center, VAlign.Center, false);
    }
}
