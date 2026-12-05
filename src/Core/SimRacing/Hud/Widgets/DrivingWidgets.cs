using System.Drawing;
using System.Drawing.Drawing2D;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.FuelEngine;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class TimingWidget : HudWidget
{
    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("look", "Style", "trace",
            new HudChoice("trace", "Delta trace", "The delta in words, the predicted lap, the delta over the lap and your lap so far"),
            new HudChoice("strip", "Delta strip", "A short, wide delta graph"),
            new HudChoice("full", "Times and sectors", "Delta, times and sectors"),
            new HudChoice("compact", "Compact", "The delta, a bar and what it's measured to"),
            new HudChoice("column", "Sector column", "One row per sector"),
            new HudChoice("board", "Sector board", "Sectors side by side"),
            new HudChoice("ribbon", "Lap ribbon", "The lap as a bar split into sectors, lap times under it"),
            new HudChoice("thin", "Thin ribbon", "The delta in words over a thin bar of the lap so far"),
            new HudChoice("pill", "Delta pill", "The delta on its own, tinted green or red"),
            new HudChoice("thermo", "Delta thermometer", "The delta as an upright bar that grows up green or down red from the middle"),
            new HudChoice("ring", "Delta ring", "A ring around the lap time that fills green or red with the delta"),
            new HudChoice("line", "Delta line", "The delta over the whole lap as a line, with where you lost and gained the most")),
        TitleRow,
        HudOption.Choice("pill", "Beside the delta", "trend", new HudChoice("trend", "Recent trend"), new HudChoice("predicted", "Predicted lap"), new HudChoice("target", "Gap to my target"), new HudChoice("none", "Nothing")),
        HudOption.Choice("reference", "Delta to", "optimal", new HudChoice("best", "My best lap"), new HudChoice("session", "Session best"), new HudChoice("optimal", "My optimal lap", "Best sectors combined"),
            new HudChoice("lastlap", "My last lap"), new HudChoice("sessionOptimal", "Session optimal lap", "The best sectors of the session combined")),
        HudOption.Bool("bar", "Delta bar", true),
        HudOption.Number("range", "Bar range", 1.0, 0.2, 5, 0.1, Units.S),
        HudOption.Bool("words", "Faster / slower words", true, "The words beside the delta"),
        HudOption.Bool("predicted", "Predicted lap", true),
        HudOption.Bool("lapTiles", "Lap times under the graph", true, "This lap so far and the lap you're timed against"),
        HudOption.Bool("graphTags", "Slower / faster labels", true, "The words at the top and bottom of the graph"),
        HudOption.Columns("fields", "Times", "last,current,best,predicted",
            new HudChoice("current", "Current lap"), new HudChoice("last", "Last lap"), new HudChoice("best", "My best"), new HudChoice("predicted", "Predicted lap"),
            new HudChoice("sessionBest", "Session best (all)"), new HudChoice("classBest", "Best in my class"), new HudChoice("theoretical", "Optimal lap (best sectors)"),
            new HudChoice("consistency", "Consistency", "Half the spread of your last 5 clean laps"), new HudChoice("target", "Gap to my target", "Your predicted lap against the target lap you set")),
        HudOption.Bool("sectors", "Sectors", true),
        HudOption.Choice("split", "Sector split", "track", new HudChoice("track", "The track's sectors"), new HudChoice("6", "6 equal sectors"),
            new HudChoice("8", "8 equal sectors"), new HudChoice("10", "10 equal sectors"), new HudChoice("12", "12 equal sectors"))
            with { Help = "Equal sectors time every widget's sectors and the optimal lap from then on (the most any Lap timing widget asks for)" },
        HudOption.Bool("metres", "Distance gap", false, "The delta as a distance to the car you're timed against, worked out from your speed, so it's an estimate"),
        HudOption.Bool("mini", "Mini-sector strip", false, "24 blocks across the lap. Purple: your best there. Green: quicker than your best lap. Yellow: slower"),
        HudOption.Bool("lapFlash", "Lap flash", false, "Your lap time big across the widget for a few seconds after the line. Purple: session best. Green: your best"),
        HudOption.Bool("lapPop", "Pop in", false, "The lap time card pops up with a small bounce as you cross the line"),
        BestPulse.Options[0], BestPulse.Options[1], BestPulse.Options[2],
        HudOption.Bool(LastGraphKey, "Last lap's delta", false, "A small graph under the widget of how your delta went through your last lap"),
        HudOption.Choice(SlowSectorsKey, "Slower sectors in", "red", new HudChoice("red", "Red"), new HudChoice("yellow", "Yellow")),
        HudOption.Color(SectorBestKey, "Best sector", "Empty: purple. Night mode keeps its own colors"),
        HudOption.Color(SectorFasterKey, "Faster sector", "Quicker than the lap you're timed against. Empty: green"),
        HudOption.Color(SectorSlowerKey, "Slower sector", "Empty: red or yellow, as picked above"),
        HudOption.Bool(SectorFlashKey, "Flash at each sector line", false, "The widget's edge lights up purple, green or in the slower color for a moment as you cross each sector line"),
        HudOption.Number(TargetKey, "Target lap", 0, 0, 900, 0.01, Units.S, "Your own lap time to beat, in seconds: 92.5 is 1:32.500. 0 = off"),
    };

    private enum SectorState : byte { Ahead, Running, Done }

    private struct SectorView
    {
        public SectorState State;
        public double? Time, Delta, Reference;
        public Color Fill;
        public bool Best;
        public float Start, End;
    }

    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    private const string Slower = "slower", Faster = "faster";
    private readonly GraphicsPath _line = new(), _area = new();
    private SectorView[] _sectors = new SectorView[16];
    private int _sectorCount;
    private double?[] _best = Array.Empty<double?>(), _reference = Array.Empty<double?>();
    private IReadOnlyList<double?>? _previous;
    private (int Laps, int Sectors, string Reference, int LastLap) _sectorKey = (-1, -1, "", -1);

    public override void Dispose()
    {
        _line.Dispose();
        _area.Dispose();
        base.Dispose();
    }

    private readonly BestPulse _pbPulse = new();

    public override void Draw(HudPainter p, HudView v)
    {
        _pbPulse.Track(v);
        TrackSectorFlash(v);
        DrawTiming(p, v);
        SectorFlash(p, v, p.PanelBox());
        _pbPulse.Draw(p, v, p.PanelBox());
    }

    private void DrawTiming(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Lap timing")) return;
        var f = v.Frame;
        string reference = v.Options.Choice("reference");
        var (delta, ok, refLap) = reference switch
        {
            "session" => (f.DeltaSessionBest, f.DeltaSessionBestOk, FieldOrder.FastestLap(f)?.Time),
            "optimal" => (f.DeltaOptimal, f.DeltaOptimalOk, LapMath.Theoretical(LapMath.BestSectors(v.Race.Laps.Laps, v.Race.Laps.SectorCount))),
            "lastlap" => (f.RawValue("LapDeltaToSessionLastlLap"), f.RawValue("LapDeltaToSessionLastlLap_OK") is > 0, f.LapLast),
            "sessionOptimal" => (f.RawValue("LapDeltaToSessionOptimalLap"), f.RawValue("LapDeltaToSessionOptimalLap_OK") is > 0, null),
            _ => (f.DeltaBest, f.DeltaBestOk, f.LapBest),
        };
        double? d = ok ? delta : null;
        if (v.Options.Bool("lapFlash") && FlashAge(v) is { } age && _lookSize is { } size)
        {
            p.Need(size.Width, size.Height);
            LapFlash(p, v, age);
            return;
        }
        if (!v.Options.Bool("lapFlash")) _flashSeen = -1;
        UseSectorColors(p, v);
        bool mini = v.Options.Bool("mini"), lastGraph = v.Options.Bool(LastGraphKey);
        if (mini || lastGraph)
        {
            var whole = p.Bounds;
            Span<RectangleF> bands = stackalloc RectangleF[3];
            p.Arrange(v, "timing.bands", whole, false, 0, BandParts, stackalloc float[] { 0, mini ? MiniBandHeight(p) : -1, lastGraph ? LastGraphHeight(p) : -1 }, bands);
            var main = bands[0];
            p.Inset(main.X - whole.X, main.Y - whole.Y, whole.Right - main.Right, whole.Bottom - main.Bottom);
            Look(p, v, d, refLap, reference);
            p.EndInset();
            if (mini) MiniBand(p, v, bands[1]);
            if (lastGraph) LastGraphBand(p, v, reference, bands[2]);
        }
        else Look(p, v, d, refLap, reference);
        _lookSize = p.Needed;
    }

    private static readonly string[] BandParts = { "main", "mini", "lastlap" };

    private void Look(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        switch (v.Options.Choice("look"))
        {
            case "thermo": Thermo(p, v, d, refLap, reference); return;
            case "ring": DeltaRing(p, v, d, refLap, reference); return;
            case "line": DeltaLine(p, v, d, reference); return;
            case "compact": Compact(p, v, d, reference); return;
            case "strip": Strip(p, v, d, reference); return;
            case "column": Column(p, v, d, reference); return;
            case "board": Board(p, v, d, reference); return;
            case "ribbon": Ribbon(p, v, d, refLap, reference); return;
            case "thin": Thin(p, v, d, refLap, reference); return;
            case "pill": Pill(p, v, d, refLap, reference); return;
            case "full": Full(p, v, d, refLap, reference); return;
            default: Trace(p, v, d, refLap, reference); return;
        }
    }

    private static double? Predicted(double? d, double? refLap) => d is { } dd && refLap is { } rl ? rl + dd : null;

    private static Color Tone(HudPainter p, double? d) => d is not { } v ? p.P.Muted : Math.Abs(v) < 0.005 ? p.P.Heading : v < 0 ? p.P.GoodText : p.P.DangerText;

    private static Color StateColor(HudPainter p, double? d) => d is < 0 ? p.P.Good : p.P.Danger;

    private static Color BestText(HudPainter p) => HudPalette.Mix(p.P.Fastest, p.P.Heading, 0.3);

    private static string Word(double? d) => d is < 0 ? Faster : Slower;

    private static string Than(string reference) => reference switch
    {
        "session" => "than the session best",
        "optimal" => "than your optimal lap",
        "lastlap" => "than your last lap",
        "sessionOptimal" => "than the session optimal",
        _ => "than your best",
    };

    private static string To(string reference) => reference switch
    {
        "session" => "to the session best",
        "optimal" => "to your optimal lap",
        "lastlap" => "to your last lap",
        "sessionOptimal" => "to the session optimal",
        _ => "to your best lap",
    };

    private static string DeltaTo(string reference) => reference switch
    {
        "session" => "Delta to session best",
        "optimal" => "Delta to optimal",
        "lastlap" => "Delta to last lap",
        "sessionOptimal" => "Delta to session optimal",
        _ => "Delta to your best",
    };

    private static string ThanShort(string reference) => reference switch
    {
        "session" => "than session best",
        "optimal" => "than optimal",
        "lastlap" => "than last lap",
        "sessionOptimal" => "than session optimal",
        _ => "than your best",
    };

    private static string RefName(string reference) => reference switch
    {
        "session" => "Session best",
        "optimal" => "Your optimal",
        "lastlap" => "Your last lap",
        "sessionOptimal" => "Session optimal",
        _ => "Your best",
    };

    private static string SectorsVs(string reference) => reference switch
    {
        "best" => "vs your best lap",
        "lastlap" => "vs your last lap",
        _ => "vs your best sectors",
    };

    private static string SignedWord(double? d, int decimals) =>
        d is { } v ? PooledText.Concat(RaceFormat.Gap(v, decimals), v < 0 ? " faster" : " slower") : RaceFormat.Missing;

    private static string Seconds(double? d) =>
        d is { } v ? PooledText.Number("", Math.Abs(v), "0.00", Inv, v < 0 ? " s faster" : " s slower") : RaceFormat.Missing;

    private Font HeroWord(HudPainter p) => p.Font(13f, true);

    private float WordsWidth(HudPainter p, string than) => Math.Max(p.Measure(p.LabelText(Slower), HeroWord(p)), p.Measure(than, p.Small));

    private float WordsHeight(HudPainter p) => p.LineHeight(HeroWord(p)) + p.LineHeight(p.Small) - 2 * p.Density;

    private float Hero(HudPainter p, RectangleF box, double? d, Font font, string than, HAlign align = HAlign.Left)
    {
        float k = p.Density;
        string text = d is null ? RaceFormat.Missing : RaceFormat.Delta(d);
        float nw = p.Measure(text, font);
        bool words = d is not null && than.Length > 0;
        float ww = words ? WordsWidth(p, than) + 8 * k : 0;
        if (words && nw + ww > box.Width) words = false;
        float total = nw + (words ? ww : 0);
        float x = align == HAlign.Center ? box.X + (box.Width - total) / 2 : box.X;
        p.Text(text, font, Tone(p, d), new RectangleF(x, box.Y, nw + 2, box.Height), HAlign.Left, VAlign.Center, false);
        if (!words) return nw;
        float wh = WordsHeight(p), wy = box.Y + (box.Height - wh) / 2 + p.LineHeight(font) * 0.12f;
        float wx = x + nw + 8 * k;
        var wf = HeroWord(p);
        p.Text(p.LabelText(Word(d)), wf, Tone(p, d), new RectangleF(wx, wy, ww, p.LineHeight(wf)), HAlign.Left, VAlign.Top, false);
        p.Text(than, p.Small, p.P.Text, new RectangleF(wx, wy + p.LineHeight(wf) - 2 * k, ww, p.LineHeight(p.Small)), HAlign.Left, VAlign.Top, false);
        return total;
    }

    private static void LabelValue(HudPainter p, RectangleF box, string label, string value, Font font, Color color, HAlign align = HAlign.Left)
    {
        float lh = p.LineHeight(p.Label) + 1;
        float block = lh + p.LineHeight(font);
        float y = box.Y + Math.Max(0, (box.Height - block) / 2);
        p.Text(p.LabelText(label), p.Label, p.LabelColor, new RectangleF(box.X, y, box.Width, lh), align, VAlign.Top);
        p.Number(value, font, color, new RectangleF(box.X, y + lh, box.Width, p.LineHeight(font)), align, VAlign.Center);
    }

    private static float StatTileHeight(HudPainter p, Font font) => p.LineHeight(p.Label) + 1 + p.LineHeight(font) + 10 * p.Density;

    private static void StatTile(HudPainter p, RectangleF box, string label, string value, Font font, Color color)
    {
        p.Tile(box);
        var inner = box.Inflated(-8 * p.Density, -5 * p.Density);
        LabelValue(p, inner, label, value, p.Measure(value, font) <= inner.Width ? font : p.Bold, color);
    }

    private static RectangleF Framed(HudPainter p, string title, string right, Color? rightColor, float bodyH, float width)
    {
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        p.Need(width, top + bodyH + 12 * p.Density);
        return p.Header(title, right, rightColor, bodyH);
    }

    private void FillSectors(HudPainter p, HudView v, string reference, double? d, DeltaTrace trace)
    {
        var tracker = v.Race.Laps;
        var laps = tracker.Laps;
        int n = tracker.SectorCount;
        var key = (laps.Count, n, reference, laps.Count > 0 ? laps[^1].Lap : -1);
        if (key != _sectorKey)
        {
            _sectorKey = key;
            _best = LapMath.BestSectors(laps, n);
            _previous = laps.Count > 0 ? laps[^1].Sectors : null;
            _reference = reference switch
            {
                "best" => SectorsOf(BestLap(laps), n),
                "lastlap" => SectorsOf(laps.Count > 0 ? laps[^1] : null, n),
                _ => _best,
            };
        }
        if (_sectors.Length < n) _sectors = new SectorView[n];
        _sectorCount = n;
        var starts = tracker.SectorStarts;
        var current = tracker.CurrentSectors;
        var f = v.Frame;
        for (int i = 0; i < n; i++)
        {
            ref var s = ref _sectors[i];
            s.Start = (float)starts[i];
            s.End = i + 1 < n ? (float)starts[i + 1] : 1f;
            s.Reference = i < _reference.Length ? _reference[i] : null;
            s.Best = false;
            if (i < current.Count && current[i] is { } time)
            {
                s.State = SectorState.Done;
                s.Time = time;
                s.Delta = s.Reference is { } r ? time - r : null;
                s.Best = _best[i] is null || time <= _best[i]!.Value + 0.0005;
                bool faster = _previous is not null && i < _previous.Count && _previous[i] is { } before && time < before;
                s.Fill = s.Best ? _secBest : s.Delta is { } sd ? sd < 0.1 ? _secFaster : _secSlower : faster ? _secFaster : _secSlower;
            }
            else if (i == tracker.CurrentSector)
            {
                s.State = SectorState.Running;
                s.Time = f.LapCurrent is { } lapTime && lapTime >= tracker.SectorStartTime ? lapTime - tracker.SectorStartTime : null;
                s.Delta = d is { } now ? i == 0 ? now : trace.At(s.Start) is { } atStart ? now - atStart : null : null;
                s.Fill = s.Delta is { } rd ? rd < 0 ? _secFaster : _secSlower : p.P.Accent;
            }
            else
            {
                s.State = SectorState.Ahead;
                s.Time = null;
                s.Delta = null;
                s.Fill = Color.Empty;
            }
        }
    }

    private static LapRecord? BestLap(IReadOnlyList<LapRecord> laps)
    {
        LapRecord? best = null;
        foreach (var lap in laps)
            if (lap.Clean && !lap.PitLap && (best is null || lap.Time < best.Time)) best = lap;
        return best;
    }

    private static double?[] SectorsOf(LapRecord? lap, int n)
    {
        var sectors = new double?[n];
        if (lap is not null)
            for (int i = 0; i < Math.Min(n, lap.Sectors.Count); i++) sectors[i] = lap.Sectors[i];
        return sectors;
    }

    private Color SectorTone(HudPainter p, in SectorView s) =>
        s.State == SectorState.Ahead ? p.P.Muted : s.Best ? BestText(p) : Tone(p, s.Delta);

    private static readonly string[] TraceParts = { "delta", "graph" };
    private static readonly string[] TraceFullParts = { "delta", "graph", "times" };
    private static readonly string[] TraceHeadParts = { "delta", "predicted" };
    private static readonly string[] TraceTimesParts = { "lap", "reference" };
    private static readonly string[] FullParts = { "delta", "times" };
    private static readonly string[] FullStackParts = { "top", "bar", "sectors" };
    private static readonly string[] PillParts = { "delta", "pill" };
    private static readonly string[] ThinParts = { "delta", "predicted" };
    private static readonly string[] RibbonParts = { "delta", "split", "times" };
    private static readonly string[] RibbonTimesParts = { "lap", "predicted", "best", "last" };
    private static readonly string[] CompactParts = { "delta", "label", "bar" };
    private static readonly string[] BoardParts = { "split", "delta" };
    private static readonly string[] ColumnParts = { "split", "delta" };

    private void Trace(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        float k = p.Density, gap = 6 * k;
        var trace = v.Race.Deltas.For(reference);
        FillSectors(p, v, reference, d, trace);
        var hero = p.Huge;
        var valueFont = p.Font(17f, true);
        float headH = Math.Max(p.LineHeight(hero), WordsHeight(p));
        bool words = v.Options.Bool("words"), predicted = v.Options.Bool("predicted"), lapTiles = v.Options.Bool("lapTiles");
        float graphH = 46 * k, tileH = StatTileHeight(p, valueFont);
        float predW = predicted ? Math.Max(p.Measure(p.LabelText("Predicted lap"), p.Label), p.Measure("0:00.000", p.Big)) + 4 * k : 0;
        float heroW = p.Measure("+0.000", hero) + (words ? 8 * k + WordsWidth(p, Than(reference)) : 0);
        var body = Framed(p, "Lap delta", HeaderRight(v, d, reference, To(reference)), null, headH + gap + graphH + (lapTiles ? gap + tileH : 0), Math.Max(380 * k, heroW + predW + 40 * k));
        Span<RectangleF> rows = stackalloc RectangleF[3];
        p.Arrange(v, "traceFull", body, false, gap, TraceFullParts, stackalloc float[] { headH, graphH, lapTiles ? tileH : -1 }, rows);
        Span<RectangleF> head = stackalloc RectangleF[2];
        p.Arrange(v, "traceHead", rows[0], true, 12 * k, TraceHeadParts, stackalloc float[] { 0, predicted ? predW : -1 }, head);
        p.Region("delta", head[0]);
        Hero(p, head[0], d, hero, words ? Than(reference) : "");
        if (predicted)
        {
            var pb = head[1];
            LabelValue(p, pb, "Predicted lap", RaceFormat.LapTime(Predicted(d, refLap)), p.Big, Tone(p, d), EdgeAlign(pb, rows[0]));
        }
        p.Region("graph", rows[1]);
        Graph(p, v, rows[1], trace, d, true);
        if (!lapTiles) return;
        Span<RectangleF> tiles = stackalloc RectangleF[2];
        p.Arrange(v, "traceTimes", rows[2], true, gap, TraceTimesParts, stackalloc float[] { 0, 0 }, tiles);
        StatTile(p, tiles[0], "This lap so far", RaceFormat.LapTime(v.Frame.LapCurrent, 1), valueFont, p.P.Heading);
        StatTile(p, tiles[1], RefName(reference), RaceFormat.LapTime(refLap), valueFont, reference == "lastlap" ? p.P.Heading : BestText(p));
    }

    private static HAlign EdgeAlign(RectangleF cell, RectangleF row) =>
        cell.X <= row.X + 0.5f ? HAlign.Left : cell.Right >= row.Right - 0.5f ? HAlign.Right : HAlign.Center;

    private void Strip(HudPainter p, HudView v, double? d, string reference)
    {
        float k = p.Density;
        var trace = v.Race.Deltas.For(reference);
        FillSectors(p, v, reference, d, trace);
        p.Panel();
        var area = p.Bounds.Inflated(-10 * k, -6 * k);
        var font = p.Font(28f, true);
        var wf = HeroWord(p);
        string label = To(reference);
        float lh = p.LineHeight(p.Label) + 2 * k;
        float numberW = p.Measure("+0.000", font), wordW = p.Measure(p.LabelText(Slower), wf);
        float sideW = Math.Max(p.Measure(p.LabelText(label), p.Label), numberW + 8 * k + wordW) + 6 * k;
        p.Need(Math.Max(560 * k, sideW + 120 * k + 20 * k), lh + p.LineHeight(font) + 12 * k);
        Span<RectangleF> boxes = stackalloc RectangleF[2];
        p.Arrange(v, "trace", area, true, 12 * k, TraceParts, stackalloc float[] { sideW, 0 }, boxes);
        var side = boxes[0];
        p.Region("delta", side);
        float block = lh + p.LineHeight(font);
        float y = side.Y + Math.Max(0, (side.Height - block) / 2);
        p.Text(p.LabelText(label), p.Label, p.LabelColor, new RectangleF(side.X, y, side.Width, lh), HAlign.Left, VAlign.Top);
        var numberBox = new RectangleF(side.X, y + lh, side.Width, p.LineHeight(font));
        string text = RaceFormat.Delta(d);
        float nw = p.Measure(text, font);
        p.Text(text, font, Tone(p, d), numberBox, HAlign.Left, VAlign.Center, false);
        if (d is not null && v.Options.Bool("words") && nw + 8 * k + wordW <= side.Width)
            p.Text(p.LabelText(Word(d)), wf, Tone(p, d), new RectangleF(side.X + nw + 8 * k, numberBox.Y + p.LineHeight(font) * 0.12f, wordW + 2, numberBox.Height), HAlign.Left, VAlign.Center, false);
        p.Region("graph", boxes[1]);
        Graph(p, v, boxes[1], trace, d, true);
    }

    private void Graph(HudPainter p, HudView v, RectangleF box, DeltaTrace trace, double? d, bool labels)
    {
        float k = p.Density;
        var plot = RectangleF.FromLTRB(box.Left + 1, box.Top + 3 * k, box.Right - 1, box.Bottom - 3 * k);
        if (plot.Width < 10 || plot.Height < 4) return;
        float most = 0.3f;
        for (int i = 0; i <= trace.Filled; i++)
            if (trace.Current(i) is var c && float.IsFinite(c)) most = Math.Max(most, Math.Abs(c) * 1.15f);
        for (int i = 0; i <= trace.PreviousFilled; i++)
            if (trace.Previous(i) is var c && float.IsFinite(c)) most = Math.Max(most, Math.Abs(c) * 1.15f);
        if (d is { } now) most = Math.Max(most, (float)Math.Abs(now) * 1.15f);
        most = Math.Min(10, MathF.Ceiling(most * 4) / 4);
        float mid = p.Snap(plot.Y + plot.Height / 2), half = plot.Height / 2;
        var edge = HudPalette.Alpha(p.P.LineStrong, 70);
        for (int i = 1; i < _sectorCount; i++)
        {
            float x = p.Snap(plot.X + _sectors[i].Start * plot.Width);
            p.Line(x, box.Top, x, box.Bottom, edge, 1);
        }
        var dash = HudPalette.Alpha(p.P.Heading, 60);
        for (float x = plot.X; x < plot.Right; x += 6 * k) p.Line(x, mid, Math.Min(plot.Right, x + 3 * k), mid, dash, 1);
        if (labels && box.Height >= p.LineHeight(p.Tiny) * 2 && v.Options.Bool("graphTags"))
        {
            float th = p.LineHeight(p.Tiny);
            var tag = p.LabelColor;
            p.Text(Slower, p.Tiny, tag, new RectangleF(box.X, box.Y, box.Width - 3 * k, th), HAlign.Right, VAlign.Top, false);
            p.Text(Faster, p.Tiny, tag, new RectangleF(box.X, box.Bottom - th, box.Width - 3 * k, th), HAlign.Right, VAlign.Top, false);
        }
        var g = p.G;
        if (trace.PreviousFilled > 0)
        {
            Build(trace, true, plot, mid, half, most, p.Terminal);
            g.DrawPath(p.Pen(HudPalette.Alpha(p.P.Faint, 110), 1.25f * k), _line);
        }
        Build(trace, false, plot, mid, half, most, p.Terminal);
        var state = g.Save();
        g.SetClip(RectangleF.FromLTRB(plot.Left - 2, box.Top, plot.Right + 2, mid));
        g.FillPath(p.Brush(HudPalette.Alpha(p.P.Danger, 80)), _area);
        g.Restore(state);
        state = g.Save();
        g.SetClip(RectangleF.FromLTRB(plot.Left - 2, mid, plot.Right + 2, box.Bottom));
        g.FillPath(p.Brush(HudPalette.Alpha(p.P.Good, 80)), _area);
        g.Restore(state);
        g.DrawPath(p.Pen(HudPalette.Alpha(p.P.Heading, 235), 1.6f * k), _line);
        if (v.Frame.LapDistPct is { } pct && d is { } at)
        {
            float cx = plot.X + (float)Math.Clamp(pct, 0, 1) * plot.Width;
            float cy = mid - (float)Math.Clamp(at / most, -1, 1) * half;
            var col = StateColor(p, d);
            if (p.P.Dark) p.Dot(cx, cy, 7 * k, HudPalette.Alpha(col, 55));
            p.Dot(cx, cy, 4 * k, col);
        }
    }

    private void Build(DeltaTrace trace, bool previous, RectangleF plot, float mid, float half, float most, bool terminal)
    {
        _line.Reset();
        _area.Reset();
        int last = previous ? trace.PreviousFilled : trace.Filled;
        bool open = false;
        float px = 0, py = 0;
        for (int i = 0; i <= last; i++)
        {
            float value = previous ? trace.Previous(i) : trace.Current(i);
            if (!float.IsFinite(value))
            {
                if (open) { _area.AddLine(px, py, px, mid); _area.CloseFigure(); }
                open = false;
                continue;
            }
            float x = plot.X + (i + 0.5f) / DeltaTrace.Bins * plot.Width, y = mid - Math.Clamp(value / most, -1, 1) * half;
            if (!open)
            {
                _line.StartFigure();
                _area.StartFigure();
                _area.AddLine(x, mid, x, y);
                open = true;
            }
            else
            {
                _line.AddLine(px, py, x, y);
                _area.AddLine(px, py, x, y);
            }
            px = x;
            py = y;
        }
        if (open) { _area.AddLine(px, py, px, mid); _area.CloseFigure(); }
    }

    private void Stripe(HudPainter p, RectangleF r, Color c)
    {
        p.Glow(r, c);
        p.Fill(r, c);
    }

    private void Column(HudPainter p, HudView v, double? d, string reference)
    {
        float k = p.Density;
        FillSectors(p, v, reference, d, v.Race.Deltas.For(reference));
        int n = _sectorCount;
        var valueFont = p.Font(17f, true);
        var totalFont = p.Font(20f, true);
        float rowH = Math.Max(28 * k, p.LineHeight(valueFont) + 6 * k), totalH = Math.Max(32 * k, p.LineHeight(totalFont) + 6 * k);
        float nameW = Math.Max(p.Measure("S12", p.Label), p.Measure(p.LabelText("Lap"), p.Label)) + 12 * k;
        float wordsW = p.Measure("new best · 0.00 s faster", p.SmallBold) + 4 * k;
        float timeW = p.Measure("0:00.000", totalFont) + 8 * k;
        var body = Framed(p, "Sectors", HeaderRight(v, d, reference, SectorsVs(reference)), null, rowH * n + totalH, Math.Max(300 * k, 4 * k + 8 * k + nameW + timeW + wordsW + 16 * k));
        body = RectangleF.FromLTRB(0, body.Y, p.Bounds.Width, body.Bottom);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "column", body, false, 0, ColumnParts, stackalloc float[] { rowH * n, totalH }, parts);
        float textX = 4 * k + 8 * k, right = body.Right - 12 * k;
        p.Region("split", parts[0]);
        int decimals = n > 6 ? 2 : 3;
        float y = parts[0].Y;
        for (int i = 0; i < n; i++, y += rowH)
        {
            ref var s = ref _sectors[i];
            var row = new RectangleF(body.X, y, body.Width, rowH);
            if (s.State == SectorState.Running) p.Fill(row, HudPalette.Alpha(p.P.Heading, 12));
            if (s.State != SectorState.Ahead) Stripe(p, new RectangleF(row.X, row.Y, 4 * k, row.Height), s.Fill);
            else p.Fill(new RectangleF(row.X, row.Y, 4 * k, row.Height), HudPalette.Alpha(p.P.LineStrong, 90));
            p.Text(PooledText.Number("S", i + 1), p.Label, s.State == SectorState.Running ? p.P.AccentText : p.LabelColor, new RectangleF(textX, y, nameW, rowH), HAlign.Left, VAlign.Center, false);
            var timeBox = RectangleF.FromLTRB(textX + nameW, y, right - wordsW, y + rowH);
            var wordsBox = RectangleF.FromLTRB(right - wordsW, y, right, y + rowH);
            switch (s.State)
            {
                case SectorState.Done:
                    p.Text(RaceFormat.LapTime(s.Time, decimals), valueFont, p.P.Heading, timeBox, HAlign.Left, VAlign.Center, false);
                    p.Text(s.Best ? PooledText.Concat("new best · ", Seconds(s.Delta)) : Seconds(s.Delta), p.SmallBold, SectorTone(p, s), wordsBox, HAlign.Right, VAlign.Center);
                    break;
                case SectorState.Running:
                    p.Text(RaceFormat.LapTime(s.Time, 1), valueFont, p.P.Heading, timeBox, HAlign.Left, VAlign.Center, false);
                    p.Text(Seconds(s.Delta), p.SmallBold, SectorTone(p, s), wordsBox, HAlign.Right, VAlign.Center);
                    break;
                default:
                    p.Text(RaceFormat.Missing, valueFont, p.P.Faint, timeBox, HAlign.Left, VAlign.Center, false);
                    p.Text("not reached", p.SmallBold, p.P.Muted, wordsBox, HAlign.Right, VAlign.Center);
                    break;
            }
        }
        var lapRow = parts[1];
        p.Region("delta", lapRow);
        p.Line(lapRow.X, lapRow.Y, lapRow.Right, lapRow.Y, HudPalette.Alpha(p.P.LineStrong, 120), 1);
        Stripe(p, new RectangleF(lapRow.X, lapRow.Y + 1, 4 * k, lapRow.Height - 1), d is null ? HudPalette.Alpha(p.P.LineStrong, 90) : Math.Abs(d.Value) < 0.005 ? p.P.Muted : StateColor(p, d));
        p.Text(p.LabelText("Lap"), p.Label, p.LabelColor, new RectangleF(textX, lapRow.Y, nameW, lapRow.Height), HAlign.Left, VAlign.Center, false);
        p.Text(RaceFormat.LapTime(v.Frame.LapCurrent, 1), totalFont, p.P.Heading, RectangleF.FromLTRB(textX + nameW, lapRow.Y, right - wordsW, lapRow.Bottom), HAlign.Left, VAlign.Center, false);
        p.Text(Seconds(d), p.SmallBold, Tone(p, d), RectangleF.FromLTRB(right - wordsW, lapRow.Y, right, lapRow.Bottom), HAlign.Right, VAlign.Center);
    }

    private void Board(HudPainter p, HudView v, double? d, string reference)
    {
        float k = p.Density;
        FillSectors(p, v, reference, d, v.Race.Deltas.For(reference));
        int n = _sectorCount, lapSpan = n > 6 ? 2 : 1, cells = n + lapSpan;
        float gap = 5 * k;
        var timeFont = p.Font(18f, true);
        float cellH = p.LineHeight(p.Label) + p.LineHeight(timeFont) + p.LineHeight(p.SmallBold) + 16 * k;
        string right = v.Frame.Lap is { } lap ? PooledText.Concat(PooledText.Number("Lap ", lap), " · ", SectorsVs(reference)) : SectorsVs(reference);
        var body = Framed(p, "Sectors", HeaderRight(v, d, reference, right), null, cellH, Math.Max(380 * k, cells * (Math.Max(p.Measure("+0.00 slower", p.SmallBold), p.Measure("00.000", timeFont)) + 16 * k + gap) + 16 * k));
        float cw = (body.Width - gap * (cells - 1)) / cells;
        if (cw < p.Measure("00.000", timeFont) + 14 * k) timeFont = p.Bold;
        int decimals = cw >= p.Measure("00.000", timeFont) + 14 * k ? 3 : cw >= p.Measure("00.00", timeFont) + 12 * k ? 2 : 1;
        bool words = cw - 16 * k >= p.Measure("+0.00 slower", p.SmallBold);
        int deltaDecimals = words || cw - 16 * k >= p.Measure("+0.00", p.SmallBold) ? 2 : 1;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "board", body, true, gap, BoardParts, stackalloc float[] { (cw + gap) * n - gap, 0 }, parts);
        p.Region("split", parts[0]);
        for (int i = 0; i < n; i++)
        {
            ref var s = ref _sectors[i];
            var cell = new RectangleF(parts[0].X + i * (cw + gap), body.Y, cw, body.Height);
            string line = s.State == SectorState.Ahead
                ? s.Reference is { } r && words ? PooledText.Concat("best ", LapsWidget.SectorTime(r, deltaDecimals + 1)) : ""
                : words ? SignedWord(s.Delta, deltaDecimals) : RaceFormat.Gap(s.Delta, deltaDecimals);
            string time = s.State switch
            {
                SectorState.Done => LapsWidget.SectorTime(s.Time ?? 0, decimals),
                SectorState.Running => s.Time is { } t ? LapsWidget.SectorTime(t, 1) : RaceFormat.Missing,
                _ => RaceFormat.Missing,
            };
            BoardCell(p, cell, PooledText.Number("S", i + 1), s.State == SectorState.Running, time, timeFont, s.State == SectorState.Ahead ? p.P.Faint : p.P.Heading,
                line, SectorTone(p, s), s.State == SectorState.Ahead ? null : s.Fill);
        }
        var lapCell = parts[1];
        p.Region("delta", lapCell);
        BoardCell(p, lapCell, "Lap", false, RaceFormat.LapTime(v.Frame.LapCurrent, 1), lapSpan > 1 || decimals == 3 ? timeFont : p.Bold, p.P.Heading,
            words || lapSpan > 1 ? SignedWord(d, 2) : RaceFormat.Gap(d, 2), Tone(p, d), d is null ? null : Math.Abs(d.Value) < 0.005 ? p.P.Muted : StateColor(p, d));
    }

    private static void BoardCell(HudPainter p, RectangleF cell, string label, bool live, string time, Font timeFont, Color timeColor, string line, Color lineColor, Color? stripe)
    {
        float k = p.Density;
        p.Tile(cell);
        if (live) p.Outline(cell.Inflated(-0.75f, -0.75f), HudPalette.Alpha(p.P.Heading, 95), 1.5f, p.CornerRadius(4));
        var inner = cell.Inflated(-8 * k, -6 * k);
        float lh = p.LineHeight(p.Label), th = p.LineHeight(timeFont), dh = p.LineHeight(p.SmallBold);
        float y = inner.Y + Math.Max(0, (inner.Height - 3 * k - lh - th - dh) / 2);
        string caps = p.LabelText(label);
        p.Text(caps, p.Label, p.LabelColor, new RectangleF(inner.X, y, inner.Width, lh), HAlign.Left, VAlign.Center, false);
        if (live)
        {
            float lw = p.Measure(caps, p.Label);
            p.Text(" · NOW", p.Label, p.P.AccentText, new RectangleF(inner.X + lw, y, Math.Max(0, inner.Width - lw), lh), HAlign.Left, VAlign.Center);
        }
        y += lh;
        p.Text(time, timeFont, timeColor, new RectangleF(inner.X, y, inner.Width, th), HAlign.Left, VAlign.Center, false);
        y += th;
        p.Text(line, p.SmallBold, lineColor, new RectangleF(inner.X, y, inner.Width, dh), HAlign.Left, VAlign.Center);
        if (stripe is { } c)
        {
            var bar = new RectangleF(cell.X, cell.Bottom - 3 * k, cell.Width, 3 * k);
            var clip = p.ClipEnds(cell, p.CornerRadius(4), false, true);
            p.Glow(bar, c);
            p.Fill(bar, c);
            p.Unclip(clip);
        }
    }

    private void Full(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        float k = p.Density, gap = 6 * k;
        var f = v.Frame;
        var trace = v.Race.Deltas.For(reference);
        FillSectors(p, v, reference, d, trace);
        var fields = v.Options.Columns("fields");
        bool graph = v.Options.Bool("bar");
        bool sectors = v.Options.Bool("sectors") && _sectorCount > 1;
        var valueFont = p.Font(17f, true);
        var heroFont = p.Font(36f, true);
        var sectorFont = p.Font(15f, true);
        bool words = v.Options.Bool("words");
        float wordsH = words ? p.LineHeight(p.SmallBold) * 2 : 0;
        float tileH = StatTileHeight(p, valueFont);
        float heroInner = p.LineHeight(p.Label) + 2 * k + p.LineHeight(heroFont) + wordsH + 14 * k;
        float sectorH = StatTileHeight(p, sectorFont) + 2 * k, graphH = 38 * k;
        float width = p.Bounds.Width - 16 * k;
        bool wide = width >= 300 * k;
        int cols = wide ? 2 : Math.Max(1, (int)((width + gap) / (96 * k + gap)));
        int rows = fields.Count == 0 ? 0 : (fields.Count + cols - 1) / cols;
        float timesH = rows == 0 ? 0 : rows * tileH + (rows - 1) * gap;
        float topH = wide ? Math.Max(heroInner, timesH) : heroInner + (rows > 0 ? gap + timesH : 0);
        float bodyH = topH + (graph ? gap + graphH : 0) + (sectors ? gap + sectorH : 0);
        float fullW = Math.Max(p.Measure(p.LabelText(DeltaTo(reference)), p.Label), p.Measure("+0.000", heroFont)) + 22 * k + 2 * (p.Measure("0:00.000", valueFont) + 20 * k) + gap * 2 + 16 * k;
        var body = Framed(p, "Lap timing", HeaderRight(v, d, reference, To(reference)), null, bodyH, Math.Max(380 * k, fullW));
        Span<RectangleF> stack = stackalloc RectangleF[3];
        p.Arrange(v, "fullStack", body, false, gap, FullStackParts, stackalloc float[] { topH, graph ? graphH : -1, sectors ? sectorH : -1 }, stack);
        var top = stack[0];
        RectangleF heroBox, times;
        if (wide)
        {
            Span<RectangleF> boxes = stackalloc RectangleF[2];
            p.Arrange(v, "full", top, true, gap, FullParts, stackalloc float[] { Math.Max((top.Width - gap * 2) * 1.1f / 3.1f, Math.Max(p.Measure(p.LabelText(DeltaTo(reference)), p.Label), p.Measure("+0.000", heroFont)) + 22 * k), rows > 0 ? 0 : -1 }, boxes);
            heroBox = boxes[0];
            times = boxes[1];
        }
        else
        {
            heroBox = top.Top(heroInner, out var rest);
            times = RectangleF.FromLTRB(rest.X, rest.Y + gap, rest.Right, rest.Bottom);
        }
        p.Region("delta", heroBox);
        p.Tile(heroBox, d is null ? null : StateColor(p, d));
        var hi = heroBox.Inflated(-10 * k, -7 * k);
        float block = p.LineHeight(p.Label) + 2 * k + p.LineHeight(heroFont) + wordsH;
        float y = hi.Y + Math.Max(0, (hi.Height - block) / 2);
        p.Text(p.LabelText(DeltaTo(reference)), p.Label, p.LabelColor, new RectangleF(hi.X, y, hi.Width, p.LineHeight(p.Label)), HAlign.Left, VAlign.Top);
        y += p.LineHeight(p.Label) + 2 * k;
        var font = p.Fitting("+0.000", hi.Width, p.LineHeight(heroFont), heroFont, p.Big);
        p.Text(RaceFormat.Delta(d), font, Tone(p, d), new RectangleF(hi.X, y, hi.Width, p.LineHeight(heroFont)), HAlign.Left, VAlign.Center, false);
        y += p.LineHeight(heroFont);
        if (d is not null && words)
        {
            p.Text(p.LabelText(Word(d)), p.SmallBold, Tone(p, d), new RectangleF(hi.X, y, hi.Width, p.LineHeight(p.SmallBold)), HAlign.Left, VAlign.Top);
            p.Text(p.LabelText(ThanShort(reference)), p.SmallBold, Tone(p, d), new RectangleF(hi.X, y + p.LineHeight(p.SmallBold) - 1, hi.Width, p.LineHeight(p.SmallBold)), HAlign.Left, VAlign.Top);
        }
        if (rows > 0 && times.Height > 0)
        {
            float cw = (times.Width - gap * (cols - 1)) / cols;
            int fit = Math.Min(fields.Count, cols * Math.Max(1, (int)((times.Height + gap + 0.5f) / (tileH + gap))));
            for (int i = 0; i < fit; i++)
            {
                var box = new RectangleF(times.X + i % cols * (cw + gap), times.Y + i / cols * (tileH + gap), cw, tileH);
                var (name, value, color) = FieldOf(p, v, fields[i], d, refLap);
                if (name.Length > 0) StatTile(p, box, name, value, valueFont, color);
                p.Item("fields", fields[i], box);
            }
            for (int i = fit; i < fields.Count; i++) p.Overflow?.Add(("fields", fields[i]));
        }
        else for (int i = 0; i < fields.Count; i++) p.Overflow?.Add(("fields", fields[i]));
        if (graph)
        {
            p.Region("bar", stack[1]);
            Graph(p, v, stack[1], trace, d, false);
        }
        if (sectors)
        {
            var row = RectangleF.FromLTRB(stack[2].X, stack[2].Y + 2 * k, stack[2].Right, stack[2].Bottom);
            p.Region("sectors", row);
            int n = _sectorCount;
            float sg = n > 8 ? 3 * k : gap, sw = (row.Width - sg * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                ref var s = ref _sectors[i];
                var cell = new RectangleF(row.X + i * (sw + sg), row.Y, sw, row.Height);
                string value = s.State == SectorState.Ahead ? RaceFormat.Missing : SectorValue(p, s, sectorFont, sw - 16 * k);
                BoardCellSmall(p, cell, PooledText.Number("S", i + 1), s.State == SectorState.Running, value, sectorFont, SectorTone(p, s), s.State == SectorState.Ahead ? null : s.Fill);
            }
        }
    }

    private static string SectorValue(HudPainter p, in SectorView s, Font font, float room)
    {
        string time = s.Time is { } t ? LapsWidget.SectorTime(t, s.State == SectorState.Running ? 1 : 2) : RaceFormat.Missing;
        string gap = RaceFormat.Gap(s.Delta, 2);
        string both = s.Delta is null ? time : PooledText.Concat(time, "  ", gap);
        if (p.Measure(both, font) <= room) return both;
        return s.Delta is null ? time : gap;
    }

    private static void BoardCellSmall(HudPainter p, RectangleF cell, string label, bool live, string value, Font font, Color color, Color? stripe)
    {
        float k = p.Density;
        p.Tile(cell);
        if (live) p.Outline(cell.Inflated(-0.75f, -0.75f), HudPalette.Alpha(p.P.Heading, 95), 1.5f, p.CornerRadius(4));
        var inner = cell.Inflated(-8 * k, -4 * k);
        float lh = p.LineHeight(p.Label);
        float y = inner.Y + Math.Max(0, (inner.Height - 3 * k - lh - p.LineHeight(font)) / 2);
        string caps = p.LabelText(label);
        p.Text(caps, p.Label, p.LabelColor, new RectangleF(inner.X, y, inner.Width, lh), HAlign.Left, VAlign.Center, false);
        if (live)
        {
            float lw = p.Measure(caps, p.Label);
            p.Text(" · NOW", p.Label, p.P.AccentText, new RectangleF(inner.X + lw, y, Math.Max(0, inner.Width - lw), lh), HAlign.Left, VAlign.Center);
        }
        p.Text(value, font, color, new RectangleF(inner.X, y + lh, inner.Width, p.LineHeight(font)), HAlign.Left, VAlign.Center);
        if (stripe is { } c)
        {
            var bar = new RectangleF(cell.X, cell.Bottom - 3 * k, cell.Width, 3 * k);
            var clip = p.ClipEnds(cell, p.CornerRadius(4), false, true);
            p.Glow(bar, c);
            p.Fill(bar, c);
            p.Unclip(clip);
        }
    }

    private (string Name, string Value, Color Color) FieldOf(HudPainter p, HudView v, string id, double? d, double? refLap)
    {
        var f = v.Frame;
        return id switch
        {
            "current" => ("This lap", RaceFormat.LapTime(f.LapCurrent, 1), p.P.Heading),
            "last" => ("Last lap", RaceFormat.LapTime(f.LapLast), LastColor(p, v)),
            "best" => ("Your best", RaceFormat.LapTime(f.LapBest), BestText(p)),
            "predicted" => ("Predicted", RaceFormat.LapTime(Predicted(d, refLap)), Tone(p, d)),
            "sessionBest" => ("Session best", RaceFormat.LapTime(FieldColumns.Fastest(f, null)?.Time), BestText(p)),
            "classBest" => (f.Session.Player?.ClassLabel is { Length: > 0 } pl ? PooledText.Concat("Best in ", pl) : "Best in class", RaceFormat.LapTime(FieldColumns.Fastest(f, f.Session.Player?.ClassId)?.Time), BestText(p)),
            "theoretical" => ("Optimal", RaceFormat.LapTime(LapMath.Theoretical(LapMath.BestSectors(v.Race.Laps.Laps, v.Race.Laps.SectorCount))), p.P.Heading),
            "consistency" => ("Consistency", RaceFormat.Spread(LapMath.Stats(v.Race.Laps.Laps, 5) is { Count: >= 3 } cs ? cs.Spread : null), p.P.Heading),
            "target" => ("To target", TargetText(v, d, refLap), Tone(p, TargetGap(v, d, refLap))),
            _ => ("", "", p.P.Heading),
        };
    }

    private void Ribbon(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        float k = p.Density, gap = 8 * k;
        FillSectors(p, v, reference, d, v.Race.Deltas.For(reference));
        var f = v.Frame;
        var valueFont = p.Font(17f, true);
        var segFont = p.Font(14f, true);
        float trackH = Math.Max(26 * k, p.LineHeight(segFont) + 6 * k), tileH = StatTileHeight(p, valueFont);
        bool titled = p.TitleRowShown;
        float deltaH = titled ? -1 : p.LineHeight(p.Bold);
        string words = d is null ? RaceFormat.Missing : PooledText.Concat(Seconds(d), " ", Than(reference));
        var body = Framed(p, "Lap ribbon", HeaderRight(v, d, reference, d is null ? To(reference) : Seconds(d)), d is null ? null : Tone(p, d),
            (titled ? 0 : deltaH + gap) + trackH + gap + tileH, 460 * k);
        Span<RectangleF> stack = stackalloc RectangleF[3];
        p.Arrange(v, "ribbon", body, false, gap, RibbonParts, stackalloc float[] { deltaH, trackH, tileH }, stack);
        if (!titled)
        {
            p.Region("delta", stack[0]);
            p.Text(words, p.Bold, Tone(p, d), stack[0], HAlign.Left, VAlign.Center);
        }
        var track = stack[1];
        p.Region("split", track);
        float radius = p.CornerRadius(5);
        p.Fill(track, p.Solid(p.Raised(0.06), 130), radius);
        var clip = p.ClipEnds(track, radius, true, true);
        float w = track.Width;
        float car = f.LapDistPct is { } at ? (float)Math.Clamp(at, 0, 1) : 0;
        float cx = track.X + car * w;
        for (int i = 0; i < _sectorCount; i++)
        {
            ref var s = ref _sectors[i];
            var seg = RectangleF.FromLTRB(track.X + s.Start * w, track.Y, track.X + s.End * w, track.Bottom);
            string text;
            var textColor = p.P.Faint;
            if (s.State == SectorState.Done)
            {
                p.LitFill(seg, HudPalette.Alpha(s.Fill, 220));
                textColor = HudPalette.On(s.Fill);
                text = RaceFormat.Gap(s.Delta, 2);
                if (s.Delta is null) text = RaceFormat.LapTime(s.Time, 1);
            }
            else if (s.State == SectorState.Running)
            {
                if (cx > seg.Left) p.LitFill(RectangleF.FromLTRB(seg.Left, seg.Top, Math.Min(cx, seg.Right), seg.Bottom), HudPalette.Alpha(s.Fill, 220));
                textColor = p.P.Heading;
                text = PooledText.Concat(PooledText.Number("S", i + 1), " ", RaceFormat.Gap(s.Delta, 2));
                if (p.Measure(text, segFont) + 6 * k > seg.Width) text = RaceFormat.Gap(s.Delta, 2);
            }
            else text = PooledText.Number("S", i + 1);
            if (text.Length > 0 && p.Measure(text, segFont) + 6 * k <= seg.Width) p.Text(text, segFont, textColor, seg, HAlign.Center, VAlign.Center, false);
        }
        var cut = HudPalette.Alpha(p.P.Bg, 140);
        for (int i = 1; i < _sectorCount; i++)
        {
            float x = track.X + _sectors[i].Start * w;
            p.Line(x, track.Y, x, track.Bottom, cut, 2 * k);
        }
        p.Unclip(clip);
        if (f.LapDistPct is not null)
        {
            var marker = new RectangleF(cx - 1.5f * k, track.Y - 2 * k, 3 * k, track.Height + 4 * k);
            p.Glow(marker, p.P.Heading, 1.5f * k);
            p.Fill(marker, p.P.Heading, 1.5f * k);
        }
        var stats = stack[2];
        Span<RectangleF> cells = stackalloc RectangleF[4];
        p.Arrange(v, "ribbonTimes", stats, true, 6 * k, RibbonTimesParts, stackalloc float[] { 0, 0, 0, 0 }, cells);
        StatTile(p, cells[0], "This lap", RaceFormat.LapTime(f.LapCurrent, 1), valueFont, p.P.Heading);
        StatTile(p, cells[1], "Predicted", RaceFormat.LapTime(Predicted(d, refLap)), valueFont, Tone(p, d));
        StatTile(p, cells[2], "Your best", RaceFormat.LapTime(f.LapBest), valueFont, BestText(p));
        StatTile(p, cells[3], "Last lap", RaceFormat.LapTime(f.LapLast), valueFont, LastColor(p, v));
    }

    private void Thin(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        float k = p.Density;
        var f = v.Frame;
        p.Panel();
        var area = p.Bounds.Inflated(-10 * k, -7 * k);
        var numFont = p.Font(20f, true);
        var predFont = p.Font(18f, true);
        string than = PooledText.Concat(Word(d), " ", Than(reference));
        string number = RaceFormat.Delta(d);
        bool words = v.Options.Bool("words"), predicted = v.Options.Bool("predicted");
        float predW = predicted ? p.Measure(p.LabelText("Predicted"), p.Label) + 6 * k + p.Measure("0:00.000", predFont) + 4 * k : 0;
        float lineH = p.LineHeight(numFont), barH = 6 * k, gap = 6 * k;
        p.Need(Math.Max(460 * k, p.Measure("+0.000", numFont) + (words ? 6 * k + p.Measure(than, p.SmallBold) : 0) + 16 * k + predW + 20 * k), lineH + gap + barH + 14 * k);
        float block = lineH + gap + barH;
        var stack = new RectangleF(area.X, area.Y + Math.Max(0, (area.Height - block) / 2), area.Width, block);
        var top = stack.Top(lineH, out _);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "thin", top, true, 16 * k, ThinParts, stackalloc float[] { 0, predicted ? predW : -1 }, parts);
        var left = parts[0];
        p.Region("delta", left);
        float nw = p.Measure(number, numFont);
        p.Text(number, numFont, Tone(p, d), new RectangleF(left.X, left.Y, nw + 2, left.Height), HAlign.Left, VAlign.Center, false);
        if (d is not null && words) p.Text(than, p.SmallBold, p.P.Text, RectangleF.FromLTRB(left.X + nw + 6 * k, left.Y + 2 * k, left.Right, left.Bottom), HAlign.Left, VAlign.Center);
        if (predicted)
        {
            var pr = parts[1];
            string pred = RaceFormat.LapTime(Predicted(d, refLap));
            float vw = p.Measure(pred, predFont), lw = p.Measure(p.LabelText("Predicted"), p.Label);
            float px = EdgeAlign(pr, top) == HAlign.Left ? pr.X : pr.Right - vw - lw - 6 * k;
            p.Text(p.LabelText("Predicted"), p.Label, p.LabelColor, new RectangleF(px, pr.Y + 2 * k, lw + 2, pr.Height), HAlign.Left, VAlign.Center, false);
            p.Text(pred, predFont, Tone(p, d), new RectangleF(px + lw + 6 * k, pr.Y, vw + 2, pr.Height), HAlign.Left, VAlign.Center, false);
        }
        var bar = new RectangleF(stack.X, stack.Bottom - barH, stack.Width, barH);
        p.Region("graph", bar);
        p.Bar(bar, f.LapDistPct ?? 0, d is null ? p.P.Accent : StateColor(p, d), HudPalette.Alpha(p.P.LineStrong, 90));
    }

    private void Pill(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        float k = p.Density;
        var b = p.Bounds;
        p.Panel();
        if (d is { } now)
        {
            var c = StateColor(p, d);
            var tint = new RectangleF(b.X, b.Y, b.Width * 0.75f, b.Height);
            var clip = p.ClipEnds(b, p.Look.Corner, true, true);
            p.Gradient(tint, HudPalette.Alpha(c, p.P.Dark ? 95 : 70), HudPalette.Alpha(c, 0));
            p.Unclip(clip);
        }
        var area = b.Inflated(-14 * k, -5 * k);
        string extra = v.Options.Choice("pill");
        var font = p.Font(30f, true);
        string than = Than(reference);
        float heroW = p.Measure("+0.000", font) + 8 * k + WordsWidth(p, than);
        float sideW = extra == "none" ? 0 : Math.Max(84 * k, Math.Max(p.Measure(p.LabelText("Predicted lap"), p.Label), p.Measure("0:00.000", p.Big)) + 4 * k);
        p.Need(Math.Max(sideW > 0 ? 360 * k : 260 * k, heroW + (sideW > 0 ? sideW + 14 * k : 0) + 28 * k), Math.Max(p.LineHeight(font), WordsHeight(p)) + 10 * k);
        bool side = sideW > 0 && area.Width >= sideW + 14 * k + p.Measure("+0.000", font);
        var numberBox = area;
        var sideBox = RectangleF.Empty;
        if (side)
        {
            Span<RectangleF> pillBoxes = stackalloc RectangleF[2];
            p.Arrange(v, "pill", area, true, 14 * k, PillParts, stackalloc float[] { 0, sideW }, pillBoxes);
            numberBox = pillBoxes[0];
            sideBox = pillBoxes[1];
        }
        p.Region("delta", numberBox);
        var fit = p.Fitting("+0.000", numberBox.Width, numberBox.Height + 4 * k, font, p.Big, p.Bold);
        Hero(p, numberBox, d, fit, v.Options.Bool("words") ? than : "", side ? HAlign.Left : HAlign.Center);
        if (!side) return;
        p.Region("pill", sideBox);
        var align = EdgeAlign(sideBox, area);
        if (extra == "target")
        {
            LabelValue(p, sideBox, "To target", TargetText(v, d, refLap), p.Big, Tone(p, TargetGap(v, d, refLap)), align);
            return;
        }
        if (extra == "predicted")
        {
            LabelValue(p, sideBox, "Predicted lap", RaceFormat.LapTime(Predicted(d, refLap)), p.Big, Tone(p, d), align);
            return;
        }
        float lh = p.LineHeight(p.Label) + 1;
        float sparkH = Math.Min(22 * k, Math.Max(0, sideBox.Height - lh - 2 * k));
        float y = sideBox.Y + Math.Max(0, (sideBox.Height - lh - 2 * k - sparkH) / 2);
        p.Text(p.LabelText("Last 10 " + Units.S), p.Label, p.LabelColor, new RectangleF(sideBox.X, y, sideBox.Width, lh), align, VAlign.Top);
        Spark(p, v, new RectangleF(sideBox.X, y + lh + 2 * k, sideBox.Width, sparkH), v.Race.Deltas.For(reference), d);
    }

    private void Spark(HudPainter p, HudView v, RectangleF r, DeltaTrace trace, double? d)
    {
        int count = trace.RecentCount;
        if (r.Height < 6) return;
        float mid = p.Snap(r.Y + r.Height / 2), half = r.Height / 2 - 1;
        p.Line(r.X, mid, r.Right, mid, HudPalette.Alpha(p.P.Heading, 70), 1);
        if (count < 2) return;
        double from = v.Now - 10;
        float most = 0.1f;
        for (int i = 0; i < count; i++)
        {
            var (t, value) = trace.Recent(i);
            if (t >= from) most = Math.Max(most, Math.Abs(value));
        }
        _line.Reset();
        bool open = false;
        float px = 0, py = 0;
        for (int i = 0; i < count; i++)
        {
            var (t, value) = trace.Recent(i);
            if (t < from) continue;
            float x = r.X + (float)Math.Clamp((t - from) / 10, 0, 1) * r.Width, y = mid - Math.Clamp(value / most, -1, 1) * half;
            if (!open) { _line.StartFigure(); open = true; }
            else _line.AddLine(px, py, x, y);
            px = x;
            py = y;
        }
        p.G.DrawPath(p.Pen(StateColor(p, d), 1.75f * p.Density), _line);
    }

    private void Compact(HudPainter p, HudView v, double? d, string reference)
    {
        float k = p.Density;
        p.Panel();
        var area = p.Bounds.Inflated(-12 * k, -10 * k);
        p.Region("delta", area);
        bool showBar = v.Options.Bool("bar"), words = v.Options.Bool("words");
        var wf = HeroWord(p);
        string than = v.Options.Bool("metres") && MetresText(v, d) is { Length: > 0 } away ? PooledText.Concat(away, " ", Ghost(reference)) : Than(reference);
        float wordH = words ? WordsHeight(p) : 0, barH = 6 * k, gap = 6 * k;
        float contentW = Math.Max(Math.Max(p.Measure("+00.000", p.Huge), 120 * k), p.Measure(than, p.Small)) + 8 * k;
        p.Need(Math.Max(200 * k, contentW + 24 * k), p.LineHeight(p.Huge) + (words ? gap + wordH : 0) + (showBar ? gap + barH : 0) + 20 * k);
        float numberH = Math.Max(0, area.Height - (words ? wordH + gap : 0) - (showBar ? barH + gap : 0));
        var font = p.Fitting("+00.00", area.Width, numberH, p.Font(Math.Clamp(numberH * 0.95f, 14, 44 * k), true), p.Huge, p.Big, p.Bold);
        float numberLine = p.LineHeight(font);
        float block = numberLine + (words ? gap + wordH : 0) + (showBar ? gap + barH : 0);
        float y = area.Y + Math.Max(0, (area.Height - block) / 2);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "compact", new RectangleF(area.X, y, area.Width, block), false, gap, CompactParts, stackalloc float[] { numberLine, words ? wordH : -1, showBar ? barH : -1 }, parts);
        p.Text(d is null ? RaceFormat.Missing : RaceFormat.Delta(d), font, Tone(p, d), parts[0], HAlign.Center, VAlign.Center, false);
        if (words)
        {
            var wb = parts[1];
            if (d is not null)
            {
                p.Text(p.LabelText(Word(d)), wf, Tone(p, d), new RectangleF(wb.X, wb.Y, wb.Width, p.LineHeight(wf)), HAlign.Center, VAlign.Top);
                p.Text(than, p.Small, p.P.Text, new RectangleF(wb.X, wb.Y + p.LineHeight(wf) - 2 * k, wb.Width, p.LineHeight(p.Small)), HAlign.Center, VAlign.Top);
            }
            else p.Text(than, p.Small, p.P.Muted, wb, HAlign.Center, VAlign.Center);
        }
        if (showBar)
        {
            var track = parts[2];
            p.Region("bar", track);
            p.Fill(track, HudPalette.Alpha(p.P.LineStrong, 90), p.CornerRadius(3));
            float mid = track.X + track.Width / 2;
            if (d is { } dv)
            {
                float len = (float)(Math.Clamp(dv / v.Options.Number("range"), -1, 1) * track.Width / 2);
                var fill = len < 0 ? new RectangleF(mid + len, track.Y, -len, track.Height) : new RectangleF(mid, track.Y, len, track.Height);
                var c = StateColor(p, d);
                p.Glow(fill, c, p.CornerRadius(3));
                p.Fill(fill, c, p.CornerRadius(3));
            }
            p.Line(mid, track.Y - 2 * k, mid, track.Bottom + 2 * k, HudPalette.Alpha(p.P.Heading, 160), 1.5f);
        }
    }

    private static Color LastColor(HudPainter p, HudView v)
    {
        var laps = v.Race.Laps.Laps;
        if (laps.Count == 0) return p.P.Heading;
        var last = laps[^1];
        return !last.Clean ? p.P.WarnText : v.Frame.LapBest is { } best && Math.Abs(last.Time - best) < 0.0005 ? BestText(p) : p.P.Heading;
    }
}

internal sealed partial class FuelWidget : HudWidget
{
    private static readonly HudChoice[] Figures =
    {
        new("level", "Fuel in the tank"), new("perlap", "Per lap (average)"), new("last", "Last lap"), new("pitexit", "Pit exit position", PitExitHelp),
        new("max", "Most on one lap"), new("laps", "Laps it lasts"), new("time", "Time it lasts"),
        new("tofinish", "Needed to the flag"), new("surplus", "Spare / short at the flag"), new("atflag", "Left at the flag (expected)"),
        new("add", "Add at the next stop"), new("stops", "Stops left"), new("window", "Pit window"), new("togo", "Laps to go"),
        new("trend", "Use trend", TrendHelp),
    };

    private static readonly HudChoice[] Parts =
    {
        new("gauge", "Laps of fuel and the tank", "Laps of fuel against laps to go with what that means in words, and the tank with a line for what you need to finish"),
        new("header", "Key figures", "A row of tiles: pit by lap, stops left, what to add… (Key figures shows)"),
        new("grid", "Use per lap", "A row per rate (this lap, average, most…) with what it means: per lap, laps, refuel, left at the flag"),
        new("laps", "Your recent laps", "A bar for the fuel each recent lap used, this lap last"),
        new("plan", "Plan state", "No stop, window open, pit needed… as a colored band"),
        new("figures", "Big figures", "Large numbers (Big figures shows)"),
        new("table", "Last / average / most table", "Columns of rates, rows of per lap, laps and refuel (Table columns / rows)"),
        new("save", "Fuel saving", "What each lap may use to make the flag with one stop fewer, what you use now and how much to save a lap. Green target = you've already done a lap that frugal. With no stop needed: the spare per lap"),
        new("shape", "Tank shape", "The fuel level inside a shape (Shape picks it), with a line for what you need to finish"),
        new("needle", "E to F gauge", "A fuel needle from empty to full with the low fuel zone in red and a mark for what you need to finish"),
        new("stint", "Stint blocks", "The laps to go as blocks: lit for the laps the fuel lasts, the pit window shaded"),
        new("light", "Make it light", "A red, amber or green light for whether you'll reach the flag"),
        new("window", "Pit window bar", "The laps to the flag as a bar with the earliest and latest lap you can stop and still make it on fuel"),
        new("pittime", "Pit stop time", "What a stop now costs, split into the pit lane, fuel and tires, from what's been measured at this track in this car"),
    };

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Columns("parts", "Sections", "gauge,header,grid", Parts)
            with { Help = "The blocks the widget is built of, top to bottom; each one's figures are picked below it" },
        HudOption.Columns("head", "Key figures", "pitby,stops,add,thislap",
            new HudChoice("togo", "Laps to go", "Colored by how sure the estimate is"), new HudChoice("nextpit", "Next pit lap", "The lap the pit window opens (one stop then reaches the flag)"),
            new HudChoice("pitby", "Pit by lap", "The last lap before the tank runs dry"), new HudChoice("stops", "Stops left"),
            new HudChoice("add", "Add at the next stop"), new HudChoice("level", "Fuel in the tank"), new HudChoice("thislap", "Used this lap"),
            new HudChoice("pitexit", "Pit exit position", PitExitHelp), new HudChoice("pitplaces", "Places lost at a stop", "How many places a stop now would cost or gain in your class"),
            new HudChoice("pitloss", "Time in the pits", "What a stop now would cost: the pit lane plus the service"),
            new HudChoice("target", "Target a lap", "What a lap may use to finish with one stop fewer (none if you'd stop once). Green: you've done a lap that frugal"),
            new HudChoice("vstarget", "This lap against the target", "What this lap is using against the target a lap. Green: on target"),
            new HudChoice("trend", "Use trend", TrendHelp)),
        HudOption.Columns("gridRows", "Rows", "curr,avg,max,min",
            new HudChoice("curr", "This lap", "Projected from what this lap has used so far"), new HudChoice("avg", "Average", "The rate the plan uses (clean, green laps)"),
            new HudChoice("avgN", "Average of the last laps", "Plain average of your last clean laps (Laps in the average)"),
            new HudChoice("max", "Most on one lap"), new HudChoice("min", "Least on one lap"), new HudChoice("last", "Last lap")),
        HudOption.Columns("gridCols", "Columns", "use,laps,finish",
            new HudChoice("use", "Per lap"), new HudChoice("laps", "Laps it lasts"), new HudChoice("refuel", "Refuel to the flag", "What to add, in total, to reach the flag at that rate (with the plan's reserve)"),
            new HudChoice("finish", "Left at the flag", "Fuel in the tank at the flag at that rate, without stopping (negative = short)")),
        HudOption.Int("avgLaps", "Laps in the average", 5, 3, 10),
        HudOption.Choice("tankShape", "Shape", "tank", new HudChoice("tank", "Tank"), new HudChoice("can", "Jerry can"), new HudChoice("drop", "Drop"), new HudChoice("battery", "Battery")),
        HudOption.Bool("statusEdge", "Status border", false, "Green: enough to the flag. Amber: a stop to come. Red: under the low-fuel alert's laps"),
        HudOption.Bool("title", "Title row", true, "“Fuel” with the lap and what a lap uses"),
        HudOption.Bool("verdict", "Verdict", true, "Makes the flag, right on the limit or short, as a colored band"),
        HudOption.Bool("tankCaption", "Tank line", true, "The tank amount and what you need to finish, under the tank bar"),
        HudOption.Columns("top", "Big figures", "level,laps,togo,perlap", Figures),
        HudOption.Columns("cols", "Table columns", "last,avg,max",
            new HudChoice("last", "Last lap"), new HudChoice("avg", "Average", "The rate the plan uses (clean, green laps)"), new HudChoice("max", "Most on one lap")),
        HudOption.Columns("rows", "Table rows", "perlap,laps,refuel",
            new HudChoice("perlap", "Per lap"), new HudChoice("laps", "Laps it lasts"), new HudChoice("refuel", "Refuel to the flag", "What to add, in total, to reach the flag at that rate (with the plan's reserve)")),
        HudOption.Choice("lead", "Big number", "laps", new HudChoice("laps", "Laps of fuel", "Laps of fuel against laps to go"),
            new HudChoice("fuel", "Fuel in the tank", "Fuel in the tank against what you need to the flag; the laps move under the bar")),
        HudOption.Choice("barColors", "Bar color", "plan", new HudChoice("plan", "By the plan", "Green when you make the flag, amber when a stop is needed"),
            new HudChoice("laps", "By laps of fuel left", "Green, then amber and red below the laps you set")),
        HudOption.Number("barAmber", "Amber below", 5, 1, 30, 0.5, "laps"),
        HudOption.Number("barRed", "Red below", 2, 0.5, 30, 0.5, "laps"),
        HudOption.Bool("saveLine", "Save target line", false, "A line across the bars at what a lap may use to make the flag, with one stop fewer when a stop is needed. Bars under it turn green"),
        HudOption.Bool("trendArrow", "Trend arrow in the title", false, "Down: your last laps used less than the average. Up: more"),
        HudOption.Int("trendLaps", "Laps in the trend", 3, 2, 6),
    };

    private const string TrendHelp = "Your last laps against the average: green arrow down when you're saving, amber up when you're using more";

    private const string PitExitHelp = "Where a stop now would put you in your class (or your league tier, set on the Fuel tab), with the fuel and tires set in your pit menu, and the places that gains or loses. ≈ until the pit lane, fill rate and tire change time are learned for this track and car; gray under caution";

    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    private static (string Value, Color Color) PitExitValue(HudPainter p, HudView v)
    {
        var (pos, posColor, change, _) = PitExitParts(p, v);
        return (change.Length == 0 ? pos : PooledText.Concat(pos, " ", change), posColor);
    }

    private static (string Pos, Color PosColor, string Change, Color ChangeColor) PitExitParts(HudPainter p, HudView v)
    {
        var x = v.Race.PitExit;
        if (x is not { Valid: true }) return (v.Frame.OnPitRoad ? "In pit" : RaceFormat.Missing, p.P.Faint, "", p.P.Faint);
        string pos = PooledText.Number("P", x.ProjectedClassPos);
        if (!x.Calibrated) pos = RaceFormat.About(pos);
        int change = x.CurrentClassPos - x.ProjectedClassPos;
        string gained = change == 0 ? "" : PooledText.Concat(change > 0 ? "+" : "−", PooledText.Number("", Math.Abs(change)));
        var changeColor = x.Unreliable ? p.P.Faint : change > 0 ? p.P.GoodText : p.P.DangerText;
        return (pos, x.Unreliable ? p.P.Faint : p.P.Heading, gained, changeColor);
    }

    private static void DrawPitExit(HudPainter p, HudView v, RectangleF box, HAlign align, Font? font = null)
    {
        var f = font ?? p.Bold;
        var (pos, posColor, change, changeColor) = PitExitParts(p, v);
        if (change.Length == 0) { p.Number(pos, f, posColor, box, align, VAlign.Center); return; }
        float gap = 5 * p.Density, pw = p.Measure(pos, f), cw = p.Measure(change, p.SmallBold), total = pw + gap + cw;
        if (total > box.Width) { p.Text(pos, f, posColor, box, align, VAlign.Center); return; }
        float x = align switch { HAlign.Right => box.Right - total, HAlign.Center => box.X + (box.Width - total) / 2, _ => box.X };
        p.Text(pos, f, posColor, new RectangleF(x, box.Y, pw + 1, box.Height), HAlign.Left, VAlign.Center, false);
        float lh = p.LineHeight(p.SmallBold), drop = p.LineHeight(f) - lh;
        var cb = new RectangleF(x + pw + gap, box.Y + box.Height / 2 + p.LineHeight(f) / 2 - lh - drop * 0.22f, cw + 1, lh);
        p.Text(change, p.SmallBold, changeColor, cb, HAlign.Left, VAlign.Top, false);
    }

    private readonly List<(string Id, string Label, string Value, Color? Color)> _top = new();

    internal const float WidgetMin = 450;

    private readonly List<string> _shown = new();
    private readonly List<(string Label, string Value, Color Color, bool Dot, float Natural)> _head = new();
    private readonly List<float> _heights = new();

    private enum Status { Safe, Caution, Danger }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Fuel")) return;
        var f = v.Frame;
        var r = v.Race;
        var plan = r.Fuel;
        var estimate = r.FuelData.Estimate;
        int measured = estimate.UsedLapCount;
        float pad = 10 * p.Density, partPad = 7 * p.Density, gap = partPad * 2 + p.PieceGap;
        var bounds = p.Bounds;
        float top = 0;
        bool title = v.Options.Bool("title") && p.TitleRowShown, below = title && p.TitleBelow;
        string titleRight = TitleRight(v, plan, measured);
        float foot = below ? p.PillHeight + p.PieceGap : 0;
        if (title && !below) top = p.PillHeight + p.PieceGap;
        if (f.Fuel is not { } level || r.FuelData.EnergyUnits)
        {
            var body = new RectangleF(0, top, bounds.Width, bounds.Height - top - foot);
            var all = new RectangleF(0, 0, bounds.Width, bounds.Height);
            p.TitledPanel(all, title ? Strip(p, all, below) : RectangleF.Empty);
            if (title) TitleStrip(p, v, all, titleRight, below);
            p.Text(r.FuelData.EnergyUnits ? "This car reports energy (kWh), not fuel" : "This car doesn't report fuel", p.Small, p.P.Faint, body.Inflated(-pad, -pad), HAlign.Center, VAlign.Center);
            return;
        }
        double lowLaps = r.Alerts.Threshold("fuel.low");
        var status = StatusOf(plan, lowLaps);
        Color? edge = v.Options.Bool("statusEdge") ? HudPalette.Alpha(status switch { Status.Danger => p.P.Danger, Status.Caution => p.P.Warn, _ => p.P.Good }, 170) : null;
        var parts = v.Options.Columns("parts");
        _shown.Clear();
        _heights.Clear();
        p.NeedWidth(WidgetMin * p.Density);
        foreach (var part in parts)
        {
            if (Height(part, p, v) <= 0) continue;
            _shown.Add(part);
            _heights.Add(Natural(part, p, v));
        }
        float naturalH = top + foot + partPad * 2;
        for (int i = 0; i < _heights.Count; i++) naturalH += _heights[i] + (i > 0 ? gap : 0);
        p.Need(WidgetMin * p.Density, naturalH);
        float edgeTop = float.NaN, edgeBottom = 0;
        var area = new RectangleF(pad, top + partPad, bounds.Width - pad * 2, bounds.Height - top - foot - partPad * 2);
        int last = _shown.Count - 1;
        _boxes.Clear();
        for (int i = 0; i < _shown.Count; i++)
        {
            string part = _shown[i];
            if (area.Height < Height(part, p, v) - 0.5f)
            {
                for (int k = i; k < _shown.Count; k++) p.Overflow?.Add(("parts", _shown[k]));
                break;
            }
            float h = i == last && part is "grid" or "table" ? area.Height : Math.Min(area.Height, _heights[i]);
            _boxes.Add(area.Top(h, out area));
            area = new RectangleF(area.X, area.Y + gap, area.Width, Math.Max(0, area.Height - gap));
        }
        float panelBottom = _boxes.Count == 0 ? top + foot : _boxes.Count - 1 == last ? bounds.Height : _boxes[^1].Bottom + partPad + foot;
        var whole = new RectangleF(0, 0, bounds.Width, Math.Max(panelBottom, title ? p.PillHeight : 0));
        p.TitledPanel(whole, title ? Strip(p, whole, below) : RectangleF.Empty);
        if (title) TitleStrip(p, v, whole, titleRight, below);
        for (int i = 0; i < _boxes.Count; i++)
        {
            string part = _shown[i];
            var box = _boxes[i];
            p.Item("parts", part, box);
            float pieceTop = box.Y - partPad, pieceBottom = i == last ? bounds.Height - foot : box.Bottom + partPad;
            if (i > 0 || (title && !below)) p.Seam(whole, pieceTop);
            edgeTop = float.IsNaN(edgeTop) ? pieceTop : Math.Min(edgeTop, pieceTop);
            edgeBottom = Math.Max(edgeBottom, pieceBottom);
            switch (part)
            {
                case "header": HeaderLine(p, v, box, level, plan); break;
                case "gauge": Gauge(p, v, box, level, plan, measured); break;
                case "grid": Grid(p, v, box, level, plan); break;
                case "laps": LapsPart(p, v, box, plan); break;
                case "plan": PlanBand(p, v, box, plan, measured); break;
                case "figures": Figures_(p, v, box, plan, lowLaps); break;
                case "table": TablePart(p, v, box, level, plan); break;
                case "save": SavePart(p, v, box, level, plan); break;
                case "shape": ShapePart(p, v, box, level, plan, lowLaps); break;
                case "needle": NeedlePart(p, v, box, level, plan, lowLaps); break;
                case "stint": StintPart(p, v, box, plan); break;
                case "light": LightPart(p, v, box, level, plan, measured); break;
                case "window": PitWindowPart(p, v, box, plan); break;
                case "pittime": PitTimePart(p, v, box); break;
            }
        }
        if (edge is { } edgeColor && !float.IsNaN(edgeTop)) p.Outline(new RectangleF(0, edgeTop, bounds.Width, edgeBottom - edgeTop).Inflated(-1, -1), edgeColor, 2, p.CornerRadius(4));
    }

    private readonly List<RectangleF> _boxes = new();

    private static string TitleRight(HudView v, FuelPlan? plan, int measured)
    {
        double? perLap = plan?.PerLap ?? v.Race.FuelPerLap;
        if (measured == 0 || perLap is not { } pl) return "measuring…";
        string rate = PooledText.Concat(Fuel1(pl, v.FuelUnits, "0.00"), " a lap");
        return v.Frame.Lap is { } lap ? PooledText.Concat(PooledText.Number("Lap ", lap), " · ", rate) : rate;
    }

    private static string Fuel1(double litres, Config.HudUnits u, string format = "0.0") =>
        PooledText.Number("", RaceFormat.FuelValue(litres, u), format, Inv, u == Config.HudUnits.Imperial ? " " + Units.Gal : " " + Units.L);

    private static RectangleF Strip(HudPainter p, RectangleF whole, bool below) =>
        new(0, below ? whole.Bottom - p.PillHeight : 0, whole.Width, p.PillHeight);

    private static void TitleStrip(HudPainter p, HudView v, RectangleF whole, string right, bool below)
    {
        var r = v.Race;
        var strip = Strip(p, whole, below);
        p.TitleText(strip, "Fuel", r.FuelData.EnergyUnits ? "" : right);
        if (!r.FuelData.EnergyUnits && v.Options.Bool("trendArrow")) TitleArrow(p, v, strip, right);
        if (below) p.Seam(whole, strip.Y);
        p.Region("title", strip);
    }

    private static Status StatusOf(FuelPlan? plan, double lowLaps)
    {
        if (plan is null) return Status.Safe;
        if (plan.LapsOfFuel < lowLaps) return Status.Danger;
        if (plan.LapsToGo is null) return plan.LapsOfFuel < lowLaps * 2 ? Status.Caution : Status.Safe;
        return plan.Stops == 0 ? Status.Safe : Status.Caution;
    }

    private float Natural(string part, HudPainter p, HudView v) => part switch
    {
        "grid" => HeadHeight(p) + GridHeadH(p) + v.Options.Columns("gridRows").Count * GridRowH(p),
        "table" => HeadHeight(p) + p.LineHeight(p.Label) + 4 + v.Options.Columns("rows").Count * (p.LineHeight(p.Bold) + 5 * p.Density + 2),
        _ => Height(part, p, v),
    };

    private static float GridHeadH(HudPainter p) => p.LineHeight(p.Label) + 6 * p.Density;

    private static float GridRowH(HudPainter p) => p.LineHeight(p.Font(15f, true)) + 8 * p.Density;

    private static Font TileFont(HudPainter p) => p.Font(19f, true);

    private static float TileHeight(HudPainter p) => p.LineHeight(TileFont(p)) + p.LineHeight(p.Label) + 10 * p.Density;

    private static Font HeroFont(HudPainter p) => p.Font(44f, true);

    private static Font VsFont(HudPainter p) => p.Font(28f, true);

    private static float VerdictHeight(HudPainter p) => p.LineHeight(p.Font(16f, true)) + 10 * p.Density;

    private float Height(string part, HudPainter p, HudView v) => part switch
    {
        "header" => TileHeight(p),
        "gauge" => p.LineHeight(HeroFont(p)) + p.LineHeight(p.Label) + 2 * p.Density + (v.Options.Bool("verdict") ? 8 * p.Density + VerdictHeight(p) : 0) + 10 * p.Density + 12 * p.Density
            + (v.Options.Bool("tankCaption") ? 5 * p.Density + p.LineHeight(p.Small) : 0),
        "grid" => v.Options.Columns("gridRows").Count == 0 || v.Options.Columns("gridCols").Count == 0 ? 0
            : HeadHeight(p) + GridHeadH(p) + Math.Min(2, v.Options.Columns("gridRows").Count) * GridRowH(p),
        "laps" => HeadHeight(p) + 44 * p.Density + p.LineHeight(p.Tiny) + 4 * p.Density,
        "plan" => p.LineHeight(p.Bold) + 8 * p.Density,
        "save" => HeadHeight(p) + TileHeight(p) + 8 * p.Density + 8 * p.Density + 5 * p.Density + p.LineHeight(p.Small),
        "figures" => FigureRows(p, v) is var (_, rows) && rows > 0 ? HeadHeight(p) + rows * FigureRowHeight(p) : 0,
        "table" => v.Options.Columns("cols").Count == 0 || v.Options.Columns("rows").Count == 0 ? 0
            : HeadHeight(p) + p.LineHeight(p.Label) + 4 + (p.LineHeight(p.Bold) + 5 * p.Density + 2),
        "shape" => HeadHeight(p) + 132 * p.Density,
        "needle" => HeadHeight(p) + 112 * p.Density + p.LineHeight(p.Bold),
        "stint" => HeadHeight(p) + 24 * p.Density + 4 * p.Density + p.LineHeight(p.Tiny) + 5 * p.Density + p.LineHeight(p.Small),
        "light" => Math.Max(40 * p.Density, p.LineHeight(p.Bold) + p.LineHeight(p.Small) + 10 * p.Density),
        "window" => PitWindowHeight(p),
        "pittime" => PitTimeHeight(p),
        _ => 0,
    };

    private static void Gauge(HudPainter p, HudView v, RectangleF box, double level, FuelPlan? plan, int measured)
    {
        var u = v.FuelUnits;
        var r = v.Race;
        var f = v.Frame;
        float k = p.Density;
        var hero = HeroFont(p);
        var vs = VsFont(p);
        double? perLap = plan?.PerLap ?? r.FuelPerLap;
        double? lapsOfFuel = plan?.LapsOfFuel ?? (perLap is > 0 and var pl ? level / pl : null);
        double? togo = plan?.LapsToGo ?? (f.SessionKind == SessionKind.Race ? r.LapsToGo(f) : null);
        float labelH = p.LineHeight(p.Label);
        float numberH = p.LineHeight(hero);
        var top = box.Top(numberH + labelH + 2 * k, out var rest);
        bool fuelFirst = v.Options.Choice("lead") == "fuel";
        string fuelLaps = lapsOfFuel is { } lf ? PooledText.Number("", lf, "0.0", Inv) : RaceFormat.Missing;
        p.Text(fuelFirst ? Fuel1(level, u) : fuelLaps, hero, p.P.Heading, new RectangleF(top.X, top.Y, top.Width * 0.6f, numberH), HAlign.Left, VAlign.Bottom, false);
        p.Text(p.LabelText(fuelFirst ? "In the tank" : "Laps of fuel"), p.Label, p.LabelColor, new RectangleF(top.X, top.Bottom - labelH, top.Width * 0.6f, labelH), HAlign.Left, VAlign.Top);
        string toGo = togo is { } t ? PooledText.Number("", t, "0.0", Inv) : RaceFormat.Missing;
        if (togo is not null && plan is not null && (plan.Reliability == EstimateReliability.Moderate || plan.LapsToGoForecast)) toGo = RaceFormat.About(toGo);
        if (fuelFirst) toGo = plan?.ToFinish is { } toFlag ? Fuel1(toFlag, u) : RaceFormat.Missing;
        p.Text(toGo, vs, p.P.Text, new RectangleF(top.X + top.Width * 0.4f, top.Y, top.Width * 0.6f, numberH), HAlign.Right, VAlign.Bottom, false);
        p.Text(p.LabelText(fuelFirst ? "Needed to the flag" : "Laps to go"), p.Label, p.LabelColor, new RectangleF(top.X + top.Width * 0.4f, top.Bottom - labelH, top.Width * 0.6f, labelH), HAlign.Right, VAlign.Top);

        var (tone, text, value) = Verdict(p, v, plan, level, lapsOfFuel, togo, measured);
        if (v.Options.Bool("verdict"))
        {
            rest = RectangleF.FromLTRB(rest.X, rest.Y + 8 * k, rest.Right, rest.Bottom);
            var band = rest.Top(VerdictHeight(p), out rest);
            var toneText = tone == p.P.Good ? p.P.GoodText : tone == p.P.Warn ? p.P.WarnText : tone == p.P.Danger ? p.P.DangerText : p.P.Text;
            var soft = tone == p.P.Good ? p.P.GoodSoft : tone == p.P.Warn ? p.P.WarnSoft : tone == p.P.Danger ? p.P.DangerSoft : p.Raised(0.08);
            p.Fill(band, p.Solid(HudPalette.Mix(p.PanelColor, HudPalette.Alpha(soft, 255), 0.55), 200), p.CornerRadius(4));
            p.Fill(new RectangleF(band.X, band.Y, 3 * k, band.Height), tone);
            var bi = band.Inflated(-10 * k, 0);
            var valueFont = p.Font(16f, true);
            float vw = value.Length > 0 ? p.Measure(value, valueFont) + 4 * k : 0;
            p.Text(text, p.Bold, toneText, RectangleF.FromLTRB(bi.X + 2 * k, bi.Y, bi.Right - vw - 6 * k, bi.Bottom), HAlign.Left, VAlign.Center);
            if (vw > 0) p.Text(value, valueFont, toneText, new RectangleF(bi.Right - vw, bi.Y, vw, bi.Height), HAlign.Right, VAlign.Center, false);
        }

        rest = RectangleF.FromLTRB(rest.X, rest.Y + 10 * k, rest.Right, rest.Bottom);
        var track = new RectangleF(rest.X, rest.Y, rest.Width, 12 * k);
        var caption = new RectangleF(rest.X, track.Bottom + 5 * k, rest.Width, p.LineHeight(p.Small));
        double? need = plan?.ToFinish is > 0 and var tf ? tf : null;
        bool ok = tone == p.P.Good || tone != p.P.Warn && tone != p.P.Danger;
        if (r.Tank is { } tank && tank > 0)
        {
            var fillColor = BarFill(p, v, lapsOfFuel, ok ? p.P.Good : p.P.Warn);
            var trackColor = HudPalette.Alpha(p.P.LineStrong, 90);
            float radius = p.CornerRadius(6);
            float lw = (float)Math.Clamp(level / tank, 0, 1) * track.Width;
            p.Fill(track, trackColor, radius);
            if (lw > 0.5f)
            {
                var lit = new RectangleF(track.X, track.Y, lw, track.Height);
                p.Glow(lit, fillColor, radius);
                p.LitFill(lit, fillColor, radius);
            }
            if (need is { } want)
            {
                float nx = track.X + (float)Math.Clamp(want / tank, 0, 0.995) * track.Width;
                var marker = new RectangleF(nx - 1 * k, track.Y - 4 * k, 2 * k, track.Height + 8 * k);
                p.Glow(marker, p.P.Heading, 1);
                p.Fill(marker, p.P.Heading, 1);
            }
        }
        else p.Fill(track, HudPalette.Alpha(p.P.LineStrong, 90), p.CornerRadius(6));
        if (!v.Options.Bool("tankCaption")) return;
        string tankLabel = fuelFirst ? "Lasts " : "Tank ";
        string tankValue = fuelFirst ? lapsOfFuel is { } lasts ? PooledText.Number("", lasts, "0.0", Inv, " laps") : RaceFormat.Missing : Fuel1(level, u, "0.00");
        Caption(p, caption, tankLabel, tankValue, HAlign.Left);
        if (need is not { } n) return;
        string needValue = Fuel1(n, u);
        float room = caption.Width - CaptionWidth(p, tankLabel, tankValue) - 12 * k;
        string longLabel = fuelFirst ? "White line = to finish " : "White line = enough to finish ";
        if (CaptionWidth(p, longLabel, needValue) <= room) Caption(p, caption, longLabel, needValue, HAlign.Right);
        else if (CaptionWidth(p, "To finish ", needValue) <= room) Caption(p, caption, "To finish ", needValue, HAlign.Right);
    }

    private static float CaptionWidth(HudPainter p, string lead, string value) => p.Measure(lead, p.Small) + p.Measure(value, p.SmallBold);

    private static void Caption(HudPainter p, RectangleF row, string lead, string value, HAlign align)
    {
        var bold = p.SmallBold;
        float lw = p.Measure(lead, p.Small), vw = p.Measure(value, bold);
        float x = align == HAlign.Right ? row.Right - lw - vw : row.X;
        p.Text(lead, p.Small, p.LabelColor, new RectangleF(x, row.Y, lw + 1, row.Height), HAlign.Left, VAlign.Center, false);
        p.Text(value, bold, p.P.Heading, new RectangleF(x + lw, row.Y, vw + 2, row.Height), HAlign.Left, VAlign.Center, false);
    }

    private static (Color Tone, string Text, string Value) Verdict(HudPainter p, HudView v, FuelPlan? plan, double level, double? lapsOfFuel, double? togo, int measured)
    {
        var u = v.FuelUnits;
        if (plan is null || lapsOfFuel is null) return (p.P.Muted, "Measuring fuel use", measured == 0 ? "after 1 clean lap" : "…");
        if (togo is not { } tg) return (p.P.Muted, "No finish to plan for", PooledText.Concat(Fuel1(plan.PerLap, u, "0.00"), " a lap"));
        double spare = lapsOfFuel.Value - tg;
        double? add = plan.AddAtNextStop ?? (plan.ToFinish is { } need && need > level ? need - level : null);
        string adding = add is > 0 and var a ? PooledText.Concat("add ", Fuel1(a, u)) : "";
        if (plan.Stops is 0 && spare >= 0.3) return (p.P.Good, "Makes the flag", PooledText.Number("", spare, "0.0", Inv, " laps spare"));
        if (spare > -0.3 && plan.Stops is null or <= 1) return (p.P.Warn, "Right on the limit", adding.Length > 0 ? adding : PooledText.Number("", Math.Max(0, spare), "0.0", Inv, " laps spare"));
        string text = plan.Stops is > 1 and var s ? PooledText.Number("Short of the flag: ", s, " stops needed") : "Short of the flag: stop needed";
        return (p.P.Danger, text, adding);
    }

    private static void SavePart(HudPainter p, HudView v, RectangleF box, double level, FuelPlan? plan)
    {
        var u = v.FuelUnits;
        float k = p.Density;
        var target = FuelSave.Target(plan, level, v.Race.Tank, RowRate("min", v, plan).Rate);
        if (target is not { } t)
        {
            p.Text("Shows once the plan has laps to go and a tank size", p.Small, p.P.Faint, box, HAlign.Center, VAlign.Center);
            return;
        }
        string title = t.Spare ? "No stop needed" : t.StopsNow == 1 ? "To skip the stop" : PooledText.Concat("To finish with ", RaceFormat.Count(t.StopsNow - 1, "stop"));
        var cells = SectionHead(p, box, title, t.Save > 0 ? "Lift a little at every corner" : "No saving needed");
        var tiles = cells.Top(TileHeight(p), out var rest);
        float tileGap = 6 * k, cw = (tiles.Width - tileGap * 2) / 3;
        var targetColor = t.Spare || t.Proven ? p.P.GoodText : p.P.WarnText;
        double save = t.Save;
        FigureTile(p, new RectangleF(tiles.X, tiles.Y, cw, tiles.Height), "Target a lap", RaceFormat.Fuel(t.Target, u), targetColor);
        FigureTile(p, new RectangleF(tiles.X + cw + tileGap, tiles.Y, cw, tiles.Height), "You use", RaceFormat.Fuel(t.PerLap, u), p.P.Heading);
        FigureTile(p, new RectangleF(tiles.X + (cw + tileGap) * 2, tiles.Y, cw, tiles.Height), save > 0 ? "Save a lap" : "Spare a lap", RaceFormat.Fuel(Math.Abs(save), u),
            save > 0.15 ? p.P.DangerText : save > 0 ? p.P.WarnText : p.P.GoodText);
        var track = new RectangleF(rest.X, rest.Y + 8 * k, rest.Width, 8 * k);
        double scale = Math.Max(t.PerLap, t.Target) * 1.2;
        if (scale <= 0) return;
        var fill = save > 0 ? p.P.Warn : p.P.Good;
        p.Bar(track, t.PerLap / scale, fill, HudPalette.Alpha(p.P.LineStrong, 90));
        float nx = track.X + (float)Math.Clamp(t.Target / scale, 0, 0.995) * track.Width;
        var marker = new RectangleF(nx - 1 * k, track.Y - 4 * k, 2 * k, track.Height + 8 * k);
        p.Glow(marker, p.P.Heading, 1);
        p.Fill(marker, p.P.Heading, 1);
        var caption = new RectangleF(rest.X, track.Bottom + 5 * k, rest.Width, p.LineHeight(p.Small));
        p.Text("Your average this stint", p.Small, p.LabelColor, caption, HAlign.Left, VAlign.Center);
        p.Text("White line = target", p.Small, p.LabelColor, caption, HAlign.Right, VAlign.Center);
    }

    private static void FigureTile(HudPainter p, RectangleF c, string label, string value, Color color, string? id = null, HudView? v = null)
    {
        float k = p.Density;
        p.Tile(c);
        var inner = c.Inflated(-8 * k, -5 * k);
        var font = TileFont(p);
        var vb = new RectangleF(inner.X, inner.Y, inner.Width, p.LineHeight(font));
        if (id == "pitexit" && v is not null) DrawPitExit(p, v, vb, HAlign.Left, font);
        else p.Number(value, font, color, vb, HAlign.Left, VAlign.Center);
        p.Text(p.LabelText(label), p.Label, p.LabelColor, new RectangleF(inner.X, inner.Bottom - p.LineHeight(p.Label), inner.Width, p.LineHeight(p.Label)), HAlign.Left, VAlign.Top);
    }

    private void HeaderLine(HudPainter p, HudView v, RectangleF box, double level, FuelPlan? plan)
    {
        var f = v.Frame;
        var u = v.FuelUnits;
        var ids = v.Options.Columns("head");
        if (ids.Count == 0) return;
        _head.Clear();
        var font = TileFont(p);
        for (int i = 0; i < ids.Count; i++)
        {
            Color color = p.P.Heading;
            string label, value;
            switch (ids[i])
            {
                case "togo":
                    label = "Laps to go";
                    double? togo = plan?.LapsToGo ?? (f.SessionKind == SessionKind.Race ? v.Race.LapsToGo(f) : null);
                    value = togo is { } t ? PooledText.Number("", t, "0.0", Inv) : RaceFormat.Missing;
                    if (togo is not null && plan is not null)
                    {
                        color = plan.Reliability switch { EstimateReliability.High => p.P.GoodText, EstimateReliability.Moderate => p.P.WarnText, _ => p.P.DangerText };
                        if (plan.Reliability == EstimateReliability.Moderate || plan.LapsToGoForecast) value = RaceFormat.About(value);
                    }
                    break;
                case "nextpit":
                    label = "Next pit";
                    value = plan?.Stops switch
                    {
                        0 => "None",
                        > 0 when plan.WindowOpensIn is { } o && f.Lap is { } lap => o <= 0 ? "Now" : PooledText.Number("L", lap + (int)Math.Ceiling(o)),
                        _ => RaceFormat.Missing,
                    };
                    if (plan is { Stops: 0 }) color = p.P.GoodText;
                    else if (plan is { Stops: > 0 }) color = p.P.WarnText;
                    break;
                case "pitby":
                    label = "Pit by lap";
                    value = plan is { Stops: 0 } ? "None" : plan is not null && f.Lap is { } now ? PooledText.Number("L", now + (int)Math.Floor(plan.LapsOfFuel)) : RaceFormat.Missing;
                    color = plan is { Stops: 0 } ? p.P.GoodText : plan is not null ? p.P.WarnText : p.P.Heading;
                    break;
                case "stops":
                    label = "Stops left";
                    value = plan?.Stops is { } st ? PooledText.Number("", st) : RaceFormat.Missing;
                    break;
                case "add":
                    label = "Add at stop";
                    value = plan?.Stops is 0 ? RaceFormat.Missing : plan?.AddAtNextStop is { } add ? Fuel1(add, u) : RaceFormat.Missing;
                    break;
                case "thislap":
                    label = "This lap";
                    value = v.Race.FuelThisLap is { } used ? RaceFormat.Fuel(used, u) : RaceFormat.Missing;
                    break;
                case "pitexit":
                    label = "Rejoin in class";
                    (value, color) = PitExitValue(p, v);
                    break;
                case "pitplaces":
                    var x = v.Race.PitExit;
                    int change = x is { Valid: true } ? x.CurrentClassPos - x.ProjectedClassPos : 0;
                    label = change > 0 ? "Places gained" : "Places lost";
                    value = x is not { Valid: true } ? RaceFormat.Missing : change == 0 ? "0" : PooledText.Concat(change > 0 ? "+" : "−", PooledText.Number("", Math.Abs(change)));
                    color = x is not { Valid: true } || x.Unreliable ? p.P.Faint : change > 0 ? p.P.GoodText : change < 0 ? p.P.DangerText : p.P.Heading;
                    break;
                case "target":
                case "vstarget":
                    (label, value, color) = TargetFigure(p, v, ids[i], level, plan);
                    break;
                case "trend":
                    (label, value, color) = TrendFigure(p, v, plan);
                    break;
                case "pitloss":
                    label = "Time in the pits";
                    var loss = v.Race.PitExit;
                    value = loss is { Valid: true } ? PooledText.Number("", loss.PitLoss, "0.0", Inv, " " + Units.S) : RaceFormat.Missing;
                    if (loss is { Valid: true, Calibrated: false }) value = RaceFormat.About(value);
                    break;
                default:
                    label = "Tank";
                    value = RaceFormat.Fuel(level, u);
                    break;
            }
            float natural = Math.Max(p.Measure(p.LabelText(label), p.Label), p.Measure(value, font) + (ids[i] == "trend" ? 18 * p.Density : 0)) + 18 * p.Density;
            _head.Add((label, value, color, false, natural));
        }
        float tileGap = 6 * p.Density;
        NeedColumn(p, _head[0].Natural);
        int fit = ids.Count;
        while (fit > 1 && Used(fit) > box.Width) fit--;
        for (int i = fit; i < ids.Count; i++) p.Overflow?.Add(("head", ids[i]));
        float cw = (box.Width - tileGap * (fit - 1)) / fit;
        for (int i = 0; i < fit; i++)
        {
            var (label, value, color, _, _) = _head[i];
            var cell = new RectangleF(box.X + i * (cw + tileGap), box.Y, cw, box.Height);
            FigureTile(p, cell, label, value, color, ids[i], v);
            if (ids[i] == "trend") TileArrow(p, v, cell, value, plan);
            p.Item("head", ids[i], cell);
        }

        float Used(int n)
        {
            float widest = 0;
            for (int i = 0; i < n; i++) widest = Math.Max(widest, _head[i].Natural);
            return widest * n + tileGap * (n - 1);
        }
    }

    private static (string Label, double? Rate) RowRate(string id, HudView v, FuelPlan? plan)
    {
        var r = v.Race;
        var laps = r.FuelData.Laps;
        switch (id)
        {
            case "curr":
                double? used = r.FuelThisLap;
                double? rate = used is { } u && v.Frame.LapDistPct is { } pct && pct - r.FuelThisLapFrom is var driven and > 0.1 && u > 0 ? u / driven : null;
                return ("This lap", rate ?? (laps.Count > 0 && laps[^1].FuelUsedLiters > 0 ? laps[^1].FuelUsedLiters : null));
            case "avg": return ("Average", plan?.PerLap ?? r.FuelPerLap);
            case "avgN":
                int n = v.Options.Int("avgLaps");
                double sum = 0;
                int count = 0;
                for (int i = laps.Count - 1; i >= 0 && count < n; i--)
                    if (laps[i].IsEligible) { sum += laps[i].FuelUsedLiters; count++; }
                return (PooledText.Number("Average of ", n), count > 0 ? sum / count : null);
            case "max": return ("Most", MostOnOneLap(laps));
            case "min":
                double? least = null;
                foreach (var l in laps) if (l.IsEligible && (least is null || l.FuelUsedLiters < least)) least = l.FuelUsedLiters;
                return ("Least", least);
            case "last": return ("Last lap", laps.Count > 0 && laps[^1].FuelUsedLiters > 0 ? laps[^1].FuelUsedLiters : null);
            default: return (id, null);
        }
    }

    private static void Grid(HudPainter p, HudView v, RectangleF box, double level, FuelPlan? plan)
    {
        var u = v.FuelUnits;
        var rows = v.Options.Columns("gridRows");
        var cols = v.Options.Columns("gridCols");
        bool finish = false;
        for (int c = 0; c < cols.Count; c++) finish |= cols[c] == "finish";
        box = SectionHead(p, box, "Use per lap", finish ? "At flag = fuel left at the finish" : null);
        if (rows.Count == 0 || cols.Count == 0) return;
        float k = p.Density;
        var valueFont = p.Font(15f, true);
        float headH = GridHeadH(p), rowH = GridRowH(p);
        int fit = Math.Clamp((int)((box.Height - headH + 0.5f) / rowH), 0, rows.Count);
        for (int i = fit; i < rows.Count; i++) p.Overflow?.Add(("gridRows", rows[i]));
        if (fit == 0) return;
        double reserve = plan is { ToFinish: { } tf, LapsToGo: { } tg } ? Math.Max(0, tf - tg * plan.PerLap) : 0;
        double? togo = plan?.LapsToGo ?? (v.Frame.SessionKind == SessionKind.Race ? v.Race.LapsToGo(v.Frame) : null);
        float labelW = Math.Min(box.Width * 0.28f, p.Measure("Average of 10", p.SmallBold) + 18 * k);
        float cw = (box.Width - labelW) / cols.Count;
        float inset = 8 * k;
        for (int c = 0; c < cols.Count; c++)
        {
            string name = cols[c] switch { "use" => "Per lap", "laps" => "Laps", "refuel" => "Refuel", _ => "At flag" };
            var hb = new RectangleF(box.X + labelW + c * cw, box.Y, cw - inset, headH);
            p.Text(p.LabelText(name), p.Label, p.LabelColor, hb, HAlign.Right, VAlign.Center, false);
            p.Item("gridCols", cols[c], new RectangleF(box.X + labelW + c * cw, box.Y, cw, headH));
        }
        float y = box.Y + headH;
        double? average = plan?.PerLap ?? v.Race.FuelPerLap;
        for (int i = 0; i < fit; i++)
        {
            var (label, rate) = RowRate(rows[i], v, plan);
            bool planRow = rows[i] == "avg";
            var row = new RectangleF(box.X, y, box.Width, rowH - 1);
            if (planRow) p.Fill(row, p.Solid(HudPalette.Mix(p.PanelColor, p.P.Accent, 0.2), 200), p.CornerRadius(3));
            p.Text(label, p.SmallBold, planRow ? p.P.Heading : p.P.Text, new RectangleF(row.X + inset, row.Y, labelW - inset, row.Height), HAlign.Left, VAlign.Center);
            p.Item("gridRows", rows[i], new RectangleF(row.X, row.Y, labelW, row.Height));
            for (int c = 0; c < cols.Count; c++)
            {
                string text = RaceFormat.Missing;
                Color color = p.P.Heading;
                if (rate is { } x && x > 0)
                    switch (cols[c])
                    {
                        case "use":
                            text = FuelNumber(x, u);
                            if (rows[i] == "curr" && average is { } avg && avg > 0) color = x > avg * 1.01 ? p.P.WarnText : x < avg * 0.99 ? p.P.GoodText : color;
                            break;
                        case "laps": text = PooledText.Number("", level / x, "0.0", Inv); break;
                        case "refuel":
                            if (togo is { } t)
                            {
                                double add = Math.Max(0, t * x + reserve - level);
                                text = Fuel1(add, u);
                                color = add <= 0 ? p.P.GoodText : color;
                            }
                            break;
                        case "finish":
                            if (togo is { } t2)
                            {
                                double left = level - t2 * x;
                                text = PooledText.Concat(left < 0 ? "−" : "+", Fuel1(Math.Abs(left), u));
                                color = left < 0 ? p.P.DangerText : p.P.GoodText;
                            }
                            break;
                    }
                p.Number(text, valueFont, text == RaceFormat.Missing ? p.P.Faint : color, new RectangleF(box.X + labelW + c * cw, row.Y, cw - inset, row.Height), HAlign.Right, VAlign.Center);
            }
            y += rowH;
        }
    }

    private static void LapsPart(HudPainter p, HudView v, RectangleF box, FuelPlan? plan)
    {
        var u = v.FuelUnits;
        float k = p.Density;
        var laps = v.Race.FuelData.Laps;
        double? average = plan?.PerLap ?? v.Race.FuelPerLap;
        var area = SectionHead(p, box, "Your recent laps", average is { } a ? PooledText.Concat("avg ", Fuel1(a, u, "0.00")) : null);
        const int Most = 7;
        int shown = Math.Min(Most, laps.Count);
        double? now = RowRate("curr", v, plan).Rate;
        int bars = shown + 1;
        float th = p.LineHeight(p.Tiny);
        var chart = new RectangleF(area.X, area.Y + 4 * k, area.Width, Math.Max(0, area.Height - th - 6 * k));
        double lo = double.MaxValue, hi = 0;
        for (int i = laps.Count - shown; i < laps.Count; i++)
            if (laps[i].FuelUsedLiters > 0) { lo = Math.Min(lo, laps[i].FuelUsedLiters); hi = Math.Max(hi, laps[i].FuelUsedLiters); }
        if (now is > 0 and var nv) { lo = Math.Min(lo, nv); hi = Math.Max(hi, nv); }
        if (hi <= 0) { p.Text("Shows after your first lap", p.Small, p.P.Faint, chart, HAlign.Center, VAlign.Center); return; }
        double? saveAt = v.Options.Bool("saveLine") && SaveTarget(v, plan, v.Frame.Fuel ?? 0) is { Target: > 0 } st ? st.Target : null;
        if (saveAt is { } sa) { lo = Math.Min(lo, sa); hi = Math.Max(hi, sa); }
        lo -= Math.Max(hi * 0.02, (hi - lo) * 0.6);
        float gap = 4 * k, bw = (chart.Width - gap * (bars - 1)) / bars;
        var gray = HudPalette.Mix(p.P.Muted, p.PanelColor, 0.25);
        for (int b = 0; b < bars; b++)
        {
            bool current = b == bars - 1;
            double value = current ? now ?? 0 : laps[laps.Count - shown + b].FuelUsedLiters;
            float x = chart.X + b * (bw + gap);
            if (value > 0)
            {
                float share = (float)Math.Clamp((value - lo) / Math.Max(0.0001, hi - lo), 0.1, 1);
                var bar = new RectangleF(x, chart.Bottom - chart.Height * share, bw, chart.Height * share);
                if (current) { p.Glow(bar, p.P.Accent, p.CornerRadius(3)); p.Fill(bar, p.P.Accent, p.CornerRadius(3)); }
                else p.Fill(bar, p.Solid(saveAt is { } under && value <= under ? HudPalette.Mix(gray, p.P.Good, 0.6) : gray, 200), p.CornerRadius(3));
            }
            string label = current ? "now" : PooledText.Number("L", laps[laps.Count - shown + b].LapNumber);
            p.Text(label, p.Tiny, current ? p.P.AccentText : p.LabelColor, new RectangleF(x - 2 * k, chart.Bottom + 3 * k, bw + 4 * k, th), HAlign.Center, VAlign.Top, false);
        }
        if (saveAt is { } line) SaveLine(p, chart, (float)Math.Clamp((line - lo) / Math.Max(0.0001, hi - lo), 0.1, 1));
    }

    private static void PlanBand(HudPainter p, HudView v, RectangleF band, FuelPlan? plan, int measured)
    {
        var (fill, label, value) = State(p, v, plan, measured);
        var pal = p.P;
        Color? tone = !pal.SoftBands ? null : fill == pal.Warn ? pal.WarnText : fill == pal.Good ? pal.GoodText : fill == pal.Danger ? pal.DangerText : null;
        p.Fill(band, tone is null ? fill : p.Solid(HudPalette.Mix(pal.Surface, fill, 0.2), 200), p.CornerRadius(4));
        var on = tone ?? HudPalette.On(fill);
        var inner = band.Inflated(-8 * p.Density, 0);
        float lw = Math.Min(inner.Width * 0.6f, p.Measure(p.LabelText(label), p.Label) + 8);
        p.Text(p.LabelText(label), p.Label, HudPalette.Alpha(on, 215), inner.Left(lw, out var right), HAlign.Left, VAlign.Center);
        p.Number(value, p.Bold, on, right, HAlign.Right, VAlign.Center);
    }

    private static float FigureRowHeight(HudPainter p) => p.LineHeight(p.Bold) + 4 * p.Density;

    private const int MostFigureColumns = 3;

    private void NeedColumn(HudPainter p, float inner) =>
        p.NeedWidth(inner + 14 * p.Density);

    private (int Columns, int Rows) FigureRows(HudPainter p, HudView v)
    {
        _top.Clear();
        double level = v.Frame.Fuel ?? 0;
        foreach (var id in v.Options.Columns("top"))
            if (Cell(id, p, v, level, v.Race.Fuel) is { } c) _top.Add(c);
        if (_top.Count == 0) return (0, 0);
        float widest = 0;
        foreach (var (_, label, value, _) in _top)
            widest = Math.Max(widest, p.Measure(p.LabelText(label), p.Label) + p.Measure(value, p.Bold) + 22 * p.Density);
        NeedColumn(p, widest);
        float width = Math.Max(1, p.Bounds.Width - 20 * p.Density);
        int columns = Math.Clamp((int)(width / Math.Max(widest, 150 * p.Density)), 1, Math.Min(MostFigureColumns, _top.Count));
        int rows = (_top.Count + columns - 1) / columns;
        return (columns, rows);
    }

    private void Figures_(HudPainter p, HudView v, RectangleF box, FuelPlan? plan, double lowLaps)
    {
        var (columns, rows) = FigureRows(p, v);
        if (_top.Count == 0 || columns == 0) return;
        var area = SectionHead(p, box, "Race", null);
        float rowH = FigureRowHeight(p), colGap = 6 * p.Density;
        float cw = (area.Width - colGap * (columns - 1)) / columns;
        int fitRows = Math.Clamp((int)((area.Height + 0.5f) / rowH), 0, rows);
        for (int i = 0; i < _top.Count; i++)
        {
            int col = i % columns, line = i / columns;
            if (line >= fitRows)
            {
                p.Overflow?.Add(("top", _top[i].Id));
                continue;
            }
            var (id, label, value, color) = _top[i];
            if (id == "laps" && plan is { } pl) color = pl.LapsOfFuel < lowLaps ? p.P.DangerText : pl.LapsOfFuel < lowLaps * 2 ? p.P.WarnText : color;
            var row = new RectangleF(area.X + col * (cw + colGap), area.Y + line * rowH, cw, rowH);
            if (line % 2 == 0) p.Fill(row, p.Solid(p.Raised(p.P.Dark ? 0.06 : 0.045), 90), p.CornerRadius(2));
            var inner = row.Inflated(-6 * p.Density, 0);
            float vw = Math.Min(inner.Width * 0.6f, p.Measure(value, p.Bold) + 12 * p.Density);
            var valueBox = inner.Right(vw, out var labelBox);
            p.Text(p.LabelText(label), p.Label, p.LabelColor, labelBox, HAlign.Left, VAlign.Center);
            if (id == "pitexit") DrawPitExit(p, v, valueBox, HAlign.Right);
            else p.Number(value, p.Bold, color ?? p.P.Heading, valueBox, HAlign.Right, VAlign.Center);
            p.Item("top", id, row);
        }
    }

    private static float HeadHeight(HudPainter p) => p.LineHeight(p.Label) + 6 * p.Density;

    private static RectangleF SectionHead(HudPainter p, RectangleF box, string title, string? right)
    {
        var head = box.Top(HeadHeight(p), out var rest);
        var line = new RectangleF(head.X, head.Y, head.Width, head.Height - 4 * p.Density);
        float tw = p.Measure(p.LabelText(title), p.Label) + 8 * p.Density;
        p.Text(p.LabelText(title), p.Label, p.LabelColor, line, HAlign.Left, VAlign.Center, false);
        if (right is not null) p.Text(right, p.SmallBold, p.LabelColor, new RectangleF(line.X + tw, line.Y, Math.Max(0, line.Width - tw), line.Height), HAlign.Right, VAlign.Center);
        return rest;
    }

    private static void TablePart(HudPainter p, HudView v, RectangleF r, double level, FuelPlan? plan)
    {
        r = SectionHead(p, r, "Rates", null);
        var cols = v.Options.Columns("cols");
        var rows = v.Options.Columns("rows");
        float rowH = p.LineHeight(p.Bold) + 5 * p.Density, headH = p.LineHeight(p.Label) + 4;
        int rowsFit = Math.Clamp((int)((r.Height - headH + 2) / (rowH + 2)), 0, rows.Count);
        for (int i = rowsFit; i < rows.Count; i++) p.Overflow?.Add(("rows", rows[i]));
        if (rowsFit > 0) Table(p, v, new RectangleF(r.X, r.Y, r.Width, headH + rowsFit * (rowH + 2) - 2), cols, rows, rowsFit, rowH, headH, level, plan);
    }

    private static void Table(HudPainter p, HudView v, RectangleF r, IReadOnlyList<string> cols, IReadOnlyList<string> rows, int rowsFit,
        float rowH, float headH, double level, FuelPlan? plan)
    {
        var u = v.FuelUnits;
        var data = v.Race.FuelData;
        double? Rate(string col) => col switch
        {
            "last" => data.Laps.Count > 0 && data.Laps[^1].FuelUsedLiters > 0 ? data.Laps[^1].FuelUsedLiters : null,
            "avg" => plan?.PerLap ?? v.Race.FuelPerLap,
            "max" => MostOnOneLap(data.Laps),
            _ => null,
        };
        double reserve = plan is { ToFinish: { } tf, LapsToGo: { } tg } ? Math.Max(0, tf - tg * plan.PerLap) : 0;
        double? togo = plan?.LapsToGo ?? (v.Frame.SessionKind == SessionKind.Race ? v.Race.LapsToGo(v.Frame) : null);
        float widest = 0;
        for (int i = 0; i < rowsFit; i++) widest = Math.Max(widest, p.Measure(p.LabelText(RowLabel(rows[i])), p.Label));
        float labelW = Math.Min(r.Width * 0.34f, widest + 14 * p.Density);
        float cw = (r.Width - labelW) / cols.Count;
        int avgAt = -1;
        for (int c = 0; c < cols.Count; c++) if (cols[c] == "avg") avgAt = c;
        for (int c = 0; c < cols.Count; c++)
        {
            string name = cols[c] switch { "last" => "Last", "avg" => "Average", "max" => "Most", _ => "" };
            p.Text(p.LabelText(name), p.Label, c == avgAt ? p.P.AccentText : p.LabelColor, new RectangleF(r.X + labelW + c * cw, r.Y, cw, headH), HAlign.Center, VAlign.Center, false);
            p.Item("cols", cols[c], new RectangleF(r.X + labelW + c * cw, r.Y, cw, headH));
        }
        p.Text(RaceFormat.FuelUnit(u), p.Label, p.LabelColor, new RectangleF(r.X + 7 * p.Density, r.Y, labelW, headH), HAlign.Left, VAlign.Center, false);
        float y = r.Y + headH;
        float numW = Math.Min(cw, p.Measure("00.00", p.Bold) + 2 * p.Density);
        for (int i = 0; i < rowsFit; i++)
        {
            var row = new RectangleF(r.X, y, r.Width, rowH);
            if (i % 2 == 0) p.Fill(row, p.Solid(p.Raised(p.P.Dark ? 0.06 : 0.045), 90), p.CornerRadius(2));
            p.Text(p.LabelText(RowLabel(rows[i])), p.Label, p.LabelColor, new RectangleF(row.X + 7 * p.Density, row.Y, labelW - 7 * p.Density, row.Height), HAlign.Left, VAlign.Center);
            p.Item("rows", rows[i], new RectangleF(row.X, row.Y, labelW, row.Height));
            for (int c = 0; c < cols.Count; c++)
            {
                double? rate = Rate(cols[c]);
                string text = RaceFormat.Missing;
                Color color = c == avgAt ? p.P.Heading : p.P.Text;
                if (rate is { } x && x > 0)
                {
                    switch (rows[i])
                    {
                        case "perlap": text = FuelNumber(x, u); break;
                        case "laps":
                            double laps = level / x;
                            text = PooledText.Number("", laps, "0.00", Inv);
                            break;
                        case "refuel":
                            if (togo is { } t)
                            {
                                double add = Math.Max(0, t * x + reserve - level);
                                text = FuelNumber(add, u);
                                if (add <= 0) color = p.P.GoodText;
                            }
                            break;
                    }
                }
                p.Text(text, c == avgAt ? p.Bold : p.Body, text == RaceFormat.Missing ? p.P.Faint : color, new RectangleF(r.X + labelW + c * cw + (cw - numW) / 2, row.Y, numW, row.Height), HAlign.Right, VAlign.Center);
            }
            y += rowH + 2;
        }
    }

    private static double? MostOnOneLap(IReadOnlyList<FuelLapSample> laps)
    {
        double? most = null;
        for (int i = 0; i < laps.Count; i++)
            if (laps[i].IsEligible && (most is null || laps[i].FuelUsedLiters > most)) most = laps[i].FuelUsedLiters;
        return most;
    }

    private static string RowLabel(string id) => id switch { "perlap" => "Per lap", "laps" => "Laps", "refuel" => "Refuel", _ => id };

    private static string FuelNumber(double litres, Config.HudUnits u)
    {
        double x = RaceFormat.FuelValue(litres, u);
        return PooledText.Number("", x, "0.00", Inv);
    }

    private static (Color Fill, string Label, string Value) State(HudPainter p, HudView v, FuelPlan? plan, int measured)
    {
        var u = v.FuelUnits;
        var neutral = p.Raised(0.12);
        if (plan is null) return (neutral, "Measuring", measured == 0 ? "After 1 clean lap" : "…");
        if (plan.Reliability is EstimateReliability.Learning or EstimateReliability.Low && plan.LapsToGo is not null)
            return (p.P.Warn, "Low confidence", RaceFormat.Count(measured, "clean lap"));
        if (plan.LapsToGo is null) return (neutral, "Per lap", RaceFormat.Fuel(plan.PerLap, u));
        if (plan.Stops == 0) return (p.P.Good, "No stop · est.", PooledText.Concat("+", RaceFormat.Fuel(plan.Surplus ?? 0, u)));
        if (plan.Stops is not { } stops) return (p.P.Danger, "Short · est.", RaceFormat.Fuel(-(plan.Surplus ?? 0), u));
        string add = plan.AddAtNextStop is { } a ? PooledText.Concat("Add ", RaceFormat.Fuel(a, u)) : "Pit";
        string many = stops > 1 ? PooledText.Number(" · ", stops, " stops") : "";
        return plan.WindowOpensIn is <= 0
            ? (p.P.Good, PooledText.Concat("Window open", many), add)
            : (p.P.Warn, PooledText.Concat(plan.WindowOpensIn is { } o ? PooledText.Number("Window in ", o, "0.00", Inv, " laps") : "Pit needed", many), add);
    }

    internal static string Confidence(EstimateReliability r) => r switch
    {
        EstimateReliability.High => "settled",
        EstimateReliability.Moderate => "fair",
        EstimateReliability.Low => "low confidence",
        _ => "learning",
    };

    private static (string Id, string Label, string Value, Color? Color)? Cell(string id, HudPainter p, HudView v, double level, FuelPlan? plan)
    {
        var r = v.Race;
        var f = v.Frame;
        var u = v.FuelUnits;
        switch (id)
        {
            case "level": return (id, "Tank", RaceFormat.Fuel(level, u), null);
            case "perlap": return (id, "Per lap", r.FuelPerLap is { } pl ? RaceFormat.Fuel(pl, u) : RaceFormat.Missing, null);
            case "last": return (id, "Last lap", r.FuelData.Laps.Count > 0 && r.FuelData.Laps[^1].FuelUsedLiters > 0 ? RaceFormat.Fuel(r.FuelData.Laps[^1].FuelUsedLiters, u) : RaceFormat.Missing, null);
            case "max": return (id, "Most on one lap", MostOnOneLap(r.FuelData.Laps) is { } mx ? RaceFormat.Fuel(mx, u) : RaceFormat.Missing, null);
            case "atflag":
                return (id, "At the flag", plan?.AtFlag is { } at ? PooledText.Concat(at < 0 ? "−" : "", RaceFormat.Fuel(Math.Abs(at), u)) : RaceFormat.Missing,
                    plan?.AtFlag is < 0 ? p.P.DangerText : null);
            case "laps": return (id, "Laps of fuel", plan is null ? RaceFormat.Missing : PooledText.Number("", plan.LapsOfFuel, "0.00", Inv), null);
            case "time":
                double? pace = (r.Laps.Laps.Count > 0 ? LapMath.Stats(r.Laps.Laps, 5)?.Average : null) ?? f.LapBest;
                return (id, "Time it lasts", plan is not null && pace is { } pc ? RaceFormat.Clock(plan.LapsOfFuel * pc) : RaceFormat.Missing, null);
            case "togo": return (id, "Laps to go", plan?.LapsToGo is { } tg ? PooledText.Number("", tg, "0.00", Inv) : RaceFormat.Missing, null);
            case "tofinish": return (id, "Needed to finish", plan?.ToFinish is { } tf ? RaceFormat.Fuel(tf, u) : RaceFormat.Missing, null);
            case "surplus":
                return (id, plan?.Surplus is < 0 ? "Short at the flag" : "Spare at the flag", plan?.Surplus is { } s ? RaceFormat.Fuel(Math.Abs(s), u) : RaceFormat.Missing,
                    plan?.Surplus is < 0 ? p.P.DangerText : plan?.Surplus is >= 0 ? p.P.GoodText : null);
            case "add":
                return (id, "Add at stop", plan?.Stops is 0 ? "No stop" : plan?.AddAtNextStop is { } add ? RaceFormat.Fuel(add, u) : RaceFormat.Missing, plan?.Stops is 0 ? p.P.GoodText : null);
            case "stops": return (id, "Stops left", plan?.Stops is { } st ? PooledText.Number("", st) : RaceFormat.Missing, null);
            case "trend":
                var (trendLabel, trendValue, trendColor) = TrendFigure(p, v, plan);
                return (id, trendLabel, trendValue, trendColor);
            case "pitexit":
                var (exit, exitColor) = PitExitValue(p, v);
                return (id, "Pit exit", exit, exitColor);
            case "window":
                string win = plan?.Stops switch
                {
                    0 => "Not needed",
                    > 0 when plan.WindowOpensIn is { } o => o <= 0 ? "Open" : PooledText.Number("In ", o, "0.00", Inv, " laps"),
                    _ => RaceFormat.Missing,
                };
                return (id, "Pit window", win, plan?.WindowOpensIn is <= 0 && plan.Stops > 0 ? p.P.GoodText : null);
            default: return null;
        }
    }
}
