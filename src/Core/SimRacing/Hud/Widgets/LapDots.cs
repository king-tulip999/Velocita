using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class LapsWidget
{
    public const string DotsLook = "dots";
    private const float DotsH = 300;
    private static readonly string[] DotsParts = { "best", "chart" };

    internal static (double Lo, double Hi) DotRange(IReadOnlyList<LapRecord> laps, int first, double? best)
    {
        double lo = double.MaxValue, hi = 0;
        for (int i = first; i < laps.Count; i++)
        {
            if (laps[i].PitLap) continue;
            lo = Math.Min(lo, laps[i].Time);
            hi = Math.Max(hi, laps[i].Time);
        }
        if (lo == double.MaxValue) return (0, 0);
        if (best is { } b) hi = Math.Min(hi, b + TrendRange * 2);
        double pad = Math.Max(0.15, (hi - lo) * 0.12);
        lo -= pad;
        hi += pad;
        if (hi - lo < 0.6) hi = lo + 0.6;
        return (lo, hi);
    }

    private void DrawDots(HudPainter p, HudView v, RectangleF area, in Summary s)
    {
        var laps = v.Race.Laps.Laps;
        float d = p.Density, gap = 8 * d;
        bool showTop = v.Options.Bool("top"), stats = v.Options.Bool("stats");
        var topFont = p.Font(19f, true);
        float topH = showTop ? StatTileHeight(p, topFont) : -1;
        p.NeedBelow(area, (showTop ? topH + gap : 0) + 110 * d);
        float chartH = Math.Max(110 * d, area.Height - (showTop ? topH + gap : 0));
        area = Head(p, "Lap times", _headShort, (showTop ? topH + gap : 0) + chartH);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "dots", area, false, gap, DotsParts, stackalloc float[] { topH, 0 }, parts);
        if (showTop) Top(p, v, parts[0], s, stats, topFont);
        var chart = parts[1];
        int m = Math.Min(Math.Min(v.Options.Int("count"), laps.Count), MostBars);
        int first = laps.Count - m;
        var small = p.Font(10f, true);
        float sh = p.LineHeight(small);
        float axisW = p.Measure("0:00.0", small) + 6 * d;
        var plot = RectangleF.FromLTRB(chart.X + axisW, chart.Y + 6 * d, chart.Right - 8 * d, chart.Bottom - sh - 6 * d);
        if (plot.Height < 20 * d || plot.Width < 20 * d || m == 0) return;
        var (lo, hi) = DotRange(laps, first, s.Best);
        if (hi <= lo) return;
        double span = hi - lo;
        float Y(double t) => plot.Bottom - (float)Math.Clamp((t - lo) / span, 0, 1) * plot.Height;
        if (v.Options.Bool("band") && s.Stats is { } st)
            Band(p, plot, (st.Average - st.StdDev - lo) / span, (st.Average + st.StdDev - lo) / span, true);
        var grid = HudPalette.Alpha(p.P.LineStrong, 70);
        for (int i = 0; i <= 2; i++)
        {
            double t = lo + span * i / 2;
            float y = p.Snap(Y(t));
            p.Line(plot.X, y, plot.Right, y, grid, 1);
            p.Text(RaceFormat.LapTime(t, 1), small, p.LabelColor, new RectangleF(chart.X, y - sh / 2, axisW - 4 * d, sh), HAlign.Right, VAlign.Center, false);
        }
        if (s.Best is { } best && best >= lo && best <= hi)
        {
            float by = p.Snap(Y(best));
            var line = HudPalette.Alpha(p.P.Fastest, 150);
            for (float x = plot.X; x < plot.Right; x += 6 * d) p.Line(x, by, Math.Min(plot.Right, x + 3 * d), by, line, 1);
        }
        float step = m > 1 ? plot.Width / (m - 1) : 0;
        float r = Math.Clamp(step * 0.28f, 3 * d, 5.5f * d);
        var gray = HudPalette.Mix(p.P.Muted, p.PanelColor, 0.2);
        int every = Math.Max(1, (int)Math.Ceiling(24 * d / Math.Max(1, step)));
        for (int i = 0; i < m; i++)
        {
            var lap = laps[first + i];
            float x = m > 1 ? plot.X + step * i : plot.X + plot.Width / 2;
            bool isBest = IsBest(lap, s.Best), last = i == m - 1;
            float e = In(0.04f * i, 0.35f);
            if (!lap.PitLap && e > 0)
            {
                float y = Y(lap.Time), rr = r * (0.4f + 0.6f * e);
                bool over = lap.Time > hi;
                if (isBest)
                {
                    if (p.P.Dark) p.Dot(x, y, rr + 3 * d, Fade(HudPalette.Alpha(p.P.Fastest, 70), e));
                    p.Dot(x, y, rr, Fade(p.P.Fastest, e));
                }
                else if (!lap.Clean || lap.Caution) p.Dot(x, y, rr, Fade(p.P.Warn, e));
                else if (last) p.Dot(x, y, rr, Fade(p.P.Accent, e));
                else p.Dot(x, y, rr, Fade(gray, e));
                if (over) p.Line(x - rr, plot.Y - 2 * d, x + rr, plot.Y - 2 * d, p.P.Warn, 2 * d);
            }
            else if (lap.PitLap)
                p.G.DrawEllipse(p.Pen(Fade(gray, 0.6f * e), 1.2f * d), x - r * 0.7f, plot.Bottom - r * 1.6f, r * 1.4f, r * 1.4f);
            if (!last && !isBest && (m - 1 - i) % every != 0) continue;
            var numColor = isBest ? BestText(p) : last ? p.P.Heading : p.LabelColor;
            p.Text(PooledText.Number("", lap.Lap), small, numColor, new RectangleF(x - 12 * d, plot.Bottom + 4 * d, 24 * d, sh), HAlign.Center, VAlign.Center, false);
        }
    }
}
