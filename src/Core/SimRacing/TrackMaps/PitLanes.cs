using System.Drawing;

namespace Core.SimRacing.TrackMaps;

internal sealed record PitLaneShapes(IReadOnlyList<PointF[]> Lanes, IReadOnlyList<PointF[]> Marks, float Width);

internal static class PitLanes
{
    public const double DashShape = 3, WidthSpread = 1.6, JoinGap = 4;
    public const int SmoothPasses = 2;

    public static PitLaneShapes Build(TrackMap map)
    {
        var dashes = new List<(double Pct, PointF A, PointF B, double Length, double Width, PointF[] Shape)>();
        var marks = new List<PointF[]>();
        foreach (var shape in map.Pit)
        {
            if (!shape.Filled) continue;
            foreach (var figure in shape.Figures)
            {
                var pts = figure.Points;
                if (pts.Length < 3) continue;
                double length = Longest(pts);
                double width = length > 0 ? Area(pts) / length : 0;
                if (width <= 0 || length / width <= DashShape) { marks.Add(pts); continue; }
                var (a, b, middle) = Spine(pts);
                if (Wrap(map.PctOf(b) - map.PctOf(a)) < 0) (a, b) = (b, a);
                dashes.Add((map.PctOf(middle), a, b, length, width, pts));
            }
        }
        if (dashes.Count == 0) return new(Array.Empty<PointF[]>(), marks, 0);
        double usualWidth = Median(dashes.Select(x => x.Width));
        for (int i = dashes.Count - 1; i >= 0; i--)
            if (dashes[i].Width > usualWidth * WidthSpread)
            {
                marks.Add(dashes[i].Shape);
                dashes.RemoveAt(i);
            }
        dashes.Sort((x, y) => x.Pct.CompareTo(y.Pct));
        int start = 0;
        double widest = -1;
        for (int i = 0; i < dashes.Count; i++)
        {
            double gap = ((dashes[(i + 1) % dashes.Count].Pct - dashes[i].Pct) % 1 + 1) % 1;
            if (dashes.Count == 1) gap = 1;
            if (gap > widest) { widest = gap; start = (i + 1) % dashes.Count; }
        }
        double usualLength = Median(dashes.Select(x => x.Length));
        var lanes = new List<PointF[]>();
        var lane = new List<PointF>();
        for (int k = 0; k < dashes.Count; k++)
        {
            var d = dashes[(start + k) % dashes.Count];
            var (a, b) = (d.A, d.B);
            if (lane.Count > 0 && TrackMap.Distance(lane[^1], b) < TrackMap.Distance(lane[^1], a)) (a, b) = (b, a);
            if (lane.Count > 0 && TrackMap.Distance(lane[^1], a) > JoinGap * usualLength)
            {
                lanes.Add(Smooth(lane));
                lane.Clear();
            }
            lane.Add(a);
            lane.Add(b);
        }
        if (lane.Count > 1) lanes.Add(Smooth(lane));
        return new(lanes, marks, (float)usualWidth);
    }

    private static double Longest(PointF[] pts)
    {
        double best = 0;
        for (int i = 0; i < pts.Length; i++)
            for (int j = i + 1; j < pts.Length; j++)
                best = Math.Max(best, TrackMap.Distance(pts[i], pts[j]));
        return best;
    }

    internal static (PointF A, PointF B, PointF Middle) Spine(PointF[] pts)
    {
        double cx = 0, cy = 0;
        foreach (var p in pts) { cx += p.X; cy += p.Y; }
        cx /= pts.Length;
        cy /= pts.Length;
        double xx = 0, yy = 0, xy = 0;
        foreach (var p in pts)
        {
            double dx = p.X - cx, dy = p.Y - cy;
            xx += dx * dx;
            yy += dy * dy;
            xy += dx * dy;
        }
        double angle = 0.5 * Math.Atan2(2 * xy, xx - yy), ux = Math.Cos(angle), uy = Math.Sin(angle);
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (var p in pts)
        {
            double t = (p.X - cx) * ux + (p.Y - cy) * uy;
            lo = Math.Min(lo, t);
            hi = Math.Max(hi, t);
        }
        return (new PointF((float)(cx + lo * ux), (float)(cy + lo * uy)), new PointF((float)(cx + hi * ux), (float)(cy + hi * uy)), new PointF((float)cx, (float)cy));
    }

    internal static PointF[] Smooth(List<PointF> line)
    {
        var pts = line.ToList();
        for (int pass = 0; pass < SmoothPasses && pts.Count > 2; pass++)
        {
            var next = new List<PointF>(pts.Count * 2) { pts[0] };
            for (int i = 0; i < pts.Count - 1; i++)
            {
                PointF p = pts[i], q = pts[i + 1];
                next.Add(new PointF(p.X * 0.75f + q.X * 0.25f, p.Y * 0.75f + q.Y * 0.25f));
                next.Add(new PointF(p.X * 0.25f + q.X * 0.75f, p.Y * 0.25f + q.Y * 0.75f));
            }
            next.Add(pts[^1]);
            pts = next;
        }
        return pts.ToArray();
    }

    private static double Area(PointF[] pts)
    {
        double sum = 0;
        for (int i = 0; i < pts.Length; i++)
        {
            var p = pts[i];
            var q = pts[(i + 1) % pts.Length];
            sum += (double)p.X * q.Y - (double)q.X * p.Y;
        }
        return Math.Abs(sum) / 2;
    }

    private static double Wrap(double d) => ((d + 0.5) % 1 + 1) % 1 - 0.5;

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(x => x).ToArray();
        if (sorted.Length == 0) return 0;
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }
}
