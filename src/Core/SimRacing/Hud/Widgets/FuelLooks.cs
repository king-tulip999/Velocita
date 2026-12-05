using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class FuelWidget
{
    private const int MostBlocks = 60;
    private readonly GraphicsPath _shape = new();
    private (string Kind, RectangleF Box) _shapeKey = ("", RectangleF.Empty);

    public override void Dispose()
    {
        _shape.Dispose();
        base.Dispose();
    }

    private static FuelSaveTarget? SaveTarget(HudView v, FuelPlan? plan, double level) =>
        FuelSave.Target(plan, level, v.Race.Tank, RowRate("min", v, plan).Rate);

    private static (string Label, string Value, Color Color) TargetFigure(HudPainter p, HudView v, string id, double level, FuelPlan? plan)
    {
        var u = v.FuelUnits;
        var t = SaveTarget(v, plan, level);
        if (id == "target")
            return ("Target a lap", t is { } a ? RaceFormat.Fuel(a.Target, u) : RaceFormat.Missing, t is { } b ? b.Spare || b.Proven ? p.P.GoodText : p.P.WarnText : p.P.Heading);
        double? now = RowRate("curr", v, plan).Rate;
        if (t is not { } target || now is not { } rate) return ("This lap vs target", RaceFormat.Missing, p.P.Heading);
        double over = rate - target.Target;
        string value = PooledText.Concat(RaceFormat.Signed(RaceFormat.FuelValue(over, u), "0.00", Inv), " ", RaceFormat.FuelUnit(u));
        return ("This lap vs target", value, over <= 0 ? p.P.GoodText : over < 0.05 * target.Target ? p.P.WarnText : p.P.DangerText);
    }

    private static double? LowFuel(HudView v, FuelPlan? plan, double lowLaps)
    {
        double? perLap = plan?.PerLap ?? v.Race.FuelPerLap;
        return perLap is > 0 and var pl && lowLaps > 0 ? pl * lowLaps : null;
    }

    private void ShapePart(HudPainter p, HudView v, RectangleF box, double level, FuelPlan? plan, double lowLaps)
    {
        var u = v.FuelUnits;
        float k = p.Density;
        double? tank = v.Race.Tank is > 0 and var t ? t : null;
        var area = SectionHead(p, box, "Tank", tank is { } full ? PooledText.Number("", level / full * 100, "0", Inv, "% full") : null);
        float shapeH = area.Height, shapeW = Math.Min(shapeH * 0.82f, 96 * k);
        var shapeBox = new RectangleF(area.X + 6 * k, area.Y, shapeW, shapeH);
        DrawTank(p, v, shapeBox, level, tank, plan?.ToFinish is > 0 and var need ? need : null, LowFuel(v, plan, lowLaps));
        var col = RectangleF.FromLTRB(shapeBox.Right + 18 * k, area.Y, area.Right, area.Bottom);
        if (col.Width < 60 * k) return;
        double? perLap = plan?.PerLap ?? v.Race.FuelPerLap;
        double? lapsOfFuel = plan?.LapsOfFuel ?? (perLap is > 0 and var pl ? level / pl : null);
        float rowH = col.Height / 3;
        var font = p.Font(16f, true);
        ShapeLine(p, new RectangleF(col.X, col.Y, col.Width, rowH), "In the tank", Fuel1(level, u, "0.00"), p.P.Heading, font);
        ShapeLine(p, new RectangleF(col.X, col.Y + rowH, col.Width, rowH), "Laps of fuel", lapsOfFuel is { } lf ? PooledText.Number("", lf, "0.0", Inv) : RaceFormat.Missing, p.P.Heading, font);
        bool short_ = plan?.ToFinish is { } tf && tf > level;
        ShapeLine(p, new RectangleF(col.X, col.Y + rowH * 2, col.Width, rowH), "Needed to the flag", plan?.ToFinish is { } nf ? Fuel1(nf, u) : RaceFormat.Missing,
            plan?.ToFinish is null ? p.P.Heading : short_ ? p.P.WarnText : p.P.GoodText, font);
    }

    private static void ShapeLine(HudPainter p, RectangleF r, string label, string value, Color color, Font font)
    {
        float lh = p.LineHeight(p.Label) + 1, vh = p.LineHeight(font);
        float y = r.Y + Math.Max(0, (r.Height - lh - vh) / 2);
        p.Text(p.LabelText(label), p.Label, p.LabelColor, new RectangleF(r.X, y, r.Width, lh), HAlign.Left, VAlign.Top);
        p.Number(value, p.Measure(value, font) <= r.Width ? font : p.Bold, color, new RectangleF(r.X, y + lh, r.Width, vh), HAlign.Left, VAlign.Center);
    }

    private void DrawTank(HudPainter p, HudView v, RectangleF r, double level, double? tank, double? need, double? low)
    {
        float k = p.Density;
        string kind = v.Options.Choice("tankShape");
        var body = BuildShape(kind, r, k);
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var edge = HudPalette.Alpha(p.P.Text, 110);
        g.FillPath(p.Brush(HudPalette.Alpha(p.P.LineStrong, 90)), _shape);
        double frac = tank is { } t ? Math.Clamp(level / t, 0, 1) : 0;
        bool ok = need is not { } n || level >= n;
        double? rate = v.Race.Fuel?.PerLap ?? v.Race.FuelPerLap;
        var fillColor = BarFill(p, v, rate is > 0 and var r1 ? level / r1 : null, low is { } lw && level < lw ? p.P.Danger : ok ? p.P.Good : p.P.Warn);
        var state = g.Save();
        g.SetClip(_shape, CombineMode.Intersect);
        float h = (float)frac * body.Height;
        if (h > 0.5f)
        {
            var lit = new RectangleF(body.X - 2, body.Bottom - h, body.Width + 4, h + 2);
            p.Glow(lit, fillColor);
            p.LitFill(lit, fillColor);
            p.Line(lit.X, lit.Y, lit.Right, lit.Y, HudPalette.Alpha(p.P.Heading, 120), 1.5f * k);
        }
        if (low is { } lowLitres && tank is { } t2)
        {
            float ly = body.Bottom - (float)Math.Clamp(lowLitres / t2, 0, 1) * body.Height;
            for (float x = body.X; x < body.Right; x += 6 * k) p.Line(x, ly, Math.Min(body.Right, x + 3 * k), ly, p.P.Danger, 1.5f * k);
        }
        g.Restore(state);
        g.DrawPath(p.Pen(edge, 2 * k), _shape);
        ShapeExtras(p, kind, r, body, edge);
        g.SmoothingMode = old;
        if (need is { } want && tank is { } t3)
        {
            float ny = body.Bottom - (float)Math.Clamp(want / t3, 0, 1) * body.Height;
            var marker = new RectangleF(body.X - 5 * k, ny - 1 * k, body.Width + 10 * k, 2 * k);
            p.Glow(marker, p.P.Heading, 1);
            p.Fill(marker, p.P.Heading, 1);
        }
    }

    private RectangleF BuildShape(string kind, RectangleF r, float k)
    {
        RectangleF body = kind switch
        {
            "can" => RectangleF.FromLTRB(r.X, r.Y + r.Height * 0.14f, r.Right, r.Bottom),
            "battery" => RectangleF.FromLTRB(r.X, r.Y + r.Height * 0.08f, r.Right, r.Bottom),
            "drop" => r,
            _ => RectangleF.FromLTRB(r.X, r.Y + r.Height * 0.09f, r.Right, r.Bottom),
        };
        if (_shapeKey.Kind == kind && _shapeKey.Box == r) return body;
        _shapeKey = (kind, r);
        _shape.Reset();
        float x0 = body.X, y0 = body.Y, x1 = body.Right, y1 = body.Bottom, w = body.Width;
        switch (kind)
        {
            case "can":
                float cut = w * 0.3f;
                _shape.StartFigure();
                _shape.AddLine(x0 + cut, y0, x1 - 4 * k, y0);
                _shape.AddLine(x1, y0 + 4 * k, x1, y1 - 4 * k);
                _shape.AddLine(x1 - 4 * k, y1, x0 + 4 * k, y1);
                _shape.AddLine(x0, y1 - 4 * k, x0, y0 + cut);
                _shape.CloseFigure();
                break;
            case "drop":
                float cx = x0 + w / 2, rad = Math.Min(w / 2, body.Height * 0.36f), cy = y1 - rad;
                _shape.StartFigure();
                _shape.AddBezier(cx, y0, cx + rad * 0.25f, y0 + (cy - y0) * 0.35f, cx + rad, cy - rad * 0.9f, cx + rad, cy);
                _shape.AddArc(cx - rad, cy - rad, rad * 2, rad * 2, 0, 180);
                _shape.AddBezier(cx - rad, cy, cx - rad, cy - rad * 0.9f, cx - rad * 0.25f, y0 + (cy - y0) * 0.35f, cx, y0);
                _shape.CloseFigure();
                break;
            default:
                float radius = kind == "battery" ? 6 * k : Math.Min(14 * k, w * 0.18f);
                using (var rounded = HudPainter.Rounded(body, radius)) _shape.AddPath(rounded, false);
                break;
        }
        return body;
    }

    private static void ShapeExtras(HudPainter p, string kind, RectangleF r, RectangleF body, Color edge)
    {
        float k = p.Density, w = r.Width;
        switch (kind)
        {
            case "can":
                var handle = RectangleF.FromLTRB(r.X + w * 0.45f, r.Y, r.Right - w * 0.08f, body.Y);
                p.Outline(handle, edge, 2 * k, 3 * k);
                p.Line(r.X + w * 0.08f, body.Y + w * 0.14f, r.X - w * 0.02f, r.Y + r.Height * 0.04f, edge, 4 * k);
                var faint = HudPalette.Alpha(p.P.Heading, 40);
                var inner = body.Inflated(-w * 0.2f, -body.Height * 0.2f);
                p.Line(inner.X, inner.Y, inner.Right, inner.Bottom, faint, 2 * k);
                p.Line(inner.Right, inner.Y, inner.X, inner.Bottom, faint, 2 * k);
                break;
            case "battery":
                float nub = w * 0.36f;
                p.Fill(new RectangleF(r.X + (w - nub) / 2, r.Y, nub, body.Y - r.Y), edge, 2 * k);
                break;
            case "tank":
                float cap = w * 0.32f;
                p.Fill(new RectangleF(r.X + (w - cap) / 2, r.Y, cap, body.Y - r.Y + 1), edge, 2 * k);
                break;
        }
    }

    private static void NeedlePart(HudPainter p, HudView v, RectangleF box, double level, FuelPlan? plan, double lowLaps)
    {
        var u = v.FuelUnits;
        float k = p.Density;
        double? tank = v.Race.Tank is > 0 and var t ? t : null;
        var area = SectionHead(p, box, "Fuel gauge", tank is { } full ? PooledText.Concat("Tank ", Fuel1(full, u)) : null);
        float valueH = p.LineHeight(p.Bold);
        float labelH = p.LineHeight(p.SmallBold);
        float radius = Math.Min(area.Width / 2 - labelH * 2, area.Height - valueH - 6 * k);
        if (radius < 30 * k || tank is not { } tk)
        {
            p.Text("Shows once the tank size is known", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        float cx = area.X + area.Width / 2, cy = area.Y + radius + 2 * k;
        float thick = Math.Max(6 * k, radius * 0.1f);
        var arc = new RectangleF(cx - radius + thick / 2, cy - radius + thick / 2, radius * 2 - thick, radius * 2 - thick);
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawArc(p.FlatPen(HudPalette.Alpha(p.P.Text, 26), thick), arc, 180, 180);
        if (LowFuel(v, plan, lowLaps) is { } low)
        {
            float lowSweep = (float)(180 * Math.Clamp(low / tk, 0, 1));
            if (lowSweep > 0.5f) g.DrawArc(p.FlatPen(HudPalette.Alpha(p.P.Danger, 200), thick), arc, 180, lowSweep);
        }
        double frac = Math.Clamp(level / tk, 0, 1);
        float tickOut = radius - thick - 3 * k;
        for (int i = 0; i <= 8; i++)
        {
            double a = Math.PI * (1 + i / 8.0);
            float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a), len = i % 2 == 0 ? 9 * k : 5 * k;
            g.DrawLine(p.Pen(HudPalette.Alpha(p.P.Text, i % 2 == 0 ? 150 : 80), (i % 2 == 0 ? 2 : 1.25f) * k), cx + ca * tickOut, cy + sa * tickOut, cx + ca * (tickOut - len), cy + sa * (tickOut - len));
        }
        if (plan?.ToFinish is > 0 and var need)
        {
            double a = Math.PI * (1 + Math.Clamp(need / tk, 0, 1));
            float ca = (float)Math.Cos(a), sa = (float)Math.Sin(a);
            g.DrawLine(p.Pen(p.P.Heading, 3 * k), cx + ca * (radius + 3 * k), cy + sa * (radius + 3 * k), cx + ca * (radius - thick - 2 * k), cy + sa * (radius - thick - 2 * k));
        }
        var lf = p.Font(14f, true);
        float lw = p.Measure("F", lf) + 4 * k, lh = p.LineHeight(lf);
        p.Text("E", lf, p.P.DangerText, new RectangleF(cx - radius + thick + 14 * k, cy - lh - 2 * k, lw, lh), HAlign.Left, VAlign.Center, false);
        p.Text("F", lf, p.P.Heading, new RectangleF(cx + radius - thick - 14 * k - lw, cy - lh - 2 * k, lw, lh), HAlign.Right, VAlign.Center, false);
        double needle = Math.PI * (1 + frac);
        float nl = radius - thick - 10 * k;
        var nc = LowFuel(v, plan, lowLaps) is { } lo && level < lo ? p.P.Danger : p.P.Accent;
        float tx = cx + (float)Math.Cos(needle) * nl, ty = cy + (float)Math.Sin(needle) * nl;
        if (p.P.Dark && !p.ReducedGlow) g.DrawLine(p.Pen(HudPalette.Alpha(nc, 60), 7 * k), cx, cy, tx, ty);
        g.DrawLine(p.Pen(nc, 3 * k), cx, cy, tx, ty);
        g.SmoothingMode = old;
        p.Dot(cx, cy, 7 * k, p.P.Heading);
        p.Dot(cx, cy, 4 * k, nc);
        double? perLap = plan?.PerLap ?? v.Race.FuelPerLap;
        string laps = perLap is > 0 and var pl ? PooledText.Number(" · ", level / pl, "0.0", Inv, " laps") : "";
        p.Text(PooledText.Concat(Fuel1(level, u, "0.00"), laps), p.Bold, p.P.Heading, new RectangleF(area.X, cy + 8 * k, area.Width, valueH), HAlign.Center, VAlign.Center, false);
    }

    private static void StintPart(HudPainter p, HudView v, RectangleF box, FuelPlan? plan)
    {
        float k = p.Density;
        var f = v.Frame;
        string right = plan is null ? "measuring…" : plan.Stops is 0 ? "No stop needed"
            : plan.WindowOpensIn is { } o && f.Lap is { } lap ? PooledText.Concat(PooledText.Number("Pit window L", lap + (int)Math.Floor(o)), PooledText.Number("–L", lap + (int)Math.Floor(plan.LapsOfFuel))) : "";
        var area = SectionHead(p, box, "Laps ahead", right.Length > 0 ? right : null);
        if (plan is null)
        {
            p.Text("Shows after your first clean lap", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        double? togo = plan.LapsToGo;
        int n = (int)Math.Ceiling(togo ?? plan.LapsOfFuel + 1);
        n = Math.Clamp(n, 1, Math.Min(MostBlocks, Math.Max(1, (int)(area.Width / (5 * k)))));
        var (lit, from, to) = WidgetMath.StintBlocks(plan.LapsOfFuel, plan.WindowOpensIn, plan.Stops, n);
        float blockH = 24 * k, g = n > 30 ? 1 * k : 2 * k;
        float bw = (area.Width - g * (n - 1)) / n;
        var row = new RectangleF(area.X, area.Y + 2 * k, area.Width, blockH);
        if (from >= 0 && to > from)
        {
            var band = RectangleF.FromLTRB(row.X + from * (bw + g) - g / 2, row.Y - 2 * k, row.X + to * (bw + g) - g / 2, row.Bottom + 2 * k);
            p.Fill(band, HudPalette.Alpha(p.P.Warn, p.P.Dark ? 70 : 55), p.CornerRadius(3));
            p.Outline(band, p.P.Warn, 1.5f * k, p.CornerRadius(3));
        }
        bool stopNeeded = plan.Stops is > 0;
        for (int i = 0; i < n; i++)
        {
            var cell = new RectangleF(row.X + i * (bw + g), row.Y, bw, row.Height);
            if (i < lit)
            {
                var c = !stopNeeded ? p.P.Good : from >= 0 && i >= from ? p.P.Warn : p.P.Good;
                p.LitFill(cell, c, p.CornerRadius(2));
            }
            else p.Fill(cell, HudPalette.Alpha(p.P.LineStrong, 110), p.CornerRadius(2));
        }
        float th = p.LineHeight(p.Tiny);
        float ly = row.Bottom + 4 * k;
        int every = Math.Max(1, (int)Math.Ceiling(28 * k / (bw + g)));
        float lastRight = float.NegativeInfinity;
        for (int i = 0; i < n; i++)
        {
            if (i != 0 && (i % every != 0 || f.Lap is null)) continue;
            string text = i == 0 ? "now" : PooledText.Number("L", f.Lap!.Value + i);
            float tw = p.Measure(text, p.Tiny) + 2;
            float x = Math.Clamp(row.X + i * (bw + g) + bw / 2 - tw / 2, row.X, row.Right - tw);
            if (x < lastRight + 4 * k) continue;
            lastRight = x + tw;
            p.Text(text, p.Tiny, i == 0 ? p.P.AccentText : p.LabelColor, new RectangleF(x, ly, tw, th), HAlign.Center, VAlign.Top, false);
        }
        var caption = new RectangleF(area.X, ly + th + 5 * k, area.Width, p.LineHeight(p.Small));
        Caption(p, caption, "Fuel lasts ", PooledText.Number("", plan.LapsOfFuel, "0.0", Inv, " laps"), HAlign.Left);
        if (togo is { } tg) Caption(p, caption, "To go ", PooledText.Number("", tg, "0.0", Inv, " laps"), HAlign.Right);
    }

    private static void LightPart(HudPainter p, HudView v, RectangleF box, double level, FuelPlan? plan, int measured)
    {
        float k = p.Density;
        var f = v.Frame;
        double? perLap = plan?.PerLap ?? v.Race.FuelPerLap;
        double? lapsOfFuel = plan?.LapsOfFuel ?? (perLap is > 0 and var pl ? level / pl : null);
        double? togo = plan?.LapsToGo ?? (f.SessionKind == SessionKind.Race ? v.Race.LapsToGo(f) : null);
        var (tone, text, value) = Verdict(p, v, plan, level, lapsOfFuel, togo, measured);
        int lamp = tone == p.P.Danger ? 0 : tone == p.P.Warn ? 1 : tone == p.P.Good ? 2 : -1;
        float d = Math.Min(box.Height - 6 * k, 26 * k), gap = 6 * k;
        var housing = new RectangleF(box.X, box.Y + (box.Height - d - 8 * k) / 2, d * 3 + gap * 2 + 12 * k, d + 8 * k);
        p.Fill(housing, p.Solid(p.Sunken(0.3), 220), p.Look.Corner > 0 ? housing.Height / 2 : 0);
        for (int i = 0; i < 3; i++)
        {
            var c = i == 0 ? p.P.Danger : i == 1 ? p.P.Warn : p.P.Good;
            float cx = housing.X + 6 * k + d / 2 + i * (d + gap), cy = housing.Y + housing.Height / 2;
            if (i == lamp)
            {
                if (p.P.Dark && !p.ReducedGlow) p.Dot(cx, cy, d / 2 + 5 * k, HudPalette.Alpha(c, 60));
                p.Dot(cx, cy, d / 2, c);
            }
            else p.Dot(cx, cy, d / 2, HudPalette.Alpha(c, 45));
        }
        var toneText = tone == p.P.Good ? p.P.GoodText : tone == p.P.Warn ? p.P.WarnText : tone == p.P.Danger ? p.P.DangerText : p.P.Text;
        var words = RectangleF.FromLTRB(housing.Right + 12 * k, box.Y, box.Right, box.Bottom);
        float bh = p.LineHeight(p.Bold), sh = value.Length > 0 ? p.LineHeight(p.Small) : 0;
        float y = words.Y + (words.Height - bh - sh) / 2;
        p.Text(text, p.Bold, toneText, new RectangleF(words.X, y, words.Width, bh), HAlign.Left, VAlign.Center);
        if (sh > 0) p.Text(value, p.Small, p.LabelColor, new RectangleF(words.X, y + bh, words.Width, sh), HAlign.Left, VAlign.Center);
    }
}
