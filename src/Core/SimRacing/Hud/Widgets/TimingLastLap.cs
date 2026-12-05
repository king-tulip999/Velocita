using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class TimingWidget
{
    public const string LastGraphKey = "lastGraph", TargetKey = "target";

    private static float LastGraphHeight(HudPainter p) => 46 * p.Density;

    internal static double? TargetGapOf(double? predicted, double target) =>
        target > 0 && predicted is { } pr && double.IsFinite(pr) ? pr - target : null;

    private static double? TargetGap(HudView v, double? d, double? refLap) => TargetGapOf(Predicted(d, refLap), v.Options.Number(TargetKey));

    private static string TargetText(HudView v, double? d, double? refLap) =>
        v.Options.Number(TargetKey) <= 0 ? "Not set" : RaceFormat.Delta(TargetGap(v, d, refLap));

    private void LastGraphBand(HudPainter p, HudView v, string reference, RectangleF band)
    {
        float k = p.Density;
        p.Panel(band);
        var row = band.Inflated(-8 * k, -5 * k);
        p.Region(LastGraphKey, row);
        var trace = v.Race.Deltas.For(reference);
        int filled = trace.PreviousFilled;
        float lh = p.LineHeight(p.Label), vh = p.LineHeight(p.SmallBold);
        float sideW = Math.Max(p.Measure(p.LabelText("Last lap"), p.Label), p.Measure("+0.000", p.SmallBold)) + 6 * k;
        bool side = row.Width >= sideW + 80 * k;
        double? final = null;
        for (int i = filled; i >= 0 && final is null; i--)
            if (trace.Previous(i) is var x && float.IsFinite(x)) final = x;
        if (side)
        {
            float y = row.Y + Math.Max(0, (row.Height - lh - vh) / 2);
            p.Text(p.LabelText("Last lap"), p.Label, p.LabelColor, new RectangleF(row.X, y, sideW, lh), HAlign.Left, VAlign.Top, false);
            p.Text(RaceFormat.Delta(final), p.SmallBold, Tone(p, final), new RectangleF(row.X, y + lh, sideW, vh), HAlign.Left, VAlign.Top, false);
        }
        var box = side ? RectangleF.FromLTRB(row.X + sideW + 4 * k, row.Y, row.Right, row.Bottom) : row;
        if (filled <= 0 || final is null)
        {
            p.Text("Shows after a full lap", p.Small, p.P.Faint, box, HAlign.Center, VAlign.Center);
            return;
        }
        var plot = RectangleF.FromLTRB(box.Left + 1, box.Top + 2 * k, box.Right - 1, box.Bottom - 2 * k);
        if (plot.Width < 10 || plot.Height < 6) return;
        float most = 0.3f;
        for (int i = 0; i <= filled; i++)
            if (trace.Previous(i) is var c && float.IsFinite(c)) most = Math.Max(most, Math.Abs(c) * 1.15f);
        most = Math.Min(10, MathF.Ceiling(most * 4) / 4);
        float mid = p.Snap(plot.Y + plot.Height / 2), half = plot.Height / 2;
        var dash = HudPalette.Alpha(p.P.Heading, 50);
        for (float x = plot.X; x < plot.Right; x += 6 * k) p.Line(x, mid, Math.Min(plot.Right, x + 3 * k), mid, dash, 1);
        Build(trace, true, plot, mid, half, most, p.Terminal);
        var g = p.G;
        var state = g.Save();
        g.SetClip(RectangleF.FromLTRB(plot.Left - 2, box.Top, plot.Right + 2, mid));
        g.FillPath(p.Brush(HudPalette.Alpha(p.P.Danger, 80)), _area);
        g.Restore(state);
        state = g.Save();
        g.SetClip(RectangleF.FromLTRB(plot.Left - 2, mid, plot.Right + 2, box.Bottom));
        g.FillPath(p.Brush(HudPalette.Alpha(p.P.Good, 80)), _area);
        g.Restore(state);
        g.DrawPath(p.Pen(HudPalette.Alpha(p.P.Heading, 220), 1.4f * k), _line);
    }
}
