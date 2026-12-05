using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class BurnZonesWidget
{
    private const int MostLifts = 3;
    private const string LiftsHead = "Where to lift", SavedLabel = "Saved this lap", SavedUnder = "vs your usual lap";
    private readonly LiftSpot[] _lifts = new LiftSpot[MostLifts];

    private static float LiftRowHeight(HudPainter p) => p.LineHeight(p.Bold) + 6 * p.Density;

    private static float LiftsHeight(HudPainter p) => p.LineHeight(p.Label) + 4 * p.Density + LiftRowHeight(p) * MostLifts;

    private static float SavedTileWidth(HudPainter p) => p.Measure(p.LabelText(SavedLabel), p.Label) + 28 * p.Density;

    private static float SavedHeight(HudPainter p) => p.LineHeight(p.Bold) + p.LineHeight(p.Small) + 12 * p.Density;

    private double? Saved(HudView v)
    {
        if (v.Race.Burn.CleanLaps <= 0 || v.Frame.LapDistPct is not { } pct) return null;
        return WidgetMath.SavedThisLap(_fuel, pct - Math.Floor(pct), v.Race.FuelThisLap, v.Race.FuelThisLapFrom);
    }

    private static string SavedText(double? saved, HudView v)
    {
        if (saved is not { } s) return RaceFormat.Missing;
        double value = Math.Abs(RaceFormat.FuelValue(s, v.FuelUnits));
        string sign = value < 0.005 ? "" : s >= 0 ? "+" : "−";
        return PooledText.Number(sign, value, "0.00", Inv, " " + RaceFormat.FuelUnit(v.FuelUnits));
    }

    private static Color SavedColor(HudPainter p, double? saved) =>
        saved is not { } s ? p.P.Faint : Math.Abs(s) < 0.005 ? p.P.Heading : s > 0 ? p.P.GoodText : p.P.WarnText;

    private void SavedTile(HudPainter p, HudView v, RectangleF r)
    {
        var saved = Saved(v);
        Stat(p, r, SavedLabel, SavedText(saved, v), SavedColor(p, saved));
    }

    private void SavedRow(HudPainter p, HudView v, RectangleF r)
    {
        float d = p.Density;
        var saved = Saved(v);
        p.Tile(r);
        float bh = p.LineHeight(p.Bold), sh = p.LineHeight(p.Small), top = r.Y + (r.Height - bh - sh) / 2;
        string value = SavedText(saved, v);
        var big = p.Font(17f, true);
        float vw = p.Measure(value, big) + 4 * d;
        var left = new RectangleF(r.X + 12 * d, top, Math.Max(0, r.Width - vw - 24 * d), bh);
        p.Text(SavedLabel, p.Bold, p.P.Heading, left, HAlign.Left, VAlign.Center);
        p.Text(saved is null ? "Shows once you're into the lap" : SavedUnder, p.Small, p.P.Muted, new RectangleF(left.X, top + bh, left.Width, sh), HAlign.Left, VAlign.Center);
        p.Text(value, big, SavedColor(p, saved), new RectangleF(r.Right - vw - 12 * d, r.Y, vw, r.Height), HAlign.Right, VAlign.Center, false);
    }

    private void Lifts(HudPainter p, HudView v, RectangleF r)
    {
        float d = p.Density, lh = p.LineHeight(p.Label), rowH = LiftRowHeight(p);
        p.Text(p.LabelText(LiftsHead), p.Label, p.LabelColor, new RectangleF(r.X, r.Y, r.Width, lh), HAlign.Left, VAlign.Center);
        var burn = v.Race.Burn;
        int n = _even ? 0 : WidgetMath.LiftSpots(_fuel, burn.Throttle, burn.Brake, _lifts);
        float y = r.Y + lh + 4 * d;
        if (n == 0)
        {
            p.Text("No straight into a braking zone yet", p.Small, p.P.Faint, new RectangleF(r.X, y, r.Width, rowH), HAlign.Left, VAlign.Center);
            return;
        }
        float rankW = p.Measure("0", p.Bold) + 12 * d;
        var share = p.Small;
        float shareW = p.Measure("100% of a lap", share) + 4 * d;
        for (int i = 0; i < n; i++)
        {
            var spot = _lifts[i];
            var row = new RectangleF(r.X, y, r.Width, rowH);
            if (i > 0) p.Line(row.X, MathF.Round(row.Y) + 0.5f, row.Right, MathF.Round(row.Y) + 0.5f, p.P.Line, 1);
            var tone = i == 0 ? p.P.Danger : p.P.Warn;
            p.Fill(new RectangleF(row.X, row.Y + 4 * d, 3 * d, row.Height - 8 * d), tone);
            p.Text(PooledText.Number("", i + 1), p.Bold, i == 0 ? p.P.DangerText : p.P.WarnText, new RectangleF(row.X + 8 * d, row.Y, rankW, rowH), HAlign.Left, VAlign.Center, false);
            string turn = v.Race.Turns.Where((spot.BrakePiece + 0.5) / Pieces);
            p.Text(PooledText.Concat("Into ", turn), p.Bold, p.P.Heading, new RectangleF(row.X + 8 * d + rankW, row.Y, Math.Max(0, row.Width - rankW - shareW - 16 * d), rowH), HAlign.Left, VAlign.Center);
            double fuel = BurnZones.Between(_fuel, spot.FirstPiece / (double)Pieces, (spot.FirstPiece + spot.Length) / (double)Pieces);
            if (spot.FirstPiece + spot.Length > Pieces) fuel = BurnZones.Between(_fuel, spot.FirstPiece / (double)Pieces, 1) + BurnZones.Between(_fuel, 0, (spot.FirstPiece + spot.Length - Pieces) / (double)Pieces);
            string text = _lap > 0 ? PooledText.Number("", fuel / _lap * 100, "0", Inv, "% of a lap") : RaceFormat.Missing;
            p.Text(text, share, p.P.Muted, new RectangleF(row.Right - shareW, row.Y, shareW, rowH), HAlign.Right, VAlign.Center, false);
            y += rowH;
        }
    }
}
