using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class LapsWidget
{
    public const string LapBarsLook = "lapbars", SparkLook = "spark";
    private const float SparkW = 320, SparkH = 132, LapBarsH = 320;
    private const int MostBars = 30;
    private static readonly string[] LapBarsParts = { "best", "chart" };
    private static readonly string[] SparkParts = { "line", "times" };

    private static void Band(HudPainter p, RectangleF plot, double from, double to, bool upward)
    {
        float a = (float)Math.Clamp(from, 0, 1), b = (float)Math.Clamp(to, 0, 1);
        if (b - a < 0.002f) return;
        float y0 = upward ? plot.Bottom - b * plot.Height : plot.Y + a * plot.Height;
        float y1 = upward ? plot.Bottom - a * plot.Height : plot.Y + b * plot.Height;
        var band = RectangleF.FromLTRB(plot.X, y0, plot.Right, y1);
        p.Fill(band, HudPalette.Alpha(p.P.Accent, p.P.Dark ? 34 : 26));
        var edge = HudPalette.Alpha(p.P.Accent, 110);
        p.Line(band.X, band.Y, band.Right, band.Y, edge, 1);
        p.Line(band.X, band.Bottom, band.Right, band.Bottom, edge, 1);
    }

    private void DrawLapBars(HudPainter p, HudView v, RectangleF area, in Summary s)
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
        p.Arrange(v, "lapbars", area, false, gap, LapBarsParts, stackalloc float[] { topH, 0 }, parts);
        if (showTop) Top(p, v, parts[0], s, stats, topFont);
        var chart = parts[1];
        int m = Math.Min(Math.Min(v.Options.Int("count"), laps.Count), MostBars);
        int first = laps.Count - m;
        var small = p.Font(10f, true);
        float sh = p.LineHeight(small);
        var plot = RectangleF.FromLTRB(chart.X, chart.Y + sh + 4 * d, chart.Right - 4 * d, chart.Bottom - sh - 4 * d);
        if (plot.Height < 20 * d || m == 0) return;
        double best = s.Best ?? double.MaxValue, worst = 0;
        for (int i = first; i < laps.Count; i++)
        {
            if (laps[i].Clean && !laps[i].PitLap) best = Math.Min(best, laps[i].Time);
            worst = Math.Max(worst, laps[i].Time);
        }
        if (best == double.MaxValue) best = worst;
        double hi = Math.Min(worst, best + TrendRange * 2), lo = best - Math.Max(0.3, (hi - best) * 0.5);
        if (hi - lo < 0.5) hi = lo + 0.5;
        double span = hi - lo;
        if (v.Options.Bool("band") && s.Stats is { } st)
            Band(p, plot, (st.Average - st.StdDev - lo) / span, (st.Average + st.StdDev - lo) / span, true);
        float bg = m > 20 ? 2 * d : 4 * d, bw = (plot.Width - bg * (m - 1)) / m;
        var gray = HudPalette.Mix(p.P.Muted, p.PanelColor, 0.35);
        int every = Math.Max(1, (int)Math.Ceiling(24 * d / (bw + bg)));
        for (int i = 0; i < m; i++)
        {
            var lap = laps[first + i];
            bool isBest = IsBest(lap, s.Best), last = i == m - 1;
            float e = In(0.05f * i, 0.4f);
            float share = (float)Math.Clamp((lap.Time - lo) / span, 0.04, 1);
            float h = plot.Height * share * e;
            var bar = new RectangleF(plot.X + i * (bw + bg), plot.Bottom - h, bw, h);
            if (h > 0.5f)
            {
                if (isBest)
                {
                    p.Glow(bar, p.P.Fastest, p.CornerRadius(3));
                    p.LitFill(bar, p.P.Fastest, p.CornerRadius(3));
                }
                else if (lap.PitLap) p.Fill(bar, Fade(gray, 0.35f), p.CornerRadius(3));
                else if (!lap.Clean || lap.Caution) p.Fill(bar, Fade(p.P.Warn, 0.55f), p.CornerRadius(3));
                else p.Fill(bar, last ? p.P.Accent : p.Solid(gray, 220), p.CornerRadius(3));
                if (lap.Time > hi) p.Fill(new RectangleF(bar.X, plot.Y - 2 * d, bar.Width, 2 * d), p.P.Warn);
            }
            if (isBest && e >= 1)
            {
                string text = RaceFormat.LapTime(lap.Time);
                float tw = p.Measure(text, small) + 2;
                float tx = Math.Clamp(bar.X + bar.Width / 2 - tw / 2, chart.X, chart.Right - tw);
                p.Text(text, small, BestText(p), new RectangleF(tx, Math.Max(chart.Y, bar.Y - sh - 2 * d), tw, sh), HAlign.Center, VAlign.Center, false);
            }
            if (!last && !isBest && (m - 1 - i) % every != 0) continue;
            var numColor = isBest ? BestText(p) : last ? p.P.Heading : lap.PitLap ? Fade(p.LabelColor, 0.5f) : p.LabelColor;
            p.Text(PooledText.Number("", lap.Lap), small, numColor, new RectangleF(bar.X - 10 * d, plot.Bottom + 3 * d, bar.Width + 20 * d, sh), HAlign.Center, VAlign.Center, false);
        }
        p.Line(plot.X, plot.Bottom, plot.Right, plot.Bottom, HudPalette.Alpha(p.P.LineStrong, 200), 1);
    }

    private void DrawSpark(HudPainter p, HudView v, RectangleF area, in Summary s)
    {
        var laps = v.Race.Laps.Laps;
        float d = p.Density, gap = 12 * d;
        var big = p.Font(17f, true);
        float timesW = Math.Max(p.Measure("0:00.000", big), p.Measure(p.LabelText("Last lap"), p.Label)) + 4 * d;
        float timesH = (p.LineHeight(p.Label) + p.LineHeight(big)) * 2 + 4 * d;
        p.NeedBelow(area, Math.Max(40 * d, timesH));
        p.NeedWidth(timesW + 120 * d + 16 * d);
        area = Head(p, "Lap times", _headShort, Math.Max(Math.Min(area.Height, 120 * d), timesH));
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "spark", area, true, gap, SparkParts, stackalloc float[] { 0, timesW }, parts);
        var line = parts[0];
        int m = Math.Min(Math.Min(v.Options.Int("count"), laps.Count), _px.Length);
        int first = laps.Count - m;
        double lo = double.MaxValue, hi = 0;
        for (int i = first; i < laps.Count; i++)
        {
            if (laps[i].PitLap) continue;
            lo = Math.Min(lo, laps[i].Time);
            hi = Math.Max(hi, laps[i].Time);
        }
        if (s.Best is { } sb) hi = Math.Min(hi, sb + TrendRange * 2);
        var plot = line.Inflated(-6 * d, -6 * d);
        if (lo < double.MaxValue && plot.Width > 10 && plot.Height > 8)
        {
            double span = Math.Max(0.3, hi - lo);
            if (v.Options.Bool("band") && s.Stats is { } st)
                Band(p, plot, (st.Average - st.StdDev - lo) / span, (st.Average + st.StdDev - lo) / span, false);
            int n = 0;
            for (int i = 0; i < m; i++)
            {
                var lap = laps[first + i];
                if (lap.PitLap) continue;
                _px[n] = m > 1 ? plot.X + plot.Width * i / (m - 1) : plot.X + plot.Width / 2;
                _py[n] = plot.Y + (float)Math.Clamp((lap.Time - lo) / span, 0, 1) * plot.Height;
                n++;
            }
            float drawn = In(0, 1.6f) * Math.Max(1, n - 1);
            for (int i = 1; i < n && i - 1 < drawn; i++)
            {
                float t = Math.Min(1, drawn - (i - 1));
                p.Line(_px[i - 1], _py[i - 1], _px[i - 1] + (_px[i] - _px[i - 1]) * t, _py[i - 1] + (_py[i] - _py[i - 1]) * t, p.P.AccentText, 2 * d);
            }
            int dots = n;
            n = 0;
            for (int i = 0; i < m; i++)
            {
                var lap = laps[first + i];
                if (lap.PitLap) continue;
                bool isBest = IsBest(lap, s.Best), last = i == m - 1;
                float e = In(1.6f * n / Math.Max(1, dots - 1), 0.35f);
                if (e <= 0) { n++; continue; }
                if (isBest)
                {
                    if (p.P.Dark) p.Dot(_px[n], _py[n], 7 * d * e, HudPalette.Alpha(p.P.Fastest, 60));
                    p.Dot(_px[n], _py[n], 4 * d * e, p.P.Fastest);
                }
                else if (last) p.Dot(_px[n], _py[n], 3.5f * d * e, p.P.Heading);
                else if (!lap.Clean) p.Dot(_px[n], _py[n], 2.5f * d * e, p.P.Warn);
                n++;
            }
        }
        var times = parts[1];
        float lh = p.LineHeight(p.Label), vh = p.LineHeight(big);
        float y = times.Y + Math.Max(0, (times.Height - timesH) / 2);
        var align = times.X > line.X ? HAlign.Right : HAlign.Left;
        var lastLap = laps[^1];
        p.Text(p.LabelText("Last lap"), p.Label, p.LabelColor, new RectangleF(times.X, y, times.Width, lh), align, VAlign.Center, false);
        LapTimeText(p, RaceFormat.LapTime(lastLap.Time), big, TimeColor(p, IsBest(lastLap, s.Best), !lastLap.Clean), new RectangleF(times.X, y + lh, times.Width, vh), align, !lastLap.Clean);
        y += lh + vh + 4 * d;
        p.Text(p.LabelText("Your best"), p.Label, p.LabelColor, new RectangleF(times.X, y, times.Width, lh), align, VAlign.Center, false);
        p.Text(RaceFormat.LapTime(s.Best), big, BestText(p), new RectangleF(times.X, y + lh, times.Width, vh), align, VAlign.Center, false);
    }
}
