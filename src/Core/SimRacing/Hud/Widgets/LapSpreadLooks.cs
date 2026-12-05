using System.Drawing;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class LapSpreadWidget
{
    public const string Boxes = "boxes";
    public const int TopCount = 10;
    private static readonly string[] BoxParts = { "rows", "axis", "tiles" };
    private readonly double[] _span = new double[TelemetryFrame.MaxCars];

    private static int Kept(HudView v, int n) => v.Options.Bool("top10") ? Math.Min(n, TopCount) : n;

    private int KeepMe(HudView v, int n, ref int mine)
    {
        if (!v.Options.Bool("top10") || n <= TopCount) return n;
        if (mine < TopCount) return TopCount;
        _sorted[TopCount] = _sorted[mine];
        _sortedCar[TopCount] = _sortedCar[mine];
        mine = TopCount;
        return TopCount + 1;
    }

    private double SpanOf(HudView v)
    {
        int count = 0;
        for (int k = 0; k < _classCount; k++)
        {
            int n = SortClass(_classIds[k], true, v), keep = Kept(v, n);
            for (int i = 0; i < keep; i++) _span[count++] = _sorted[i] - _classFastest[k];
        }
        Array.Sort(_span, 0, count);
        return LapSpread.AxisSpan(_span.AsSpan(Math.Min(1, count), Math.Max(0, count - 1)));
    }

    private static void PaceLine(HudPainter p, HudView v, float x, float top, float bottom)
    {
        if (!v.Options.Bool("paceLine") || !float.IsFinite(x)) return;
        float d = p.Density;
        var c = p.P.AccentText;
        for (float y = top; y < bottom; y += 6 * d) p.Line(x, y, x, Math.Min(bottom, y + 3.5f * d), c, 1.5f * d);
    }

    private void DrawBoxes(HudPainter p, HudView v)
    {
        float d = p.Density;
        var area = Head(p, v, "Lap time spread", null);
        var f = v.Frame;
        Classes(v);
        float tileH = p.BoxedStatHeight(p.Bold), axisH = p.LineHeight(p.Tiny) + 4 * d, rowMin = 26 * d;
        p.NeedBelow(area, 34 * d * Math.Max(1, _classCount) + axisH + 6 * d + tileH);
        if (_classCount == 0) { Empty(p, v, area); return; }
        bool showTiles = area.Height >= rowMin * Math.Min(_classCount, 2) + axisH + 6 * d + tileH;
        bool showAxis = area.Height - (showTiles ? tileH + 6 * d : 0) >= rowMin + axisH;
        Span<RectangleF> boxes = stackalloc RectangleF[3];
        p.Arrange(v, "spread.boxes", area, false, 0, BoxParts, stackalloc float[] { 0, showAxis ? axisH : -1, showTiles ? tileH + 6 * d : -1 }, boxes);
        var rowsArea = boxes[0];
        var tiles = TilesIn(boxes[2], area, tileH);
        int me = f.PlayerCarIdx, myClass = MyClass(v);
        int rows = Math.Clamp((int)(rowsArea.Height / rowMin), 1, _classCount);
        if (rows < _classCount)
        {
            int mineAt = Array.IndexOf(_classIds, myClass, 0, _classCount);
            if (mineAt >= rows) { _classIds[rows - 1] = _classIds[mineAt]; _classFastest[rows - 1] = _classFastest[mineAt]; }
            _classCount = rows;
        }
        float rowH = rowsArea.Height / _classCount;
        var pillFont = p.Font(10.5f, true);
        float pillW = 0;
        for (int k = 0; k < _classCount; k++) pillW = Math.Max(pillW, p.Measure(ClassName(v, _classIds[k]), pillFont));
        bool pills = _classCount > 1 || f.Session.NumCarClasses > 1;
        pillW = pills ? pillW + 10 * d : 0;
        float moreW = p.Measure("+0.0 S", p.Tiny) + 4 * d;
        float x0 = area.X + pillW + (pills ? 8 * d : 0) + 6 * d, x1 = area.Right - moreW - 6 * d;
        if (x1 - x0 < 40 * d) { Empty(p, v, area); return; }
        double span = SpanOf(v);
        float X(double delta) => x0 + (float)(Math.Clamp(delta, 0, span) / span) * (x1 - x0);

        double? myPace = null, myFastest = null, myMedian = null;
        int myRank = 0, myCount = 0;
        for (int k = 0; k < _classCount; k++)
        {
            int classId = _classIds[k];
            float cy = rowsArea.Y + rowH * k + rowH / 2;
            var classColor = p.ClassColor(f.Session, classId);
            if (k % 2 == 1) p.Fill(new RectangleF(area.X - 8 * d, rowsArea.Y + rowH * k, area.Width + 16 * d, rowH), HudPalette.Alpha(p.Sunken(0.1), 120));
            float pillH = Math.Min(rowH - 4 * d, p.LineHeight(pillFont) + 2 * d);
            if (pills) p.Pill(new RectangleF(area.X, cy - pillH / 2, pillW, pillH), ClassName(v, classId), classColor, pillFont);
            int n = SortClass(classId, true, v), mine = -1;
            for (int i = 0; i < n; i++) if (_sortedCar[i] == me) mine = i;
            double fastest = _sorted[0];
            if (mine >= 0)
            {
                myPace = _sorted[mine];
                myFastest = fastest;
                myMedian = LapSpread.Median(_sorted.AsSpan(0, n));
                myRank = LapSpread.RankOf(_sorted.AsSpan(0, n), _sorted[mine]);
                myCount = n;
            }
            int keep = Kept(v, n);
            var (q1, median, q3) = WidgetMath.Quartiles(_sorted.AsSpan(0, keep));
            double slowest = _sorted[keep - 1] - fastest;
            float half = Math.Min(rowH / 2 - 3 * d, 10 * d);
            var tone = pills ? classColor : p.P.Muted;
            var whisker = HudPalette.Mix(p.P.Text, tone, 0.35);
            float wx0 = X(0), wx1 = X(slowest);
            p.Line(wx0, cy, wx1, cy, whisker, 1.5f * d);
            p.Line(wx0, cy - half * 0.6f, wx0, cy + half * 0.6f, whisker, 1.5f * d);
            p.Line(wx1, cy - half * 0.6f, wx1, cy + half * 0.6f, whisker, 1.5f * d);
            if (slowest > span + 1e-6) p.Text(PooledText.Number("+", slowest - span, "0.0", Inv, " " + Units.S), p.Tiny, p.P.Muted, new RectangleF(x1 + 6 * d, cy - rowH / 2, moreW, rowH), HAlign.Left, VAlign.Center, false);
            var box = RectangleF.FromLTRB(X(q1 - fastest), cy - half, Math.Max(X(q1 - fastest) + 2 * d, X(q3 - fastest)), cy + half);
            p.Fill(box, HudPalette.Alpha(tone, p.P.Dark ? 90 : 70), p.CornerRadius(3));
            p.Outline(box, HudPalette.Mix(tone, p.P.Heading, 0.4), 1.5f * d, p.CornerRadius(3));
            float mx = X(median - fastest);
            p.Line(mx, cy - half, mx, cy + half, p.P.Heading, 2.5f * d);
            if (p.P.Dark) p.Dot(wx0, cy, 7 * d, HudPalette.Alpha(p.P.Fastest, 60));
            p.Dot(wx0, cy, 4 * d, p.P.Fastest);
            if (mine >= 0)
            {
                float x = X(_sorted[mine] - fastest);
                if (p.P.Dark) p.Dot(x, cy, 10 * d, HudPalette.Alpha(p.P.Player, 60));
                p.Dot(x, cy, 7.5f * d, p.P.Heading);
                p.Dot(x, cy, 6 * d, mine == 0 ? p.P.Fastest : p.P.Player);
            }
        }
        if (myPace is { } pace && myFastest is { } quickest) PaceLine(p, v, X(pace - quickest), rowsArea.Y, rowsArea.Bottom);
        if (showAxis) DrawAxis(p, area, boxes[1], x0, x1, span);
        if (!showTiles) return;
        string rank = myRank > 0 ? PooledText.Number("P", myRank, " of ", myCount) : RaceFormat.Missing;
        double? toFastest = myPace - myFastest, toMedian = myPace - myMedian;
        bool first = toFastest is < 0.005;
        string medianLabel = toMedian is < -0.005 ? "Quicker than median" : toMedian is > 0.005 ? "Slower than median" : "Same as median";
        Tiles(p, v, "spread.boxes.tiles", DotsTiles, tiles, rank, "Your pace rank", myRank > 0 ? p.P.AccentText : p.P.Muted,
            toFastest is { } tf ? first ? p.LabelText("Fastest") : PooledText.Number("+", tf, "0.00", Inv, " " + Units.S) : RaceFormat.Missing, first ? "In your class" : "Slower than fastest", first ? p.P.Fastest : null,
            toMedian is { } tm ? PooledText.Number("", Math.Abs(tm), "0.00", Inv, " " + Units.S) : RaceFormat.Missing, medianLabel, Tone(p, toMedian));
    }
}
