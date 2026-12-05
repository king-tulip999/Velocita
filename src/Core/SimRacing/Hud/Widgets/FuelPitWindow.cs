using System.Drawing;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class FuelWidget
{
    private const string NotMeasured = "– = not measured yet at this track in this car";

    private static Color BarFill(HudPainter p, HudView v, double? lapsOfFuel, Color fallback)
    {
        if (v.Options.Choice("barColors") != "laps" || lapsOfFuel is null) return fallback;
        return FuelStintMath.BarTone(lapsOfFuel, v.Options.Number("barAmber"), v.Options.Number("barRed")) switch
        {
            FuelTone.Danger => p.P.Danger,
            FuelTone.Warn => p.P.Warn,
            _ => p.P.Good,
        };
    }

    private static int TrendDirection(HudView v, FuelPlan? plan, out double? trend)
    {
        double? average = plan?.PerLap ?? v.Race.FuelPerLap;
        trend = FuelStintMath.Trend(v.Race.FuelData.Laps, average, v.Options.Int("trendLaps"));
        return FuelStintMath.Direction(trend, average);
    }

    private static (string Label, string Value, Color Color) TrendFigure(HudPainter p, HudView v, FuelPlan? plan)
    {
        int direction = TrendDirection(v, plan, out var trend);
        if (trend is not { } t) return ("Use trend", RaceFormat.Missing, p.P.Heading);
        var u = v.FuelUnits;
        string value = PooledText.Concat(RaceFormat.Signed(RaceFormat.FuelValue(t, u), "0.00", Inv), " ", RaceFormat.FuelUnit(u));
        return ("Use trend", value, direction < 0 ? p.P.GoodText : direction > 0 ? p.P.WarnText : p.P.Heading);
    }

    private static void Arrow(HudPainter p, float cx, float cy, float half, int direction)
    {
        if (direction == 0) return;
        var old = p.G.SmoothingMode;
        p.G.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        p.ShaftArrow(cx, cy, half, direction > 0 ? 0 : Math.PI, direction > 0 ? p.P.Warn : p.P.Good);
        p.G.SmoothingMode = old;
    }

    private static void TileArrow(HudPainter p, HudView v, RectangleF cell, string value, FuelPlan? plan)
    {
        int direction = TrendDirection(v, plan, out _);
        if (direction == 0) return;
        float k = p.Density;
        var inner = cell.Inflated(-8 * k, -5 * k);
        var font = TileFont(p);
        float half = 6 * k, cx = inner.X + p.Measure(value, font) + 6 * k + half;
        if (cx + half > inner.Right) return;
        Arrow(p, cx, inner.Y + p.LineHeight(font) / 2, half, direction);
    }

    private static void TitleArrow(HudPainter p, HudView v, RectangleF strip, string right)
    {
        int direction = TrendDirection(v, v.Race.Fuel, out _);
        if (direction == 0) return;
        float k = p.Density, half = 5 * k;
        float cx = strip.Right - 8 * k - p.Measure(right, p.Small) - 8 * k - half;
        if (cx - half < strip.X + strip.Width * 0.45f) return;
        Arrow(p, cx, strip.Y + strip.Height / 2, half, direction);
    }

    private static void SaveLine(HudPainter p, RectangleF chart, float share)
    {
        float k = p.Density, y = chart.Bottom - chart.Height * share;
        var ink = HudPalette.Alpha(p.P.Heading, 210);
        for (float x = chart.X; x < chart.Right; x += 7 * k) p.Line(x, y, Math.Min(chart.Right, x + 4 * k), y, ink, 1.5f * k);
        const string Word = "target";
        float th = p.LineHeight(p.Tiny), tw = p.Measure(Word, p.Tiny) + 2;
        float ty = y - th - 1 * k < chart.Y ? y + 2 * k : y - th - 1 * k;
        p.Text(Word, p.Tiny, p.P.Heading, new RectangleF(chart.Right - tw, ty, tw, th), HAlign.Right, VAlign.Center, false);
    }

    private static float PitWindowHeight(HudPainter p) =>
        HeadHeight(p) + 4 * p.Density + 14 * p.Density + 4 * p.Density + p.LineHeight(p.Tiny) + 5 * p.Density + p.LineHeight(p.Small);

    private static void PitWindowPart(HudPainter p, HudView v, RectangleF box, FuelPlan? plan)
    {
        float k = p.Density;
        var f = v.Frame;
        var window = f.Lap is { } lap ? FuelStintMath.Window(lap, plan) : null;
        string right = plan is null ? "measuring…"
            : plan.LapsToGo is null ? "No finish to plan for"
            : plan.Stops is 0 ? "No stop needed"
            : window is { } w ? PooledText.Number("Stop L", w.Earliest, "–L", w.Latest)
            : "";
        var area = SectionHead(p, box, "Pit window", right.Length > 0 ? right : null);
        if (plan is null || f.Lap is not { } now)
        {
            p.Text("Shows after your first clean lap", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        double span = Math.Max(1, Math.Ceiling(plan.LapsToGo ?? plan.LapsOfFuel + 1));
        var bar = new RectangleF(area.X, area.Y + 4 * k, area.Width, 14 * k);
        float At(double lapsFromNow) => bar.X + (float)Math.Clamp(lapsFromNow / span, 0, 1) * bar.Width;
        float radius = p.CornerRadius(4);
        p.Fill(bar, HudPalette.Alpha(p.P.LineStrong, 90), radius);
        float reach = At(plan.LapsOfFuel);
        if (reach - bar.X > 0.5f) p.Fill(new RectangleF(bar.X, bar.Y, reach - bar.X, bar.Height), HudPalette.Alpha(p.P.Good, p.P.Dark ? 110 : 140), radius);
        float earliestX = float.NaN, latestX = float.NaN;
        if (window is { } open)
        {
            earliestX = At(open.Earliest - now);
            latestX = At(open.Latest - now);
            var band = RectangleF.FromLTRB(earliestX, bar.Y - 3 * k, Math.Max(earliestX + 3 * k, latestX), bar.Bottom + 3 * k);
            p.Glow(band, p.P.Warn, p.CornerRadius(3));
            p.LitFill(band, p.P.Warn, p.CornerRadius(3));
            p.Fill(new RectangleF(earliestX - 1 * k, band.Y - 2 * k, 2 * k, band.Height + 4 * k), p.P.Heading);
            p.Fill(new RectangleF(band.Right - 1 * k, band.Y - 2 * k, 2 * k, band.Height + 4 * k), p.P.Heading);
        }
        var nowMark = new RectangleF(bar.X, bar.Y - 3 * k, 3 * k, bar.Height + 6 * k);
        p.Glow(nowMark, p.P.Accent, 1);
        p.Fill(nowMark, p.P.Accent, 1);
        float th = p.LineHeight(p.Tiny), ly = bar.Bottom + 4 * k, lastRight = float.NegativeInfinity;
        Tick(p, bar, "now", bar.X, ly, th, p.P.AccentText, ref lastRight);
        if (window is { } labels)
        {
            Tick(p, bar, PooledText.Number("L", labels.Earliest), earliestX, ly, th, p.P.WarnText, ref lastRight);
            if (labels.Latest != labels.Earliest) Tick(p, bar, PooledText.Number("L", labels.Latest), latestX, ly, th, p.P.WarnText, ref lastRight);
        }
        if (plan.LapsToGo is not null) Tick(p, bar, "flag", bar.Right, ly, th, p.LabelColor, ref lastRight);
        var caption = new RectangleF(area.X, ly + th + 5 * k, area.Width, p.LineHeight(p.Small));
        if (window is { } stop)
        {
            Caption(p, caption, "Earliest ", PooledText.Number("L", stop.Earliest), HAlign.Left);
            Caption(p, caption, "Latest ", PooledText.Number("L", stop.Latest), HAlign.Right);
        }
        else
        {
            Caption(p, caption, "Fuel lasts ", PooledText.Number("", plan.LapsOfFuel, "0.0", Inv, " laps"), HAlign.Left);
            if (plan.LapsToGo is { } tg) Caption(p, caption, "To go ", PooledText.Number("", tg, "0.0", Inv, " laps"), HAlign.Right);
        }
    }

    private static void Tick(HudPainter p, RectangleF bar, string text, float x, float y, float th, Color color, ref float lastRight)
    {
        float tw = p.Measure(text, p.Tiny) + 2;
        float left = Math.Clamp(x - tw / 2, bar.X, bar.Right - tw);
        if (left < lastRight + 4 * p.Density) return;
        lastRight = left + tw;
        p.Text(text, p.Tiny, color, new RectangleF(left, y, tw, th), HAlign.Center, VAlign.Top, false);
    }

    private static float PitTimeHeight(HudPainter p) => HeadHeight(p) + TileHeight(p) + 5 * p.Density + p.LineHeight(p.Small);

    private static string Seconds(double? s) => s is { } x ? PooledText.Number("", x, "0.0", Inv, " " + Units.S) : RaceFormat.Missing;

    private static void PitTimePart(HudPainter p, HudView v, RectangleF box)
    {
        float k = p.Density;
        var x = v.Race.PitExit;
        bool valid = x is { Valid: true };
        string? total = valid ? x!.Calibrated ? PooledText.Concat("Total ", Seconds(x.PitLoss)) : "Total –" : null;
        var area = SectionHead(p, box, "Pit stop now", total);
        if (!valid)
        {
            p.Text(v.Frame.OnPitRoad ? "In the pits" : "Shows once your laps are timed", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        var tiles = area.Top(TileHeight(p), out var rest);
        bool repair = x!.Repair > 0;
        int count = repair ? 4 : 3;
        float gap = 6 * k, cw = (tiles.Width - gap * (count - 1)) / count;
        string tires = x.Tires == 0 ? "None" : x.TiresUnderFuel ? "In fuel" : Seconds(x.TiresLearned);
        FigureTile(p, new RectangleF(tiles.X, tiles.Y, cw, tiles.Height), "Pit lane", Seconds(x.LaneLearned), x.LaneLearned is null ? p.P.Faint : p.P.Heading);
        FigureTile(p, new RectangleF(tiles.X + cw + gap, tiles.Y, cw, tiles.Height), "Fuel", x.FuelAdded <= 0 ? "None" : Seconds(x.FuelLearned), x.FuelLearned is null ? p.P.Faint : p.P.Heading);
        FigureTile(p, new RectangleF(tiles.X + (cw + gap) * 2, tiles.Y, cw, tiles.Height), "Tires", tires,
            x.Tires > 0 && x.TiresLearned is null && !x.TiresUnderFuel ? p.P.Faint : p.P.Heading);
        if (repair) FigureTile(p, new RectangleF(tiles.X + (cw + gap) * 3, tiles.Y, cw, tiles.Height), "Repairs", Seconds(x.Repair), p.P.WarnText);
        var caption = new RectangleF(rest.X, rest.Y + 5 * k, rest.Width, p.LineHeight(p.Small));
        bool missing = x.LaneLearned is null || x.FuelAdded > 0 && x.FuelLearned is null || x.Tires > 0 && x.TiresLearned is null && !x.TiresUnderFuel;
        p.Text(missing ? NotMeasured : "Fuel and tires happen at the same time", p.Small, p.LabelColor, caption, HAlign.Left, VAlign.Center);
    }
}
