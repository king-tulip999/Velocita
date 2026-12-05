using System.Drawing;
using System.Globalization;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class RejoinWidget : HudWidget
{
    public const string Go = "go", Line = "line", Countdown = "countdown", Light = "light", Lane = "lane";
    public const double W = 352, H = 172;
    private const int MaxRows = 12;
    private const double Lookahead = 30, Sample = 0.64, LeaveKmh = 10;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string SecondsUnit = " " + Units.S;
    private static readonly string NoneComing = PooledText.Number("No cars within ", Lookahead, "0", Inv, " " + Core.Services.Units.S);
    private static readonly string NoneLater = PooledText.Number("· no cars within ", Lookahead, "0", Inv, " " + Core.Services.Units.S);

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Countdown,
            new HudChoice(Go, "Wait / go", "One big word, red or green"),
            new HudChoice(Line, "Traffic line", "The cars coming as a line with the next estimated gap boxed"),
            new HudChoice(Countdown, "Countdown", "Counts down to the next estimated gap with the next cars"),
            new HudChoice(Light, "Traffic light", "A red, amber and green light for when it's safe to go"),
            new HudChoice(Lane, "Lane strip", "The cars coming drawn on a strip up to you, with seconds to reach you")),
        TitleRow,
        HudOption.Number("gap", "Gap needed", 3, 1, 10, 0.5, Units.S, "How much room to the next car you want before rejoining"),
        HudOption.Number("slow", "Shows below", 30, 5, 100, 5, Units.Kmh, "Also shows when you're on track but slower than this"),
        HudOption.Bool("advice", "Plan in words", true, "When to go and the gap you'll get, in a line under the widget"),
        HudOption.Bool("highlight", "Highlight the next car", true),
        HudOption.Bool("fasterNote", "Faster class note", true),
        HudOption.Bool("scaleLabels", "Scale labels", true),
        HudOption.Bool("goIn", "Go countdown", false, "Counts down the seconds to the next gap in traffic"),
    };

    private struct Row
    {
        public int Car;
        public string Number, Class;
        public Color Color;
        public double Time;
        public bool Faster;
    }

    private readonly List<Approaching> _cars = new(TelemetryFrame.MaxCars);
    private readonly Row[] _rows = new Row[MaxRows];
    private readonly float[] _labelRight = new float[1];
    private int _count;
    private RejoinPlan _plan;
    private double _ringMax;

    private long _liveSeq = long.MinValue;
    private bool _live;

    public override bool HasContent(HudView v) => Live(v);

    private bool Live(HudView v)
    {
        var f = v.Frame;
        if (f.Sequence == _liveSeq) return _live;
        _liveSeq = f.Sequence;
        double slow = v.Options.Number("slow");
        return _live = Rejoin.Shows(f, slow) || _live && Rejoin.Shows(f, slow + LeaveKmh);
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Rejoin helper")) return;
        var f = v.Frame;
        double needed = v.Options.Number("gap");
        bool live = Live(v);
        if (!live && !(p.IsPreview || f.Simulated))
        {
            _ringMax = 0;
            var quiet = p.Header("Rejoin");
            p.Text("Shows when you're off track or stopped", p.Small, p.P.Muted, quiet, HAlign.Center, VAlign.Center);
            return;
        }
        if (live) Gather(p, v);
        else FillSample(p, v);
        _plan = Rejoin.Plan(_cars, needed);
        double fraction;
        if (!live) fraction = _plan.Go ? 0 : Math.Clamp(Sample + _closing * 0.12, 0.05, 1);
        else if (_plan.Go) { _ringMax = 0; fraction = 0; }
        else
        {
            _ringMax = Math.Max(_ringMax, _plan.Wait);
            fraction = _ringMax > 0 ? _plan.Wait / _ringMax : 0;
        }
        switch (v.Options.Choice("style"))
        {
            case Go: DrawGo(p, v, needed); break;
            case Line: DrawLine(p, v, needed); break;
            case Light: DrawLight(p, v, needed); break;
            case Lane: DrawLane(p, v, needed); break;
            default: DrawCountdown(p, v, needed, fraction); break;
        }
    }

    private void Gather(HudPainter p, HudView v)
    {
        var f = v.Frame;
        Rejoin.Collect(f, v.Race.Profile, _cars);
        _count = 0;
        for (int i = 0; i < _cars.Count && _count < MaxRows; i++)
        {
            var c = _cars[i];
            if (c.TimeToYou > Lookahead) break;
            f.Session.ByCar.TryGetValue(c.Car, out var d);
            _rows[_count++] = new Row
            {
                Car = c.Car,
                Number = d is { CarNumber.Length: > 0 } ? PooledText.Concat("#", d.CarNumber) : RaceFormat.Missing,
                Class = d is { ClassLabel.Length: > 0 } ? d.ClassLabel : RaceFormat.Missing,
                Color = p.ClassColor(f.Session, d?.ClassId ?? 0),
                Time = c.TimeToYou,
                Faster = c.FasterClass,
            };
        }
    }

    private static readonly double[] SampleTimes = { 1.4, 3.1, 8.0 };

    private double _closing;

    private double SampleTime(int i) => SampleTimes[i] + _closing;

    private void FillSample(HudPainter p, HudView v)
    {
        var f = v.Frame;
        _closing = p.ReducedMotion ? 0 : 3 - (v.Now % 8.0) * 0.45;
        if (f.Session.ByCar.Count > 0)
        {
            Rejoin.Collect(f, v.Race.Profile, _cars);
            if (_cars.Count >= SampleTimes.Length)
            {
                int faster = -1;
                for (int i = SampleTimes.Length - 1; i < _cars.Count && faster < 0; i++) if (_cars[i].FasterClass) faster = i;
                if (faster > SampleTimes.Length - 1) _cars[SampleTimes.Length - 1] = _cars[faster];
                _cars.RemoveRange(SampleTimes.Length, _cars.Count - SampleTimes.Length);
                _count = SampleTimes.Length;
                for (int i = 0; i < _count; i++)
                {
                    var c = _cars[i] with { TimeToYou = SampleTime(i) };
                    _cars[i] = c;
                    f.Session.ByCar.TryGetValue(c.Car, out var d);
                    _rows[i] = new Row
                    {
                        Car = c.Car,
                        Number = d is { CarNumber.Length: > 0 } ? PooledText.Concat("#", d.CarNumber) : RaceFormat.Missing,
                        Class = d is { ClassLabel.Length: > 0 } ? d.ClassLabel : RaceFormat.Missing,
                        Color = p.ClassColor(f.Session, d?.ClassId ?? 0),
                        Time = c.TimeToYou,
                        Faster = c.FasterClass,
                    };
                }
                return;
            }
        }
        _cars.Clear();
        _cars.Add(new Approaching(1, SampleTime(0), false));
        _cars.Add(new Approaching(2, SampleTime(1), false));
        _cars.Add(new Approaching(3, SampleTime(2), true));
        _count = 3;
        _rows[0] = new Row { Car = 1, Number = "#65", Class = "GT3", Color = p.P.Attack, Time = SampleTime(0) };
        _rows[1] = new Row { Car = 2, Number = "#72", Class = "GT3", Color = p.P.Attack, Time = SampleTime(1) };
        _rows[2] = new Row { Car = 3, Number = "#6", Class = "GTP", Color = p.P.Fastest, Time = SampleTime(2), Faster = true };
    }

    private static string Seconds(double s) => PooledText.Number("", s, "0.0", Inv, SecondsUnit);

    private static string Bare(double s) => PooledText.Number("", s, "0.0", Inv);

    private Color TimeColor(HudPainter p, int i, double needed) =>
        i == 0 && _rows[i].Time < needed ? p.P.DangerText : i < _plan.Before ? p.P.Heading : p.P.Muted;

    private static void Chip(HudPainter p, string text, Color bg, Color fg)
    {
        if (!p.TitleRowShown) return;
        float d = p.Density, h = p.PillHeight - 8 * d;
        string caps = p.LabelText(text);
        float w = p.Measure(caps, p.Label) + 14 * d;
        var r = new RectangleF(p.Bounds.Width - 8 * d - w, (p.PillHeight - h) / 2, w, h);
        p.Fill(r, bg, p.CornerRadius(4));
        p.Text(caps, p.Label, fg, r, HAlign.Center, VAlign.Center, false);
    }

    private void Header(HudPainter p, string title)
    {
        p.Header(title);
        if (_plan.Go) Chip(p, "Go", p.P.GoodSoft, p.P.GoodText);
        else Chip(p, "Hold", p.P.WarnSoft, p.P.WarnText);
    }

    private static readonly string[] CountdownParts = { "main", "clear" };
    private static readonly string[] CountdownMainParts = { "ring", "cars" };

    private void DrawCountdown(HudPainter p, HudView v, double needed, double fraction)
    {
        float d = p.Density;
        Header(p, "Rejoin");
        var area = p.HeaderBody();
        var footFont = p.Small;
        float footH = p.LineHeight(footFont) + 8 * d, gap = 6 * d;
        bool advice = v.Options.Bool("advice");
        p.NeedBelow(area, 108 * d + (advice ? gap + footH : 0));
        bool footer = advice && area.Height >= 70 * d + gap + footH;
        float ring = Math.Max(0, Math.Min(Math.Min(150 * d, area.Width * 0.4f), area.Height - (footer ? footH + gap : 0)));
        float mainH = Math.Max(ring, area.Height - (footer ? footH + gap : 0));
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "rejoin.countdown", area, false, gap, CountdownParts, stackalloc float[] { Math.Max(mainH, float.Epsilon), footer ? footH : -1 }, parts);
        Span<RectangleF> halves = stackalloc RectangleF[2];
        p.Arrange(v, "rejoin.countdown.main", new RectangleF(area.X, parts[0].Y, area.Width, mainH), true, gap, CountdownMainParts, stackalloc float[] { Math.Max(ring, float.Epsilon), 0 }, halves);
        var ringTile = new RectangleF(halves[0].X, parts[0].Y, ring, mainH);
        p.Tile(ringTile);
        var dial = new RectangleF(ringTile.X, ringTile.Y + (mainH - ring) / 2, ring, ring).Inflated(-6 * d, -6 * d);
        if (_plan.Go)
        {
            double? clear = _count > 0 ? _rows[0].Time : null;
            RingDial.Draw(p, dial, clear is { } c ? Math.Clamp(c / 10, 0.02, 1) : 1, p.P.Good, clear is { } c2 ? Bare(c2) : p.LabelText("Go"), clear is null ? "Clear" : Units.S + " clear", p.P.Heading, true);
        }
        else RingDial.Draw(p, dial, fraction, p.P.Warn, Bare(_plan.Wait), Units.S + " to wait", p.P.Heading, true);

        DrawTable(p, new RectangleF(halves[1].X, parts[0].Y, halves[1].Width, mainH), needed, v.Options.Bool("highlight"), v.Options.Bool("fasterNote"));

        if (!footer) return;
        var foot = new RectangleF(area.X, parts[1].Y, area.Width, footH);
        if (foot.Y > area.Y) p.Line(foot.X, MathF.Round(foot.Y) + 0.5f, foot.Right, MathF.Round(foot.Y) + 0.5f, p.P.Line, 1);
        Say(p, new RectangleF(foot.X + 2 * d, foot.Y + 1, foot.Width - 2 * d, foot.Height), false);
    }

    private readonly List<(string Text, Font Font, Color Color)> _say = new();

    private void Part(string text, Font font, Color color) => _say.Add((text, font, color));

    private void Say(HudPainter p, RectangleF r, bool line)
    {
        var small = p.Small;
        var bold = p.SmallBold;
        _say.Clear();
        if (_count == 0)
        {
            Part(line ? "Go now" : "Track is clear", bold, p.P.GoodText);
            Part(NoneLater, small, p.P.Muted);
        }
        else if (_plan.Go)
        {
            Part(line ? "Go now" : "Track is clear", bold, p.P.GoodText);
            Part(line ? "·" : "· next car is", small, p.P.Muted);
            Part(Seconds(_rows[0].Time), bold, p.P.Heading);
            Part(line ? "until the next car" : "away", small, p.P.Muted);
        }
        else if (line)
        {
            Part("Next:", small, p.P.Muted);
            Part(_rows[0].Number, bold, p.P.Heading);
            Part("reaches you in", small, p.P.Muted);
            Part(Seconds(_rows[0].Time), bold, p.P.WarnText);
            if (_plan.Before > 0 && _plan.Before <= _count && _plan.ClearFor is { } after)
            {
                Part(PooledText.Concat("· go after ", _rows[_plan.Before - 1].Number, ","), small, p.P.Muted);
                Part(PooledText.Concat("then a ", Seconds(after), " gap"), small, p.P.Muted);
            }
        }
        else if (_plan.Before > 0 && _plan.Before <= _count && _plan.ClearFor is { } gap)
        {
            Part("Go after", small, p.P.Muted);
            Part(_rows[_plan.Before - 1].Number, bold, p.P.Heading);
            Part("passes, in", small, p.P.Muted);
            Part(Seconds(_plan.Wait), bold, p.P.Heading);
            Part("· then a", small, p.P.Muted);
            Part(PooledText.Concat(Seconds(gap), " gap"), bold, p.P.GoodText);
        }
        else
        {
            Part("Hold ·", small, p.P.Muted);
            Part(_rows[0].Number, bold, p.P.Heading);
            Part("reaches you in", small, p.P.Muted);
            Part(Seconds(_rows[0].Time), bold, p.P.WarnText);
        }
        float x = r.X, space = Math.Max(1, p.Measure("x x", small) - p.Measure("xx", small));
        for (int i = 0; i < _say.Count; i++)
        {
            var (text, font, color) = _say[i];
            float w = p.Measure(text, font), room = r.Right - x;
            if (room <= 2) break;
            p.Text(text, font, color, new RectangleF(x, r.Y, Math.Min(w + 2, room), r.Height), HAlign.Left, VAlign.Center, w > room);
            x += w + space;
        }
    }

    private void DrawTable(HudPainter p, RectangleF r, double needed, bool highlight, bool fasterNote)
    {
        float d = p.Density;
        var rowFont = p.Font(12.5f, true);
        var head = p.Label;
        float headH = p.LineHeight(head) + 4 * d;
        float numW = Math.Max(p.Measure("#000", rowFont), 40 * d), gapW = Math.Max(Math.Max(p.Measure("00.0", rowFont), p.Measure(p.LabelText("Reaches you"), head)), 40 * d), col = 8 * d;
        float classW = Math.Max(0, r.Width - numW - gapW - col * 2);
        float pillW = Math.Min(classW, Math.Max(p.Measure("LMP2", p.SmallBold), p.Measure("GT3", p.SmallBold)) + 12 * d);
        bool words = fasterNote && classW - pillW - col >= p.Measure("faster class", p.Small);
        p.Text(p.LabelText("Car"), head, p.LabelColor, new RectangleF(r.X, r.Y, numW, headH), HAlign.Left, VAlign.Center, false);
        if (classW > 24 * d) p.Text(p.LabelText("Class"), head, p.LabelColor, new RectangleF(r.X + numW + col, r.Y, classW, headH), HAlign.Left, VAlign.Center, false);
        p.Text(p.LabelText("Reaches you"), head, p.LabelColor, new RectangleF(r.Right - gapW - 20 * d, r.Y, gapW + 20 * d, headH), HAlign.Right, VAlign.Center, false);
        float y = r.Y + headH;
        float rowH = Math.Max(p.LineHeight(rowFont), (r.Bottom - y) / 3);
        rowH = Math.Min(rowH, p.LineHeight(rowFont) + 10 * d);
        if (_count == 0)
        {
            p.Text(NoneComing, p.Small, p.P.Faint, RectangleF.FromLTRB(r.X, y, r.Right, r.Bottom), HAlign.Center, VAlign.Center);
            return;
        }
        for (int i = 0; i < _count; i++)
        {
            if (y + rowH > r.Bottom + 1) break;
            ref var row = ref _rows[i];
            var band = new RectangleF(r.X - 4 * d, y, r.Width + 4 * d, rowH);
            if (highlight && i == 0 && !_plan.Go)
            {
                p.Gradient(band, HudPalette.Alpha(p.P.Warn, 46), HudPalette.Alpha(p.P.Warn, 0));
                p.Fill(new RectangleF(band.X, y, 3 * d, rowH), p.P.Warn);
            }
            else p.Line(r.X, MathF.Round(y) + 0.5f, r.Right, MathF.Round(y) + 0.5f, p.P.Line, 1);
            p.Text(row.Number, rowFont, p.P.Heading, new RectangleF(r.X + 2 * d, y, numW, rowH), HAlign.Left, VAlign.Center);
            if (classW > 24 * d)
            {
                float pw = Math.Min(classW, p.Measure(row.Class, p.SmallBold) + 12 * d), ph = p.LineHeight(p.SmallBold) + 2 * d;
                p.Pill(new RectangleF(r.X + numW + col, y + (rowH - ph) / 2, pw, ph), row.Class, row.Color, p.SmallBold);
                if (words && row.Faster) p.Text("faster class", p.Small, p.P.Muted, new RectangleF(r.X + numW + col + pillW + col, y, classW - pillW - col, rowH), HAlign.Left, VAlign.Center);
            }
            p.Text(Bare(row.Time), rowFont, TimeColor(p, i, needed), new RectangleF(r.Right - gapW, y, gapW, rowH), HAlign.Right, VAlign.Center, false);
            y += rowH;
        }
    }

    private static readonly string[] GoParts = { "word", "stats" };
    private static readonly string[] GoTileParts = { "first", "within" };

    private void DrawGo(HudPainter p, HudView v, double needed)
    {
        float d = p.Density, gap = 6 * d;
        var area = p.Header("Rejoin");
        float bigH = Math.Min(76 * d, area.Height), tileH = p.BoxedStatHeight(p.Big) + 4 * d;
        p.NeedBelow(area, bigH + gap + tileH);
        bool go = _plan.Go;
        bool tiles = area.Height >= bigH + gap + tileH - 1;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "rejoin.go", area, false, gap, GoParts, stackalloc float[] { Math.Max(bigH, float.Epsilon), tiles ? tileH : -1 }, parts);
        var big = new RectangleF(area.X, parts[0].Y, area.Width, bigH);
        var bg = go ? p.P.Good : p.P.Danger;
        var ink = HudPalette.On(bg);
        p.Glow(big, bg, p.CornerRadius(6));
        p.Fill(big, p.Solid(HudPalette.Mix(bg, Color.Black, 0.12), 230), p.CornerRadius(6));
        float captionH = p.LineHeight(p.SmallBold);
        bool caption = bigH >= 46 * d;
        var word = caption ? new RectangleF(big.X, big.Y + 4 * d, big.Width, big.Height - captionH - 10 * d) : big;
        string goWord = go ? "GO" : v.Options.Bool("goIn") ? GoIn(_plan.Wait) : "WAIT";
        float goPx = Math.Clamp(word.Height / d * 0.62f, 12f, 44f), goW = p.DisplaySize(goWord, goPx).Width;
        if (goW > word.Width - 12 * d && goW > 0) goPx *= (word.Width - 12 * d) / goW;
        p.Display(goWord, goPx, ink, word, HAlign.Center, VAlign.Center);
        if (caption)
        {
            string sub;
            if (go || _count == 0) sub = p.LabelText("Clear to rejoin");
            else sub = p.LabelText(PooledText.Concat(_rows[0].Number, " ", PooledText.Concat(_rows[0].Class, " coming")));
            p.Text(sub, p.SmallBold, HudPalette.Alpha(ink, 225), new RectangleF(big.X, big.Bottom - captionH - 7 * d, big.Width, captionH), HAlign.Center, VAlign.Center, false);
        }
        if (!tiles) return;
        Span<RectangleF> pair = stackalloc RectangleF[2];
        p.Arrange(v, "rejoin.go.stats", new RectangleF(area.X, parts[1].Y, area.Width, tileH), true, gap, GoTileParts, stackalloc float[] { 0, 0 }, pair);
        p.Tile(pair[0]);
        string first = _count > 0 ? Seconds(_rows[0].Time) : RaceFormat.Missing;
        var firstColor = _count == 0 ? p.P.Faint : go ? p.P.GoodText : _rows[0].Time < needed / 2 ? p.P.DangerText : p.P.WarnText;
        p.ValueStat(pair[0].Inflated(-4 * d, -3 * d), go ? "Until the next car" : "Next car reaches you", first, firstColor, p.Big, HAlign.Center);
        p.Tile(pair[1]);
        int within = 0;
        while (within < _count && _rows[within].Time < needed) within++;
        p.ValueStat(pair[1].Inflated(-4 * d, -3 * d), PooledText.Concat("Cars within ", Seconds(needed)), PooledText.Number("", within), p.P.Heading, p.Big, HAlign.Center);
    }

    private static readonly string[] LineParts = { "line", "say" };

    private void DrawLine(HudPainter p, HudView v, double needed)
    {
        float d = p.Density, gap = 6 * d;
        var area = p.Header("Coming up behind");
        if (_plan.Go) Chip(p, "Clear", p.P.GoodSoft, p.P.GoodText);
        else Chip(p, v.Options.Bool("goIn") ? GoInSeconds(_plan.Wait) : "Hold", p.P.WarnSoft, p.P.WarnText);
        var small = p.Small;
        var label = p.Label;
        float lineH = p.LineHeight(p.SmallBold) + 10 * d + 26 * d + p.LineHeight(p.Tiny) + p.LineHeight(p.SmallBold) + 14 * d, sayH = p.LineHeight(small) + 10 * d;
        bool advice = v.Options.Bool("advice");
        p.NeedBelow(area, lineH + (advice ? gap + sayH : 0));
        bool say = advice && area.Height >= lineH + gap + sayH - 1;
        if (!say) lineH = Math.Max(0, area.Height);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "rejoin.line", area, false, gap, LineParts, stackalloc float[] { Math.Max(lineH, float.Epsilon), say ? sayH : -1 }, parts);
        var box = new RectangleF(area.X, parts[0].Y, area.Width, lineH);
        float labelTop = box.Y + 2 * d;
        float barY = labelTop + p.LineHeight(p.SmallBold) + 18 * d;
        float youR = 7 * d, carR = 6.5f * d;
        float youX = box.Right - 16 * d - youR, leftX = box.X + 12 * d;
        double span = 10;
        if (_count > 0) span = Math.Clamp(Math.Max(span, Math.Ceiling(_rows[Math.Min(_count, 4) - 1].Time / 2 + 0.5) * 2), 10, Lookahead);
        float X(double t) => youX - (float)(Math.Min(t, span) / span) * (youX - leftX);
        p.Fill(new RectangleF(leftX - 6 * d, barY - 3 * d, youX - leftX + 6 * d, 6 * d), HudPalette.Alpha(p.P.LineStrong, 170), 3 * d);

        float gx1 = X(_plan.Wait), gx2 = _plan.ClearFor is { } cf ? X(_plan.Wait + cf) : leftX - 6 * d;
        if (_count == 0) gx2 = leftX - 6 * d;
        var safe = RectangleF.FromLTRB(Math.Min(gx1, gx2) + (_plan.Before > 0 ? carR + 2 * d : 0), barY - 12 * d, Math.Max(gx1, gx2) - (_plan.Go ? youR + 4 * d : carR + 2 * d), barY + 12 * d);
        if (safe.Width > 6 * d)
        {
            p.Fill(safe, HudPalette.Alpha(p.P.Good, 56), p.CornerRadius(3));
            string text = _plan.ClearFor is { } c2 ? PooledText.Concat(Seconds(c2), " gap") : _count == 0 ? "Clear" : "Gap";
            float lw = p.Measure(text, p.SmallBold) + 2;
            float lx = Math.Clamp(safe.X + safe.Width / 2 - lw / 2, box.X + 4 * d, box.Right - 4 * d - lw);
            p.Text(text, p.SmallBold, p.P.GoodText, new RectangleF(lx, labelTop, lw, p.LineHeight(p.SmallBold)), HAlign.Left, VAlign.Center, false);
        }
        var tiny = p.Tiny;
        float th = p.LineHeight(tiny), tickY = barY + 14 * d;
        double step = span <= 10 ? 2 : span <= 20 ? 5 : 10;
        if (v.Options.Bool("scaleLabels"))
            for (double t = step; t <= span + 1e-6; t += step)
                p.Text(PooledText.Number("", t, "0", Inv, SecondsUnit), tiny, p.P.Faint, new RectangleF(X(t) - 18 * d, tickY, 36 * d, th), HAlign.Center, VAlign.Center, false);
        float numY = tickY + th + 2 * d, numH = p.LineHeight(p.SmallBold);
        if (p.P.Dark) p.Dot(youX, barY, youR + 4 * d, HudPalette.Alpha(p.P.Player, 60));
        p.Dot(youX, barY, youR + 1.5f * d, p.P.Heading);
        p.Dot(youX, barY, youR, p.P.Player);
        string you = p.LabelText("You");
        float yw = p.Measure(you, label) + 2;
        p.Text(you, label, p.P.AccentText, new RectangleF(Math.Min(youX - yw / 2, box.Right - 2 * d - yw), tickY, yw, th), HAlign.Left, VAlign.Center, false);
        _labelRight[0] = float.PositiveInfinity;
        for (int i = 0; i < _count; i++)
        {
            ref var row = ref _rows[i];
            if (row.Time > span) break;
            float cx = X(row.Time);
            bool close = i == 0 && row.Time < needed / 2;
            if (row.Time < 2 && p.P.Dark) p.Dot(cx, barY, carR + 5 * d, HudPalette.Alpha(row.Color, 70));
            p.Dot(cx, barY, carR + 1.5f * d, p.P.Bg);
            p.Dot(cx, barY, carR, row.Color);
            float tw = p.Measure(row.Number, p.SmallBold) + 2;
            float tx = Math.Max(box.X + 2 * d, cx - tw / 2);
            if (tx + tw > _labelRight[0] - 4 * d || numY + numH > box.Bottom + 1) continue;
            p.Text(row.Number, p.SmallBold, close ? p.P.DangerText : p.P.Text, new RectangleF(tx, numY, tw, numH), HAlign.Left, VAlign.Center, false);
            _labelRight[0] = tx;
        }
        if (!say) return;
        var sayBox = parts[1];
        p.Line(area.X - 2 * d, MathF.Round(sayBox.Y) + 0.5f, area.Right + 2 * d, MathF.Round(sayBox.Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        Say(p, new RectangleF(sayBox.X + 2 * d, sayBox.Y + 2 * d, sayBox.Width - 2 * d, sayBox.Height - 2 * d), true);
    }
}

internal static class RingDial
{
    public static void Draw(HudPainter p, RectangleF box, double fraction, Color color, string value, string label, Color valueColor, bool dropTight = false)
    {
        float d = p.Density, size = Math.Min(box.Width, box.Height), stroke = Math.Max(4 * d, size * 0.09f);
        var ring = new RectangleF(box.X + (box.Width - size) / 2 + stroke / 2, box.Y + (box.Height - size) / 2 + stroke / 2, size - stroke, size - stroke);
        p.G.DrawEllipse(p.Pen(p.Solid(p.Sunken(0.3)), stroke), ring);
        double f = Math.Clamp(fraction, 0, 1);
        if (f > 0.002) p.G.DrawArc(p.Pen(color, stroke), ring, -90, (float)(360 * f));
        float px = Math.Clamp(size * 0.24f / d, 14f, 28f);
        var numH = p.DisplaySize("0", px).Height;
        string caps = p.LabelText(label);
        float lh = p.LineHeight(p.Label);
        float stack = numH + 5 * d + lh, top = ring.Y + ring.Height / 2 - stack / 2;
        float rim = ring.Width / 2 - stroke / 2, far = Math.Abs(top + numH + 5 * d + lh / 2 - (ring.Y + ring.Height / 2)) + lh / 2;
        float chord = far < rim ? 2 * MathF.Sqrt(rim * rim - far * far) : 0;
        bool labelFits = !dropTight || p.Measure(caps, p.Label) <= chord - 2 * d;
        if (!labelFits) top = ring.Y + ring.Height / 2 - numH / 2;
        var inner = ring.Inflated(-stroke, 0);
        float vw = p.DisplaySize(value, px).Width;
        if (vw > inner.Width) px *= inner.Width / vw;
        p.Display(value, px, valueColor, new RectangleF(inner.X, top, inner.Width, numH), HAlign.Center, VAlign.Bottom);
        if (labelFits) p.Text(caps, p.Label, p.P.Muted, new RectangleF(inner.X, top + numH + 5 * d, inner.Width, lh), HAlign.Center, VAlign.Center, false);
    }
}
