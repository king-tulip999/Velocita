using System.Drawing;
using System.Globalization;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class LapsWidget : HudWidget
{
    public const string BarsLook = "bars", TrendLook = "trend", LastLook = "last", SectorsLook = "sectors";
    public const double BarRange = 1.5, TrendRange = 1.5, AverageRange = 1, MinSector = 0.01;
    private const float NaturalW = 400, NaturalH = 440, HeaderRoom = 27;
    private const double Settled = 1000, PreviewRest = 3.5, DeltaBarRange = 0.8;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] BarsParts = { "best", "laps", "stats" };
    private static readonly string[] TrendParts = { "best", "chart" };
    private static readonly string[] LastParts = { "last", "average", "tiles", "earlier", "stats" };
    private static readonly string[] SectorsParts = { "laps", "optimal", "legend" };
    private static readonly string[] TopParts = { "best", "optimal", "consistency" };
    private readonly List<string> _marks = new(4);
    private readonly string[] _footLabels = new string[5], _footValues = new string[5];
    private static readonly string[] TimeSamples = { "0:00.000" };
    private (string Unit, string Head) _fuelHead = ("", "");

    private string FuelHead(HudView v)
    {
        string unit = RaceFormat.FuelUnit(v.FuelUnits);
        var known = _fuelHead;
        if (ReferenceEquals(known.Unit, unit)) return known.Head;
        _fuelHead = (unit, "FUEL " + unit.ToUpperInvariant());
        return _fuelHead.Head;
    }
    private readonly float[] _px = new float[64], _py = new float[64];
    private readonly PointF[] _triangle = new PointF[3];
    private readonly System.Drawing.Drawing2D.GraphicsPath _fill = new();
    private Summary _summary;
    private LapRecord? _summaryLast;
    private int _summaryCount = -1, _summaryWindow, _summarySectors;
    private double _start = double.NaN, _now, _until;
    private int _seenCount = -1;
    private string _seenLook = "";
    private string _headRight = "", _headShort = "";

    private readonly BestPulse _best = new();

    public override bool Animating => _now < _until || _best.Animating;

    public override void Dispose()
    {
        _fill.Dispose();
        base.Dispose();
    }

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("look", "Style", BarsLook,
            new HudChoice(BarsLook, "Delta bars", "One row per lap, the lap in progress on top, with how far each was off your best in words and a bar"),
            new HudChoice(TrendLook, "Trend chart", "Your laps as a line against your best"),
            new HudChoice(LastLook, "Last lap first", "The last lap large, your best and fuel, then earlier laps as tiles"),
            new HudChoice(SectorsLook, "Sector cells", "Each lap split into its sectors, colored against your best sectors"),
            new HudChoice(LapBarsLook, "Lap bars", "A bar per lap by its time, your best lap lit, pit laps faded"),
            new HudChoice(SparkLook, "Spark line", "Just a small line of your lap times with your last and best"),
            new HudChoice(DotsLook, "Lap dots", "Each lap as a dot by its time: your best lit, laps with incidents in amber, pit laps as rings")),
        TitleRow,
        HudOption.Int("count", "Laps listed", 10, 3, 30),
        HudOption.Int("window", "Laps in the statistics", 10, 3, 50),
        HudOption.Bool("fuel", "Fuel used", true),
        HudOption.Bool("stats", "Statistics", true),
        HudOption.Bool("top", "Best lap tiles", true, "Your best and optimal lap above the list"),
        HudOption.Bool("live", "Lap in progress", true, "A row for the lap you're on, at the top"),
        HudOption.Bool("tags", "Lap notes", true, "Pit, yellow, incidents and off-track tags"),
        HudOption.Bool("optimal", "Optimal lap row", true),
        HudOption.Bool("legend", "Color key", true),
        HudOption.Bool("band", "Consistency band", false, "A band around your average lap (one spread each side) so laps outside it stand out"),
        BestPulse.Options[0], BestPulse.Options[1], BestPulse.Options[2],
    };

    public static SizeF Natural(HudOptions o) => o.Choice("look") switch
    {
        SparkLook => new(SparkW, SparkH - (o.Bool(TitleRow.Key) ? 0 : HeaderRoom)),
        LapBarsLook => new(NaturalW, LapBarsH - (o.Bool(TitleRow.Key) ? 0 : HeaderRoom)),
        DotsLook => new(NaturalW, DotsH - (o.Bool(TitleRow.Key) ? 0 : HeaderRoom)),
        _ => new(NaturalW, NaturalH - (o.Bool(TitleRow.Key) ? 0 : HeaderRoom)),
    };

    private readonly record struct Summary(double? Best, int BestLap, double? Optimal, LapStats? Stats, double?[] BestSectors);

    public override void Draw(HudPainter p, HudView v)
    {
        _best.Track(v);
        DrawLaps(p, v);
        _best.Draw(p, v, p.PanelBox());
    }

    private void DrawLaps(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Laps")) return;
        var laps = v.Race.Laps.Laps;
        var area = p.HeaderBody();
        if (laps.Count == 0)
        {
            float emptyH = p.LineHeight(p.Small) * 3;
            p.NeedBelow(area, emptyH);
            area = p.Header("Laps", "none yet", bodyHeight: emptyH);
            p.Text("Laps appear here as you complete them", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        _headRight = PooledText.Concat(RaceFormat.Count(laps.Count, "lap"), " this session");
        _headShort = RaceFormat.Count(laps.Count, "lap");
        int sectors = v.Race.Laps.SectorCount;
        var s = SummaryFor(laps, v.Options.Int("window"), sectors);
        string look = v.Options.Choice("look");
        Clock(v.Now, laps.Count, look, EntranceLength(look, Math.Min(v.Options.Int("count"), laps.Count), sectors), p.IsPreview && !p.ReducedMotion);
        switch (look)
        {
            case TrendLook: DrawTrend(p, v, area, s); break;
            case LastLook: DrawLast(p, v, area, s); break;
            case LapBarsLook: DrawLapBars(p, v, area, s); break;
            case SparkLook: DrawSpark(p, v, area, s); break;
            case DotsLook: DrawDots(p, v, area, s); break;
            case SectorsLook:
                if (!DrawSectors(p, v, area, s)) DrawBars(p, v, area, s);
                break;
            default: DrawBars(p, v, area, s); break;
        }
    }

    private Summary SummaryFor(IReadOnlyList<LapRecord> laps, int window, int sectors)
    {
        if (laps.Count == _summaryCount && ReferenceEquals(laps[^1], _summaryLast) && window == _summaryWindow && sectors == _summarySectors) return _summary;
        var bestSectors = LapMath.BestSectors(laps, sectors);
        _summary = new Summary(BestClean(laps, out int bestLap), bestLap, LapMath.Theoretical(bestSectors), LapMath.Stats(laps, window), bestSectors);
        _summaryCount = laps.Count;
        _summaryLast = laps[^1];
        _summaryWindow = window;
        _summarySectors = sectors;
        return _summary;
    }

    public static double EntranceLength(string look, int shown, int sectors) => look switch
    {
        TrendLook => 2.3 + 0.08 * shown,
        LastLook => 1.2 + 0.07 * shown,
        SectorsLook => 0.5 + 0.06 * shown + (sectors <= 3 ? 0.08 : 0.04) * sectors,
        _ => 0.9 + 0.07 * shown,
    };

    private void Clock(double now, int count, string look, double length, bool replay)
    {
        if (double.IsNaN(_start) || now < _start) _start = replay ? now : now - Settled;
        else if (count != _seenCount || look != _seenLook || replay && now - _start > length + PreviewRest) _start = now;
        _seenCount = count;
        _seenLook = look;
        _now = now;
        _until = _start + length;
    }

    private float In(float delay, float length) => Ease(((float)(_now - _start) - delay) / length);

    public static float Ease(float x)
    {
        x = Math.Clamp(x, 0, 1);
        float u = 1 - x;
        return 1 - u * u * u;
    }

    private float Wave(double period) => (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * (_now % period) / period));

    private float Cycle(double period) => (float)(_now % period / period);

    public static Color Fade(Color c, float a) => a >= 0.999f ? c : HudPalette.Alpha(c, (int)MathF.Round(c.A * Math.Clamp(a, 0, 1) / 8) * 8);

    private static RectangleF Pop(RectangleF r, float e, float from)
    {
        float k = from + (1 - from) * e;
        return new RectangleF(r.X + r.Width * (1 - k) / 2, r.Y + r.Height * (1 - k) / 2, r.Width * k, r.Height * k);
    }

    public static double BarShare(double off, bool best) => best ? 1 : Math.Clamp(off / BarRange, 0.04, 1);

    public static double AverageShare(double last, double average) => Math.Clamp(0.5 + (last - average) / (2 * AverageRange), 0.02, 1);

    public static double NearBest(int sectors) => 0.3 / Math.Max(1, sectors);

    public static int WorstSector(IReadOnlyList<double?> times, IReadOnlyList<double?> best)
    {
        int worst = -1;
        double most = double.NegativeInfinity;
        for (int k = 0; k < Math.Min(times.Count, best.Count); k++)
        {
            if (times[k] is not { } t || t <= MinSector || best[k] is not { } b) continue;
            if (t - b > most) { most = t - b; worst = k; }
        }
        return worst;
    }

    private static bool IsBest(LapRecord lap, double? best) => lap.Clean && best is { } b && Math.Abs(lap.Time - b) < 0.0005;

    private static bool Flagged(LapRecord lap, HudView v) => !lap.Clean || lap.Caution || v.Race.TrackLimits.OnLap(lap.Lap) > 0;

    private static Color BestText(HudPainter p) => HudPalette.Mix(p.P.Fastest, p.P.Heading, 0.3);

    private static Color TimeColor(HudPainter p, bool best, bool invalid) => best ? BestText(p) : invalid ? p.P.Muted : p.P.Heading;

    private static float TimeWidth(HudPainter p, Font font, float least) => Math.Max(least, p.Widest(TimeSamples, font) + 4 * p.Density);

    private static void LapTimeText(HudPainter p, string time, Font font, Color color, RectangleF box, HAlign align, bool invalid)
    {
        p.Text(time, font, color, box, align, VAlign.Center, false);
        if (!invalid || time.Length == 0) return;
        float w = p.Measure(time, font), x = align == HAlign.Right ? box.Right - w : box.X;
        float top = box.Y + (box.Height - p.LineHeight(font)) / 2, y = p.Snap(top + p.Ascent(font) * 0.62f);
        p.Line(x - 1, y, x + w + 1, y, HudPalette.Alpha(p.P.Danger, color.A * 9 / 10), Math.Max(1.5f, font.Size / 14));
    }

    private static string Slower(double off) => PooledText.Number("", Math.Max(0, off), "0.00", Inv, " slower");

    private static string SlowerSigned(double off) => PooledText.Number("+", Math.Max(0, off), "0.00", Inv, " slower");

    private enum Tag : byte { Pit, Yellow, Incidents, Off }

    private readonly List<(Tag Kind, string Text)> _tags = new(4);
    private static readonly List<(Tag Kind, string Text)> NoTags = new(0);

    private List<(Tag Kind, string Text)> Tags(LapRecord lap, HudView v)
    {
        _tags.Clear();
        if (lap.PitLap) _tags.Add((Tag.Pit, "PIT"));
        if (lap.Caution) _tags.Add((Tag.Yellow, "YELLOW"));
        if (lap.IncidentsGained > 0) _tags.Add((Tag.Incidents, PooledText.Number("", lap.IncidentsGained, "x")));
        if (v.Race.TrackLimits.OnLap(lap.Lap) is > 0 and var offs) _tags.Add((Tag.Off, offs > 1 ? PooledText.Number("OFF ", offs) : "OFF"));
        return _tags;
    }

    private string Marks(LapRecord lap, HudView v)
    {
        _marks.Clear();
        foreach (var (_, text) in Tags(lap, v)) _marks.Add(text);
        return _marks.Count == 0 ? "" : PooledText.Join(" ", _marks);
    }

    private static Font TagFont(HudPainter p) => p.Font(9.5f, true);

    private float TagsWidth(HudPainter p, List<(Tag Kind, string Text)> tags)
    {
        float d = p.Density, w = 0;
        foreach (var (_, text) in tags) w += p.Measure(text, TagFont(p)) + 10 * d + 4 * d;
        return tags.Count == 0 ? 0 : w - 4 * d;
    }

    private float DrawTags(HudPainter p, List<(Tag Kind, string Text)> tags, float right, float centerY, float alpha, float least = 0)
    {
        float d = p.Density, h = 15 * d, x = right;
        var font = TagFont(p);
        for (int i = tags.Count - 1; i >= 0; i--)
        {
            var (kind, text) = tags[i];
            float w = p.Measure(text, font) + 10 * d;
            if (x - w < least) break;
            x -= w;
            var (bg, fg) = kind switch
            {
                Tag.Pit => (HudPalette.Alpha(p.P.Heading, 220), HudPalette.On(p.P.Heading)),
                Tag.Yellow => (HudPalette.Alpha(p.P.Warn, 55), p.P.WarnText),
                _ => (HudPalette.Alpha(p.P.Danger, 55), p.P.DangerText),
            };
            var face = new RectangleF(x, centerY - h / 2, w, h);
            p.Fill(face, Fade(bg, alpha), p.CornerRadius(3));
            p.Text(text, font, Fade(fg, alpha), face, HAlign.Center, VAlign.Center, false);
            x -= 4 * d;
        }
        return x;
    }

    private static string FuelNumber(double? litres, HudView v) =>
        litres is { } l && double.IsFinite(l) ? PooledText.Number("", RaceFormat.FuelValue(l, v.FuelUnits), "0.00", Inv) : RaceFormat.Missing;

    private static Color Tile(HudPainter p) => p.Solid(p.Raised(0.035));

    private static float Pair(HudPainter p, float x, RectangleF row, string label, Font labelFont, Color labelColor, string value, Font valueFont, Color valueColor, float gap)
    {
        float lw = p.Measure(label, labelFont);
        p.Text(label, labelFont, labelColor, new RectangleF(x, row.Y, lw + 2, row.Height), HAlign.Left, VAlign.Center, false);
        if (value.Length == 0) return x + lw;
        x += lw + gap;
        float vw = p.Measure(value, valueFont);
        p.Text(value, valueFont, valueColor, new RectangleF(x, row.Y, vw + 2, row.Height), HAlign.Left, VAlign.Center, false);
        return x + vw;
    }

    private static float PairWidth(HudPainter p, string label, Font labelFont, string value, Font valueFont, float gap) =>
        p.Measure(label, labelFont) + (value.Length == 0 ? 0 : gap + p.Measure(value, valueFont));

    private float FootHeight(HudPainter p) => p.LineHeight(p.SmallBold) + 8 * p.Density;

    private RectangleF Head(HudPainter p, string title, string right, float used) => p.Header(title, right, bodyHeight: MathF.Ceiling(used + 1));

    private static int Shown(HudView v) => Math.Min(v.Options.Int("count"), v.Race.Laps.Laps.Count);

    private void Footer(HudPainter p, RectangleF foot, int n)
    {
        float d = p.Density, gap = 5 * d;
        p.Line(foot.X, foot.Y, foot.Right, foot.Y, p.P.Line, 1);
        var row = new RectangleF(foot.X, foot.Y + 1, foot.Width, foot.Height - 1);
        float total = 0;
        for (int i = 0; i < n; i++) total += PairWidth(p, _footLabels[i], p.Label, _footValues[i], p.SmallBold, gap);
        float between = n > 1 ? Math.Max(8 * d, (row.Width - total) / (n - 1)) : 0;
        float x = row.X;
        for (int i = 0; i < n; i++)
        {
            float w = PairWidth(p, _footLabels[i], p.Label, _footValues[i], p.SmallBold, gap);
            if (x + w > row.Right + 1) break;
            Pair(p, x, row, _footLabels[i], p.Label, p.LabelColor, _footValues[i], p.SmallBold, p.P.Text, gap);
            x += w + between;
        }
    }

    private static void StatTile(HudPainter p, RectangleF box, string label, string value, Font font, Color color, float alpha = 1)
    {
        float d = p.Density;
        p.Fill(box, Fade(p.Solid(p.Raised(p.P.Dark ? 0.05 : 0.04)), alpha), p.CornerRadius(4));
        var inner = box.Inflated(-8 * d, -5 * d);
        float lh = p.LineHeight(p.Label) + 1, vh = p.LineHeight(font);
        float y = inner.Y + Math.Max(0, (inner.Height - lh - vh) / 2);
        p.Text(p.LabelText(label), p.Label, Fade(p.LabelColor, alpha), new RectangleF(inner.X, y, inner.Width, lh), HAlign.Left, VAlign.Top);
        p.Number(value, font, Fade(color, alpha), new RectangleF(inner.X, y + lh, inner.Width, vh), HAlign.Left, VAlign.Center);
    }

    private static float StatTileHeight(HudPainter p, Font font) => p.LineHeight(p.Label) + 1 + p.LineHeight(font) + 10 * p.Density;

    private void Top(HudPainter p, HudView v, RectangleF area, in Summary s, bool stats, Font font)
    {
        Span<RectangleF> tiles = stackalloc RectangleF[3];
        p.Arrange(v, "lapsTop", area, true, 6 * p.Density, TopParts, stackalloc float[] { 0, s.Optimal is null ? -1 : 0, stats ? 0 : -1 }, tiles);
        StatTile(p, tiles[0], "Your best", RaceFormat.LapTime(s.Best), font, BestText(p));
        if (s.Optimal is not null) StatTile(p, tiles[1], "Optimal", RaceFormat.LapTime(s.Optimal), font, p.P.Heading);
        if (stats) StatTile(p, tiles[2], "Consistency", s.Stats is { } st ? PooledText.Number("± ", st.StdDev, "0.00", Inv, " " + Core.Services.CapsUnits.S) : RaceFormat.Missing, font, p.P.Heading);
    }

    private void DrawBars(HudPainter p, HudView v, RectangleF area, in Summary s)
    {
        var laps = v.Race.Laps.Laps;
        var f = v.Frame;
        float d = p.Density, gap = 6 * d, rowH = 27 * d;
        bool fuel = v.Options.Bool("fuel"), stats = v.Options.Bool("stats"), showTop = v.Options.Bool("top"), notesOn = v.Options.Bool("tags");
        var topFont = p.Font(19f, true);
        float topH = showTop ? StatTileHeight(p, topFont) : 0, headH = p.LineHeight(p.Tiny) + 4 * d;
        float topRoom = showTop ? topH + gap : 0;
        bool live = v.Options.Bool("live") && f.LapCurrent is > 0 && f.Lap is > 0;
        int rows = Shown(v) + (live ? 1 : 0);
        p.NeedBelow(area, topRoom + headH + rowH * Math.Min(3, rows));
        area = Head(p, "Laps", _headRight, topRoom + headH + rows * rowH);
        area = RectangleF.FromLTRB(area.X - 8 * d, area.Y, area.Right + 8 * d, area.Bottom);

        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "bars", area, false, gap, BarsParts, stackalloc float[] { showTop ? topH : -1, 0, -1 }, parts);
        if (showTop) Top(p, v, parts[0].Inflated(-8 * d, 0), s, stats, topFont);
        var rest = parts[1];

        var timeFont = p.Font(16f, true);
        float lapW = 44 * d, timeW = TimeWidth(p, timeFont, 70 * d) + 10 * d, fuelW = fuel ? 48 * d : 0, notesW = notesOn ? 96 * d : 0, pad = 10 * d;
        var hr = rest.Top(headH, out rest);
        hr = hr.Inflated(-pad, 0);
        p.Text("LAP", p.Tiny, p.LabelColor, hr.Left(lapW, out hr), HAlign.Left);
        p.Text("TIME", p.Tiny, p.LabelColor, hr.Left(timeW, out hr), HAlign.Left);
        if (fuel) p.Text(FuelHead(v), p.Tiny, p.LabelColor, hr.Right(fuelW, out hr), HAlign.Right);
        if (notesOn) p.Text("NOTES", p.Tiny, p.LabelColor, RectangleF.FromLTRB(hr.Right - notesW, hr.Y, hr.Right - 8 * d, hr.Bottom), HAlign.Right);
        hr = RectangleF.FromLTRB(hr.X, hr.Y, hr.Right - notesW, hr.Bottom);
        p.Text("TO YOUR BEST", p.Tiny, p.LabelColor, hr, HAlign.Left);

        float y = rest.Y;
        int fit = Math.Max(0, (int)((rest.Bottom - y + 0.5f) / rowH));
        var tinyBold = p.Font(10f, true);
        var track = HudPalette.Alpha(p.P.LineStrong, 70);
        var lapFont = p.Font(12f, false);
        var deltaFont = p.Font(12f, true);
        if (live && fit > 0)
        {
            var row = new RectangleF(rest.X, y, rest.Width, rowH);
            p.Fill(row, HudPalette.Alpha(p.P.Heading, 13));
            var r = row.Inflated(-pad, 0);
            var lapBox = r.Left(lapW, out r);
            string lapNo = PooledText.Number("", f.Lap ?? 0);
            float nw = p.Measure(lapNo, lapFont);
            p.Text(lapNo, lapFont, p.LabelColor, new RectangleF(lapBox.X, lapBox.Y, nw + 1, lapBox.Height), HAlign.Left);
            p.Text("now", tinyBold, p.P.AccentText, new RectangleF(lapBox.X + nw + 3 * d, lapBox.Y, lapBox.Width, lapBox.Height), HAlign.Left);
            p.Text(RaceFormat.LapTime(f.LapCurrent, 1), timeFont, p.P.Heading, r.Left(timeW, out r), HAlign.Left);
            if (fuel) p.Text("now", tinyBold, p.P.AccentText, r.Right(fuelW, out r), HAlign.Right);
            r.Right(notesW, out r);
            if (f.DeltaBestOk && f.DeltaBest is { } db)
                p.Text(PooledText.Number("", Math.Abs(db), "0.00", Inv, db < 0 ? " faster so far" : " slower so far"), deltaFont, db < 0 ? p.P.GoodText : p.P.DangerText, r, HAlign.Left);
            y += rowH;
            fit--;
        }
        int n = Math.Min(Math.Min(v.Options.Int("count"), laps.Count), fit);
        for (int i = laps.Count - 1, j = 0; i >= laps.Count - n; i--, j++, y += rowH)
        {
            var lap = laps[i];
            bool best = IsBest(lap, s.Best), invalid = !lap.Clean;
            float a = In(0.07f * j, 0.4f), grow = In(0.07f * j, 0.8f);
            var row = new RectangleF(rest.X, y, rest.Width, rowH);
            p.Line(row.X, row.Y, row.Right, row.Y, Fade(HudPalette.Alpha(p.P.Line, 120), a), 1);
            if (best)
            {
                p.Gradient(row, Fade(HudPalette.Alpha(p.P.Fastest, 72), a), Fade(HudPalette.Alpha(p.P.Fastest, 15), a));
                p.Fill(new RectangleF(row.X, row.Y, 3 * d, row.Height), Fade(p.P.Fastest, a));
            }
            else if (j % 2 == 1) p.Fill(row, Fade(HudPalette.Alpha(p.P.Heading, 5), a));
            var r = row.Inflated(-pad, 0);
            p.Text(PooledText.Number("", lap.Lap), lapFont, Fade(p.LabelColor, a), r.Left(lapW, out r), HAlign.Left);
            LapTimeText(p, RaceFormat.LapTime(lap.Time), timeFont, Fade(TimeColor(p, best, invalid), a), r.Left(timeW, out r), HAlign.Left, invalid);
            if (fuel) p.Text(FuelNumber(lap.FuelUsed, v), lapFont, Fade(p.LabelColor, a), r.Right(fuelW, out r), HAlign.Right);
            var notes = r.Right(notesW, out r);
            var tags = notesOn ? Tags(lap, v) : NoTags;
            if (tags.Count > 0) DrawTags(p, tags, notes.Right - 8 * d, notes.Y + notes.Height / 2, a, notes.X);
            double off = s.Best is { } b ? lap.Time - b : 0;
            string label = best ? "your best lap" : s.Best is null ? RaceFormat.Missing : Slower(off);
            var color = best ? BestText(p) : p.P.DangerText;
            float textW = Math.Min(r.Width, p.Measure("0.00 slower", deltaFont) + 8 * d);
            p.Text(label, deltaFont, Fade(color, a), new RectangleF(r.X, r.Y, best ? r.Width : textW, r.Height), HAlign.Left, VAlign.Center);
            if (best || s.Best is null) continue;
            var bar = RectangleF.FromLTRB(r.X + textW, r.Y + (r.Height - 6 * d) / 2, r.Right - 6 * d, r.Y + (r.Height + 6 * d) / 2);
            if (bar.Width < 8 * d) continue;
            p.Fill(bar, Fade(track, a), p.CornerRadius(3));
            float share = (float)Math.Clamp(off / DeltaBarRange, 0.04, 1) * grow;
            var filled = new RectangleF(bar.X, bar.Y, bar.Width * share, bar.Height);
            if (filled.Width <= 0.5f) continue;
            var fill = p.P.Danger;
            p.Glow(filled, Fade(fill, a), p.CornerRadius(3));
            p.LitFill(filled, Fade(fill, a), p.CornerRadius(3));
        }
    }

    private void DrawTrend(HudPainter p, HudView v, RectangleF area, in Summary s)
    {
        var laps = v.Race.Laps.Laps;
        float d = p.Density, gap = 6 * d;
        bool stats = v.Options.Bool("stats") && s.Stats is not null;
        float topH = p.LineHeight(p.Font(18f, true));
        p.NeedBelow(area, topH + gap + 120 * d);
        float chartH = Math.Max(150 * d, Math.Min(260 * d, area.Height - topH - gap));
        area = Head(p, "Lap trend", _headShort, topH + gap + chartH);

        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "trend", area, false, gap, TrendParts, stackalloc float[] { topH, 0 }, parts);
        var top = parts[0];
        var chart = parts[1];
        var big = p.Font(18f, true);
        float x = Pair(p, top.X, top, p.LabelText("Your best"), p.Label, p.LabelColor, RaceFormat.LapTime(s.Best), big, BestText(p), 6 * d);
        var last = laps[^1];
        if (!IsBest(last, s.Best) || laps.Count > 1)
        {
            x = Pair(p, x + 16 * d, top, p.LabelText("Last"), p.Label, p.LabelColor, RaceFormat.LapTime(last.Time), big, p.P.Heading, 6 * d);
            if (s.Best is { } b)
            {
                bool lastBest = IsBest(last, s.Best);
                string word = lastBest ? "your best" : SlowerSigned(last.Time - b);
                p.Text(word, p.SmallBold, lastBest ? BestText(p) : p.P.DangerText, RectangleF.FromLTRB(x + 6 * d, top.Y + 2 * d, top.Right, top.Bottom), HAlign.Left, VAlign.Center);
            }
        }
        DrawChart(p, v, chart, s, stats);
    }

    private void DrawChart(HudPainter p, HudView v, RectangleF chart, in Summary s, bool stats)
    {
        var laps = v.Race.Laps.Laps;
        float d = p.Density;
        int m = Math.Min(Math.Min(v.Options.Int("count"), laps.Count), _px.Length);
        int first = laps.Count - m;
        double most = 0;
        for (int i = 0; i < m; i++)
            if (s.Best is { } bb0) most = Math.Max(most, laps[first + i].Time - bb0);
        double range = Math.Min(TrendRange * 2, Math.Max(0.8, most) * 1.1);
        var small = p.Font(10f, true);
        float sh = p.LineHeight(small);
        float top = chart.Y + 14 * d, bottom = chart.Bottom - sh - 8 * d, left = chart.X + 18 * d, right = chart.Right - 46 * d;
        var grid = HudPalette.Alpha(p.P.Line, 150);
        var labelBox = new RectangleF(chart.X, 0, chart.Width - 2 * d, sh);
        for (int k = 1; k <= 2; k++)
        {
            float gy = top + (bottom - top) * k / 2f;
            p.Line(chart.X, gy, chart.Right, gy, grid, 1);
            p.Text(PooledText.Number("+", range * k / 2, "0.0", Inv, " " + Core.Services.CapsUnits.S), small, p.LabelColor, labelBox with { Y = gy - sh - 1 }, HAlign.Right, VAlign.Center, false);
        }
        var bestLine = HudPalette.Alpha(p.P.Fastest, 200);
        for (float dx = chart.X; dx < chart.Right; dx += 7 * d) p.Line(dx, top, Math.Min(chart.Right, dx + 4 * d), top, bestLine, 1);
        p.Text("your best", small, BestText(p), labelBox with { Y = top - sh - 1 }, HAlign.Right, VAlign.Center, false);
        if (stats && s.Best is { } sb)
        {
            float ay = top + (float)(Math.Clamp((s.Stats!.Average - sb) / range, 0, 1)) * (bottom - top);
            var dash = HudPalette.Alpha(p.P.Text, 90);
            for (float dx = chart.X; dx < chart.Right; dx += 7 * d) p.Line(dx, ay, Math.Min(chart.Right, dx + 3 * d), ay, dash, 1);
            p.Text("average", small, p.LabelColor, new RectangleF(chart.X, ay - sh - 1, chart.Width, sh), HAlign.Left, VAlign.Center, false);
        }

        if (v.Options.Bool("band") && s.Stats is { } bandStats && s.Best is { } bandBest)
            Band(p, RectangleF.FromLTRB(chart.X, top, chart.Right, bottom), (bandStats.Average - bandStats.StdDev - bandBest) / range, (bandStats.Average + bandStats.StdDev - bandBest) / range, false);
        float step = m > 1 ? (right - left) / (m - 1) : 0;
        for (int i = 0; i < m; i++)
        {
            var lap = laps[first + i];
            double off = s.Best is { } b ? lap.Time - b : 0;
            _px[i] = m > 1 ? left + i * step : (left + right) / 2;
            _py[i] = top + (float)(Math.Clamp(off, 0, range) / range) * (bottom - top);
        }
        float drawn = In(0, 1.6f) * Math.Max(1, m - 1);
        var line = p.P.AccentText;
        if (m > 1 && drawn >= m - 1.001f)
        {
            _fill.Reset();
            _fill.StartFigure();
            for (int i = 1; i < m; i++) _fill.AddLine(_px[i - 1], _py[i - 1], _px[i], _py[i]);
            _fill.AddLine(_px[m - 1], _py[m - 1], _px[m - 1], bottom);
            _fill.AddLine(_px[m - 1], bottom, _px[0], bottom);
            _fill.CloseFigure();
            p.G.FillPath(p.Brush(HudPalette.Alpha(p.P.Accent, p.P.Dark ? 60 : 40)), _fill);
        }
        for (int i = 1; i < m && i - 1 < drawn; i++)
        {
            float t = Math.Min(1, drawn - (i - 1));
            p.Line(_px[i - 1], _py[i - 1], _px[i - 1] + (_px[i] - _px[i - 1]) * t, _py[i - 1] + (_py[i] - _py[i - 1]) * t, line, 2 * d);
        }
        int every = step > 0 ? Math.Max(1, (int)Math.Ceiling(18 * d / step)) : 1;
        for (int i = 0; i < m; i++)
        {
            var lap = laps[first + i];
            bool best = IsBest(lap, s.Best), flagged = Flagged(lap, v);
            double off = s.Best is { } b ? lap.Time - b : 0;
            float px = _px[i], py = _py[i];
            bool clipped = off > range;
            bool last = i == m - 1;
            float e = In(1.6f * i / Math.Max(1, m - 1), 0.35f);
            if (e <= 0) continue;
            var dot = best ? p.P.Fastest : flagged || lap.PitLap ? p.P.Warn : line;
            float rr = (last ? 5f : 3.5f) * d * e;
            if (clipped)
            {
                _triangle[0] = new PointF(px - 4 * d * e, bottom - 2 * d);
                _triangle[1] = new PointF(px + 4 * d * e, bottom - 2 * d);
                _triangle[2] = new PointF(px, bottom - 2 * d + 7 * d * e);
                p.G.FillPolygon(p.Brush(p.P.Warn), _triangle);
            }
            else
            {
                if (p.P.Dark) p.Dot(px, py, rr + 3 * d, Fade(HudPalette.Alpha(dot, 60), e));
                p.Dot(px, py, rr, dot);
                if (best && e >= 1)
                {
                    float c = Cycle(1.8), ring = (4 + 9 * c) * d;
                    p.G.DrawEllipse(p.Pen(Fade(p.P.Fastest, 0.9f * (1 - c)), 1.5f), px - ring, py - ring, ring * 2, ring * 2);
                }
            }
            if ((flagged || lap.PitLap) && v.Options.Bool("tags"))
            {
                string word = lap.PitLap ? "pit" : lap.Caution ? "yellow" : Marks(lap, v);
                float my = clipped ? bottom + 2 * d : py - 8 * d - sh;
                if (word.Length > 0) p.Text(word, small, Fade(p.P.WarnText, e), new RectangleF(px - 30 * d, my, 60 * d, sh), HAlign.Center, VAlign.Center, false);
            }
            if (!last && !best && (m - 1 - i) % every != 0) continue;
            var numColor = Fade(best ? BestText(p) : last ? p.P.Heading : p.LabelColor, e);
            p.Text(PooledText.Number("", lap.Lap), small, numColor, new RectangleF(px - 15 * d, chart.Bottom - sh, 30 * d, sh), HAlign.Center, VAlign.Center, false);
        }
    }

    private void DrawLast(HudPainter p, HudView v, RectangleF area, in Summary s)
    {
        var laps = v.Race.Laps.Laps;
        float d = p.Density, gap = 8 * d;
        bool fuel = v.Options.Bool("fuel"), stats = v.Options.Bool("stats") && s.Stats is not null;
        var last = laps[^1];
        bool lastBest = IsBest(last, s.Best);
        var heroFont = p.Font(44f, true);
        var tileFont = p.Font(17f, true);
        float labelH = p.LineHeight(p.Label), heroH = labelH + 4 * d + p.LineHeight(heroFont) * 0.9f;
        float tileH = StatTileHeight(p, tileFont), smallTileH = p.LineHeight(p.Tiny) + p.LineHeight(p.Font(16f, true)) + p.LineHeight(p.Tiny) + 12 * d, footH = FootHeight(p);
        p.NeedBelow(area, heroH + gap + tileH + gap + labelH + smallTileH);
        const int Columns = 3;
        float cg = 5 * d;
        int earlier = Math.Max(0, Shown(v) - 1), earlierRows = (earlier + Columns - 1) / Columns;
        float lineT = p.LineHeight(p.Tiny);
        float used = heroH + gap + (stats ? lineT + 9 * d + gap : 0) + tileH;
        if (earlier > 0) used += gap + labelH + 6 * d + earlierRows * smallTileH + (earlierRows - 1) * cg;
        if (stats) used += gap + footH;
        area = Head(p, "Laps", _headShort, used);

        Span<RectangleF> parts = stackalloc RectangleF[5];
        p.Arrange(v, "last", area, false, gap, LastParts, stackalloc float[] { heroH, stats ? lineT + 9 * d : -1, tileH, 0, stats ? footH : -1 }, parts);
        var hero = parts[0];
        var tiles = parts[2];
        var rest = parts[3];
        float ha = In(0, 0.6f);
        hero.Y += 8 * d * (1 - ha);
        p.Text(PooledText.Number("LAST LAP · LAP ", last.Lap), p.Label, Fade(p.LabelColor, ha), new RectangleF(hero.X, hero.Y, hero.Width, labelH), HAlign.Left, VAlign.Center, false);
        var tags = v.Options.Bool("tags") ? Tags(last, v) : NoTags;
        if (tags.Count > 0) DrawTags(p, tags, hero.X + p.Measure(PooledText.Number("LAST LAP · LAP ", last.Lap), p.Label) + 8 * d + TagsWidth(p, tags), hero.Y + labelH / 2, ha);
        var big = new RectangleF(hero.X, hero.Y + labelH + 4 * d, hero.Width, hero.Height - labelH - 4 * d);
        string time = RaceFormat.LapTime(last.Time);
        float tw = p.Measure(time, heroFont);
        LapTimeText(p, time, heroFont, Fade(lastBest ? BestText(p) : last.Clean ? p.P.Heading : p.P.Text, ha), new RectangleF(big.X, big.Y, tw + 2, big.Height), HAlign.Left, !last.Clean);
        if (s.Best is { } b)
        {
            var dFont = p.Font(22f, true);
            float dh = p.LineHeight(dFont), wh = p.LineHeight(p.SmallBold);
            float sy = big.Bottom - dh - wh;
            string dt = lastBest ? "Best lap" : RaceFormat.Gap(last.Time - b, 3);
            var dc = Fade(lastBest ? BestText(p) : p.P.DangerText, ha);
            p.Text(dt, dFont, dc, new RectangleF(big.X + tw + 12 * d, sy, big.Right - big.X - tw - 12 * d, dh), HAlign.Right, VAlign.Center, false);
            p.Text(lastBest ? "your fastest this session" : "slower than your best", p.SmallBold, Fade(p.P.Text, ha), new RectangleF(big.X + tw + 12 * d, sy + dh, big.Right - big.X - tw - 12 * d, wh), HAlign.Right, VAlign.Center);
        }

        if (stats)
        {
            var avgRow = new RectangleF(parts[1].X, parts[1].Y, parts[1].Width, lineT);
            p.Text(PooledText.Concat("Your average ", RaceFormat.LapTime(s.Stats!.Average)), p.Tiny, p.LabelColor, avgRow, HAlign.Left, VAlign.Center, false);
            double toAvg = last.Time - s.Stats.Average;
            p.Text(PooledText.Number("", Math.Abs(toAvg), "0.00", Inv, toAvg < 0 ? " faster than average" : " slower than average"), p.Tiny, toAvg < 0 ? p.P.GoodText : p.P.DangerText, avgRow, HAlign.Right, VAlign.Center, false);
            var bar = new RectangleF(avgRow.X, avgRow.Bottom + 4 * d, avgRow.Width, 5 * d);
            p.Fill(bar, HudPalette.Alpha(p.P.LineStrong, 80), p.CornerRadius(3));
            p.Fill(new RectangleF(bar.X, bar.Y, (float)(bar.Width * AverageShare(last.Time, s.Stats.Average)) * In(0, 1.1f), bar.Height), HudPalette.Alpha(p.P.Text, 140), p.CornerRadius(3));
        }

        float half = (tiles.Width - 6 * d) / 2;
        float ea = In(0.15f, 0.4f), eb = In(0.2f, 0.4f);
        StatTile(p, Pop(new RectangleF(tiles.X, tiles.Y, half, tileH), ea, 0.92f), "Your best", RaceFormat.LapTime(s.Best), tileFont, BestText(p), ea);
        var right = Pop(new RectangleF(tiles.X + half + 6 * d, tiles.Y, half, tileH), eb, 0.92f);
        if (fuel) StatTile(p, right, "Fuel used last lap", RaceFormat.Fuel(last.FuelUsed, v.FuelUnits), tileFont, p.P.Heading, eb);
        else StatTile(p, right, "Optimal", RaceFormat.LapTime(s.Optimal), tileFont, p.P.Heading, eb);

        if (stats)
        {
            var foot = parts[4];
            int clean = 0;
            for (int i = 0; i < laps.Count; i++) if (laps[i].Clean && !laps[i].Caution) clean++;
            _footLabels[0] = "SPREAD"; _footValues[0] = PooledText.Number("", s.Stats!.Spread, "0.00", CultureInfo.CurrentCulture, " " + Core.Services.CapsUnits.S);
            _footLabels[1] = "σ"; _footValues[1] = PooledText.Number("", s.Stats.StdDev, "0.000", CultureInfo.CurrentCulture);
            _footLabels[2] = "CLEAN"; _footValues[2] = PooledText.Number("", clean, " / ", laps.Count);
            Footer(p, foot, 3);
        }
        if (laps.Count < 2 || rest.Height < labelH + smallTileH) return;
        p.Text("EARLIER LAPS", p.Label, p.LabelColor, rest.Top(labelH, out rest), HAlign.Left, VAlign.Center, false);
        rest = RectangleF.FromLTRB(rest.X, rest.Y + 6 * d, rest.Right, rest.Bottom);
        float cw = (rest.Width - cg * (Columns - 1)) / Columns;
        int rows = Math.Max(1, (int)((rest.Height + cg) / (smallTileH + cg)));
        int n = Math.Min(Math.Min(v.Options.Int("count") - 1, laps.Count - 1), rows * Columns);
        var tinyBold = p.Font(10f, true);
        var lapTime = p.Font(16f, true);
        float radius = p.CornerRadius(4);
        for (int k = 0; k < n; k++)
        {
            var lap = laps[laps.Count - 2 - k];
            bool best = IsBest(lap, s.Best);
            float e = In(0.3f + 0.07f * k, 0.4f);
            if (e <= 0) continue;
            var slot = new RectangleF(rest.X + k % Columns * (cw + cg), rest.Y + k / Columns * (smallTileH + cg), cw, smallTileH);
            var tile = Pop(slot, e, 0.92f);
            p.Fill(tile, Fade(best ? HudPalette.Alpha(p.P.Fastest, 60) : Tile(p), e), radius);
            if (best) p.Outline(tile, Fade(p.P.Fastest, e * (0.55f + 0.35f * Wave(2.6))), 1, radius);
            var inner = slot.Inflated(-8 * d, -5 * d);
            var line1 = inner.Top(lineT, out var r);
            string lapLabel = PooledText.Number("LAP ", lap.Lap);
            p.Text(lapLabel, tinyBold, Fade(best ? BestText(p) : p.LabelColor, e), line1, HAlign.Left, VAlign.Center, false);
            var lapTags = v.Options.Bool("tags") ? Tags(lap, v) : NoTags;
            if (lapTags.Count > 0) DrawTags(p, lapTags, line1.Right, line1.Y + line1.Height / 2, e, line1.X + p.Measure(lapLabel, tinyBold) + 4 * d);
            var line2 = r.Top(p.LineHeight(lapTime), out r);
            LapTimeText(p, RaceFormat.LapTime(lap.Time), lapTime, Fade(TimeColor(p, best, !lap.Clean), e), line2, HAlign.Left, !lap.Clean);
            var line3 = r.Top(lineT, out _);
            if (best) p.Text("best", p.Tiny, Fade(BestText(p), e), line3, HAlign.Left, VAlign.Center, false);
            else if (s.Best is { } sb) p.Text(SlowerSigned(lap.Time - sb), p.Tiny, Fade(p.P.DangerText, e), line3, HAlign.Left, VAlign.Center, false);
        }
    }

    private bool DrawSectors(HudPainter p, HudView v, RectangleF area, in Summary s)
    {
        var laps = v.Race.Laps.Laps;
        var best = s.BestSectors;
        int count = best.Length;
        if (count < 2) return false;
        float d = p.Density, pad = 10 * d;
        bool fuel = v.Options.Bool("fuel"), stats = v.Options.Bool("stats") && s.Stats is not null;
        bool times = count <= 3, deltas = count is > 3 and <= 8, colorOnly = count > 8;
        float lapW = 30 * d, timeW = TimeWidth(p, p.Font(16f, true), 70 * d) + 10 * d, gap = (times ? 6 : deltas ? 3 : 2) * d;
        float tailW = colorOnly ? 34 * d : fuel ? (times ? 44 : 36) * d : 0;
        float inner = area.Width + 16 * d - pad * 2;
        float cellW = (inner - lapW - timeW - tailW - gap * (count + (tailW > 0 ? 2 : 1))) / count;
        if (cellW < 6 * d) return false;
        bool optimal = v.Options.Bool("optimal"), legendOn = v.Options.Bool("legend");
        float headH = p.LineHeight(p.Tiny) + 8 * d, rowH = 26 * d, optH = optimal ? 28 * d : 0, legendH = legendOn ? p.LineHeight(p.Tiny) + 10 * d : 0;
        p.NeedBelow(area, headH + rowH * Math.Min(3, laps.Count) + optH + legendH);
        area = Head(p, "Laps by sector", _headShort, headH + Shown(v) * rowH + optH + legendH);
        area = RectangleF.FromLTRB(area.X - 8 * d, area.Y, area.Right + 8 * d, area.Bottom);
        double near = NearBest(count);
        var cellFont = times ? p.Font(14f, true) : p.Font(11f, true);
        var tinyBold = p.Font(9f, true);
        float radius = p.CornerRadius(3);

        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "sectors", area, false, 0, SectorsParts, stackalloc float[] { 0, optimal ? optH : -1, legendOn ? legendH : -1 }, parts);
        var legend = parts[2].Inflated(-pad, 0);
        var opt = parts[1];
        var hr = parts[0].Top(headH, out var rest).Inflated(-pad, 0);
        p.Text("LAP", p.Tiny, p.LabelColor, hr.Left(lapW, out hr), HAlign.Left);
        p.Text("TIME", p.Tiny, p.LabelColor, RectangleF.FromLTRB(hr.X, hr.Y, hr.X + timeW - 6 * d, hr.Bottom), HAlign.Left);
        float cx0 = hr.X + timeW + gap;
        for (int k = 0; k < count; k++)
            p.Text(colorOnly ? PooledText.Number("", k + 1) : PooledText.Number("S", k + 1), p.Tiny, p.LabelColor, new RectangleF(cx0 + k * (cellW + gap), hr.Y, cellW, hr.Height), HAlign.Center);
        if (tailW > 0 && !colorOnly) p.Text("FUEL", p.Tiny, p.LabelColor, new RectangleF(hr.Right - tailW, hr.Y, tailW, hr.Height), HAlign.Right);

        int n = Math.Min(Math.Min(v.Options.Int("count"), laps.Count), Math.Max(1, (int)((rest.Height + 0.5f) / rowH)));
        float y = rest.Y;
        float cellStep = times ? 0.08f : 0.04f;
        var lapFont = p.Font(12f, false);
        var timeFont = p.Font(16f, true);
        for (int i = laps.Count - 1, j = 0; i >= laps.Count - n; i--, j++, y += rowH)
        {
            var lap = laps[i];
            bool isBest = IsBest(lap, s.Best), flagged = Flagged(lap, v);
            float ra = In(0.06f * j, 0.4f);
            var full = new RectangleF(rest.X, y, rest.Width, rowH);
            p.Line(full.X, full.Y, full.Right, full.Y, Fade(HudPalette.Alpha(p.P.Line, 120), ra), 1);
            if (isBest)
            {
                p.Gradient(full, Fade(HudPalette.Alpha(p.P.Fastest, 72), ra), Fade(HudPalette.Alpha(p.P.Fastest, 15), ra));
                p.Fill(new RectangleF(full.X, full.Y, 3 * d, full.Height), Fade(p.P.Fastest, ra));
            }
            var row = full.Inflated(-pad, 0);
            p.Text(PooledText.Number("", lap.Lap), lapFont, Fade(p.LabelColor, ra), row.Left(lapW, out var r), HAlign.Left);
            LapTimeText(p, RaceFormat.LapTime(lap.Time), timeFont, Fade(TimeColor(p, isBest, !lap.Clean), ra), RectangleF.FromLTRB(r.X, r.Y, r.X + timeW - 6 * d, r.Bottom), HAlign.Left, !lap.Clean);
            string marks = flagged ? Marks(lap, v) : "";
            int worst = flagged ? WorstSector(lap.Sectors, best) : -1;
            for (int k = 0; k < count; k++)
            {
                float e = In(0.06f * j + cellStep * k, 0.4f);
                if (e <= 0) continue;
                float ch = 20 * d * (0.4f + 0.6f * e);
                var cell = new RectangleF(cx0 + k * (cellW + gap), row.Y + (rowH - ch) / 2, cellW, ch);
                double? t = k < lap.Sectors.Count && lap.Sectors[k] is > MinSector ? lap.Sectors[k] : null;
                bool mark = k == worst;
                bool top = !mark && t is { } tt && best[k] is { } bk && Math.Abs(tt - bk) < 0.0005;
                bool close = !mark && !top && t is { } tc && best[k] is { } bc && tc - bc <= near;
                Color? bg = mark ? HudPalette.Alpha(p.P.Warn, 40) : top ? HudPalette.Mix(HudPalette.Alpha(p.P.Fastest, 90), HudPalette.Alpha(p.P.Heading, 90), 0.2 * Wave(2.4)) : close ? HudPalette.Alpha(p.P.Good, 45) : colorOnly ? Tile(p) : null;
                var fg = mark ? p.P.WarnText : top ? BestText(p) : close ? p.P.GoodText : p.P.Heading;
                fg = Fade(fg, e);
                if (bg is { } fill) p.Fill(cell, Fade(fill, e), radius);
                if (colorOnly) continue;
                if (t is not { } st) { p.Text(RaceFormat.Missing, cellFont, Fade(p.P.Faint, e), cell, HAlign.Center, VAlign.Center, false); continue; }
                if (times)
                {
                    string text = SectorTime(st, 3);
                    if (mark && marks.Length > 0)
                    {
                        float a = p.Measure(text, cellFont), mw = p.Measure(marks, tinyBold), x0 = cell.X + Math.Max(0, (cell.Width - a - mw - 4 * d) / 2);
                        if (a + mw + 4 * d <= cell.Width)
                        {
                            p.Text(text, cellFont, fg, new RectangleF(x0, cell.Y, a + 2, cell.Height), HAlign.Left, VAlign.Center, false);
                            p.Text(marks, tinyBold, fg, new RectangleF(x0 + a + 4 * d, cell.Y, mw + 2, cell.Height), HAlign.Left, VAlign.Center, false);
                            continue;
                        }
                    }
                    p.Text(text, cellFont, fg, cell, HAlign.Center, VAlign.Center, false);
                }
                else
                {
                    string text = mark && marks.Length > 0 ? marks : top ? "BEST" : best[k] is { } bd ? SectorGap(st - bd) : RaceFormat.Missing;
                    p.Text(text, cellFont, fg, cell, HAlign.Center, VAlign.Center, false);
                }
            }
            if (tailW <= 0) continue;
            var tail = new RectangleF(row.Right - tailW, row.Y, tailW, row.Height);
            if (colorOnly) { if (marks.Length > 0) p.Text(marks, tinyBold, Fade(p.P.WarnText, ra), tail, HAlign.Right, VAlign.Center); }
            else p.Text(FuelNumber(lap.FuelUsed, v), lapFont, Fade(p.LabelColor, ra), tail, HAlign.Right);
        }

        if (optimal)
        {
            p.Line(opt.X, opt.Y, opt.Right, opt.Y, HudPalette.Alpha(p.P.LineStrong, 140), 1);
            var orow = new RectangleF(opt.X + pad, opt.Y + 2 * d, opt.Width - pad * 2, opt.Height - 2 * d);
            p.Text("OPT", p.Label, p.LabelColor, orow.Left(lapW, out var or), HAlign.Left);
            p.Text(RaceFormat.LapTime(s.Optimal), timeFont, BestText(p), RectangleF.FromLTRB(or.X, or.Y, or.X + timeW - 6 * d, or.Bottom), HAlign.Left, VAlign.Center, false);
            if (!colorOnly)
                for (int k = 0; k < count; k++)
                    p.Text(best[k] is { } bv ? SectorTime(bv, times ? 3 : 2) : RaceFormat.Missing, cellFont, BestText(p), new RectangleF(cx0 + k * (cellW + gap), orow.Y, cellW, orow.Height), HAlign.Center, VAlign.Center, false);
        }
        if (!legendOn) return true;

        float lx = legend.X, sw = 9 * d;
        lx = Swatch(p, lx, legend, HudPalette.Alpha(p.P.Fastest, 140), "your best sector", sw);
        lx = Swatch(p, lx, legend, HudPalette.Alpha(p.P.Good, 102), PooledText.Number("within ", near, near < 0.05 ? "0.000" : "0.0#", CultureInfo.CurrentCulture, " " + Core.Services.CapsUnits.S), sw);
        lx = Swatch(p, lx, legend, HudPalette.Alpha(p.P.Warn, 110), "flagged lap", sw);
        if (stats)
        {
            string avg = RaceFormat.LapTime(s.Stats!.Average);
            if (lx + 12 * d + PairWidth(p, "AVERAGE", p.Tiny, avg, p.SmallBold, 5 * d) <= legend.Right)
            {
                float w = PairWidth(p, "AVERAGE", p.Tiny, avg, p.SmallBold, 5 * d);
                Pair(p, legend.Right - w, legend, "AVERAGE", p.Tiny, p.LabelColor, avg, p.SmallBold, p.P.Text, 5 * d);
            }
        }
        return true;
    }

    private static float Swatch(HudPainter p, float x, RectangleF row, Color c, string label, float size)
    {
        float lw = p.Measure(label, p.Tiny), d = p.Density;
        if (x + size + 4 * d + lw > row.Right) return x;
        p.Fill(new RectangleF(x, row.Y + (row.Height - size) / 2, size, size), c, size / 2);
        p.Text(label, p.Tiny, p.LabelColor, new RectangleF(x + size + 4 * d, row.Y, lw + 2, row.Height), HAlign.Left, VAlign.Center, false);
        return x + size + 4 * d + lw + 12 * d;
    }

    internal static string SectorTime(double seconds, int decimals) =>
        seconds >= 60 ? RaceFormat.LapTime(seconds, decimals) : PooledText.Number("", seconds, decimals == 3 ? "0.000" : decimals == 2 ? "0.00" : "0.0", Inv);

    public static string SectorGap(double off) =>
        off >= 1 ? PooledText.Number("+", off, "0.0", Inv) : PooledText.Number("+", Math.Max(0, off), "#.00", Inv);

    private static double? BestClean(IReadOnlyList<LapRecord> laps, out int bestLap)
    {
        double? best = null;
        bestLap = 0;
        foreach (var lap in laps)
        {
            if (!lap.Clean) continue;
            double t = lap.Time;
            if (double.IsNaN(t)) { bestLap = lap.Lap; return t; }
            if (best is not { } b || t < b) { best = t; bestLap = lap.Lap; }
        }
        return best;
    }
}
