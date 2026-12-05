using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Core.SimRacing.Hud.Editors;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class TickerStandingsWidget : HudWidget
{
    public const string Ticker = "ticker", Around = "around", Classes = "classes", Scroll = "scroll";
    public const double W = 900, H = 40;
    private const int MaxClasses = 8;
    private const double Even = 0.05;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] TickerParts = { "lap", "cars" }, LineParts = { "class", "cars" };

    private static readonly string[] AroundParts = { "ahead2", "ahead1", "you", "behind1", "behind2" };

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Ticker,
            new HudChoice(Ticker, "Ticker", "The field left to right with gaps to the leader"),
            new HudChoice(Around, "Around you", "Two places each side of you with the gap and whether it's closing"),
            new HudChoice(Classes, "Class lines", "One line per class, yours always including you"),
            new HudChoice(Scroll, "Scrolling ticker", "The strip scrolls through the whole field")),
        HudOption.Bool(TitleRow.Key, TitleRow.Label, false),
        HudOption.Bool("names", "Driver names", true, "The name beside each car number"),
        FieldColumns.NameFormat with { Default = "last" },
        RowLooks.Friends,
        RowLooks.FriendColor,
        HudOption.Bool("fastest", "Fastest lap mark", true, "A line under the car with the fastest lap"),
        HudOption.Int("speed", "Scroll speed", 4, 1, 10, help: "1 is slow, 10 is fast"),
        HudOption.Bool("classDividers", "Class dividers", false, "Multiclass: cars grouped by class, with a gap and the class name between classes"),
        HudOption.Bool("gapSpacing", "Gap spacing", false, "Cars spaced along the strip by their gap to the car ahead"),
        HudOption.Bool("myLastLap", "Your last lap", true, "Under your place on your card"),
        HudOption.Int("perClass", "Cars per class", 5, 2, 12),
        HudClassFilter.Scope,
        HudClassFilter.List,
    };

    private readonly int[] _rows = new int[TelemetryFrame.MaxCars];
    private readonly float[] _widths = new float[TelemetryFrame.MaxCars];
    private readonly bool[] _shown = new bool[TelemetryFrame.MaxCars];
    private readonly int[] _classIds = new int[MaxClasses];
    private readonly int[] _grouped = new int[TelemetryFrame.MaxCars];
    private readonly float[] _lead = new float[TelemetryFrame.MaxCars], _span = new float[TelemetryFrame.MaxCars];
    private readonly bool[] _labelled = new bool[TelemetryFrame.MaxCars];
    private bool _scrolling, _pulsing;

    public override bool Animating => _scrolling || _pulsing;

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Horizontal standings")) return;
        RectangleF area;
        float d0 = p.Density;
        if (p.TitleRowShown && p.Bounds.Height - p.PillHeight - 1 - 6 * d0 >= p.LineHeight(p.Small) + 4 * d0)
            area = RectangleF.Inflate(p.Header("Standings"), 0, 3 * d0);
        else
        {
            p.Panel();
            area = p.Bounds.Inflated(-4 * d0, -3 * d0);
        }
        var standings = v.Race.Standings;
        if (standings.Count == 0)
        {
            p.Text("Standings show once cars are on track", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        _scrolling = false;
        _pulsing = false;
        switch (v.Options.Choice("style"))
        {
            case Around: DrawAround(p, v, area, standings); break;
            case Classes: DrawClasses(p, v, area, standings); break;
            case Scroll: DrawTicker(p, v, area, standings, true); break;
            default: DrawTicker(p, v, area, standings, false); break;
        }
    }

    private static bool ByClass(HudView v) => v.Options.Choice(HudClassFilter.ScopeKey) != HudClassFilter.All;

    private static string Number(TelemetryFrame f, int car) =>
        f.Session.ByCar.TryGetValue(car, out var d) && d.CarNumber.Length > 0 ? PooledText.Concat("#", d.CarNumber) : RaceFormat.Missing;

    private static Color ClassColor(HudPainter p, TelemetryFrame f, int car) => p.ClassColor(f.Session, FieldOrder.ClassOf(f, car));

    private Font ItemFont(HudPainter p, float h) => p.Fitting("0", 999, h, p.Body, p.Small, p.Tiny);

    private static readonly string[] PosSamples = { "0", "00" }, GapSamples = { "+00.0", "+00L" };

    private float _posW, _gapW;

    private static bool ClassGap(HudView v, bool byClass) => byClass || v.Frame.Session.NumCarClasses > 1;

    private static string GapText(HudPainter p, HudView v, StandingRow r, bool byClass)
    {
        double? gap = byClass ? r.GapToClassLeader : r.GapToLeader;
        int laps = byClass ? r.ClassLapsDown : r.LapsDown;
        bool leader = (byClass ? r.ClassPosition : r.Position) == 1;
        if (leader) return "Leader";
        if (laps > 0 && v.Frame.SessionKind == SessionKind.Race) return HudTable.LapsText(p, laps);
        return gap is { } g ? RaceFormat.Plus(g, 1) : RaceFormat.Missing;
    }

    private static int Pos(StandingRow r, bool byClass) => byClass ? r.ClassPosition : r.Position;

    private int Filter(HudView v, IReadOnlyList<StandingRow> standings)
    {
        int n = 0;
        for (int i = 0; i < standings.Count; i++)
            if (v.ClassShown(standings[i].CarIdx)) _rows[n++] = i;
        return n;
    }

    private void DrawTicker(HudPainter p, HudView v, RectangleF area, IReadOnlyList<StandingRow> standings, bool scroll)
    {
        float d = p.Density, gap = 0, pad = 9 * d, bar = 3 * d;
        var f = v.Frame;
        var font = ItemFont(p, area.Height);
        var bold = p.BoldOf(font);
        var posFont = HudTable.BigOf(p, font);
        bool byClass = ByClass(v);
        int n = Filter(v, standings);
        p.Need(p.Bounds.Width, p.LineHeight(posFont) + 4 * d + p.Bounds.Height - area.Height);

        _names = v.Options.Bool("names");
        _nameFormat = v.Options.Choice(FieldColumns.NameFormat.Key);
        int fastestCar = v.Options.Bool("fastest") ? FieldOrder.FastestLap(f, byClass ? f.Session.Player?.ClassId : null)?.Car ?? -1 : -1;
        int leaderRow = n > 0 ? standings[_rows[0]].CarIdx : -1;
        int leaderLap = leaderRow >= 0 ? Math.Max(f.CarLap[leaderRow], f.CarLapCompleted[leaderRow]) : 0;

        string lap = leaderLap > 0 ? PooledText.Number("", leaderLap) : RaceFormat.Missing;
        string of = f.CurrentSession?.Laps is > 0 and var total ? PooledText.Number("/ ", total) : Strips.TimeLeft(v) ?? "";
        string lapWord = p.LabelText("Lap");
        float wordW = p.Measure(lapWord, p.Label), lapNumW = p.Measure(lap, posFont), ofW = of.Length > 0 ? p.Measure(of, p.Label) : 0;
        float lapW = pad * 2 + wordW + 6 * d + lapNumW + (ofW > 0 ? 6 * d + ofW : 0);
        Span<RectangleF> boxes = stackalloc RectangleF[2];
        p.Arrange(v, "hstandings.ticker", area, true, 3 * d, TickerParts, stackalloc float[] { lapW, 0 }, boxes);
        var lapBox = boxes[0];
        p.Glow(lapBox, p.P.Accent, p.CornerRadius(4));
        p.LitFill(lapBox, p.P.Accent, p.CornerRadius(4));
        var onAccent = p.P.OnAccent;
        float lx = lapBox.X + pad;
        p.Text(lapWord, p.Label, HudPalette.Alpha(onAccent, 215), new RectangleF(lx, area.Y, wordW + 1, area.Height), HAlign.Left, VAlign.Center, false);
        lx += wordW + 6 * d;
        p.Text(lap, posFont, onAccent, new RectangleF(lx, area.Y, lapNumW + 2, area.Height), HAlign.Left, VAlign.Center, false);
        lx += lapNumW + 6 * d;
        if (ofW > 0) p.Text(of, p.Label, HudPalette.Alpha(onAccent, 215), new RectangleF(lx, area.Y, ofW + 1, area.Height), HAlign.Left, VAlign.Center, false);

        float x0 = boxes[1].X, room = boxes[1].Right - x0;
        int me = -1;
        float all = 0;
        _posW = p.Measure(n >= 10 ? PosSamples[1] : PosSamples[0], posFont);
        _gapW = Math.Max(p.Widest(GapSamples, font), p.Measure("PIT", p.Label) + 10 * d);
        bool dividers = v.Options.Bool("classDividers") && GroupByClass(v, standings, n);
        bool spacing = v.Options.Bool("gapSpacing");
        bool classGaps = dividers || ClassGap(v, byClass);
        float labelGap = 6 * d;
        double seconds = 0;
        float labels = 0;
        for (int k = 0; k < n; k++)
        {
            var r = standings[_rows[k]];
            if (r.CarIdx == f.PlayerCarIdx) me = k;
            _widths[k] = ItemWidth(p, v, r, font, bold, posFont, byClass, pad, bar);
            _shown[k] = false;
            int cls = FieldOrder.ClassOf(f, r.CarIdx);
            _labelled[k] = dividers && (k == 0 || FieldOrder.ClassOf(f, standings[_rows[k - 1]].CarIdx) != cls);
            _lead[k] = _labelled[k] ? LabelWidth(p, f, cls) + labelGap : 0;
            labels += _lead[k];
            if (spacing && k > 0 && !_labelled[k]) seconds += Apart(standings[_rows[k - 1]], r, classGaps, out int laps) is { } s && laps == 0 ? Math.Min(StripSpacing.Cap, s) : laps > 0 ? StripSpacing.Cap : 0;
            all += _widths[k] + (k > 0 ? gap : 0);
        }
        float perSecond = !spacing ? 0 : all + labels <= room ? StripSpacing.PerSecond(room, all + labels, seconds, 14 * d) : 2.5f * d;
        all = 0;
        for (int k = 0; k < n; k++)
        {
            if (spacing && k > 0 && !_labelled[k])
                _lead[k] += StripSpacing.Lead(Apart(standings[_rows[k - 1]], standings[_rows[k]], classGaps, out int laps), laps, perSecond);
            _span[k] = _widths[k] + _lead[k];
            all += _span[k] + (k > 0 ? gap : 0);
        }
        if (scroll && all > room && n > 0)
        {
            DrawScrolling(p, v, standings, n, boxes[1], area, font, bold, posFont, byClass, pad, bar, fastestCar);
            return;
        }
        if (all <= room)
        {
            for (int k = 0; k < n; k++) _shown[k] = true;
        }
        else if (n > 0) Window(n, me, room, gap, 12 * d);
        float x = x0;
        bool first = true;
        for (int k = 0; k < n; k++)
        {
            if (!_shown[k]) continue;
            if (k > 0 && !_shown[k - 1])
            {
                float cx = x + 3 * d;
                for (int dot = 0; dot < 3; dot++) p.Dot(cx + dot * 3 * d, area.Y + area.Height / 2, 1 * d, p.P.Faint);
                x += 12 * d;
            }
            else if (!first && _lead[k] <= 0) p.Divider(x, area.Y + 4 * d, area.Bottom - 4 * d);
            first = false;
            x = Lead(p, v, standings, k, x, area);
            var r = standings[_rows[k]];
            DrawItem(p, v, r, new RectangleF(x, area.Y, _widths[k], area.Height), font, bold, posFont, byClass, pad, bar, r.CarIdx == fastestCar);
            x += _widths[k] + gap;
        }
    }

    private void DrawScrolling(HudPainter p, HudView v, IReadOnlyList<StandingRow> standings, int n, RectangleF strip, RectangleF area, Font font, Font bold, Font posFont, bool byClass, float pad, float bar, int fastestCar)
    {
        float d = p.Density, loop = MathF.Round(28 * d);
        float total = loop;
        for (int k = 0; k < n; k++) total += _span[k];
        _scrolling = true;
        float speed = 15 * d * Math.Clamp(v.Options.Int("speed"), 1, 10);
        float offset = (float)(Environment.TickCount64 * (double)speed / 1000 % total);
        var state = p.G.Save();
        p.G.SetClip(strip, CombineMode.Intersect);
        (_clipLeft, _clipRight) = (strip.X, strip.Right);
        float x = strip.X - offset;
        int at = 0;
        for (int guard = 0; x < strip.Right && guard < n * 3 + 3; guard++)
        {
            if (at == n)
            {
                float cx = x + loop / 2;
                p.Dot(cx, area.Y + area.Height / 2, 2 * d, p.P.Accent);
                x += loop;
                at = 0;
                continue;
            }
            if (x + _span[at] > strip.X)
            {
                if (at > 0 && _lead[at] <= 0) p.Divider(x, area.Y + 4 * d, area.Bottom - 4 * d);
                float ix = Lead(p, v, standings, at, x, area);
                var r = standings[_rows[at]];
                DrawItem(p, v, r, new RectangleF(ix, area.Y, _widths[at], area.Height), font, bold, posFont, byClass, pad, bar, r.CarIdx == fastestCar);
            }
            x += _span[at];
            at++;
        }
        p.G.Restore(state);
        (_clipLeft, _clipRight) = (float.NegativeInfinity, float.PositiveInfinity);
    }

    private float Lead(HudPainter p, HudView v, IReadOnlyList<StandingRow> standings, int k, float x, RectangleF area)
    {
        float lead = _lead[k];
        if (lead <= 0) return x;
        float d = p.Density;
        var f = v.Frame;
        float mid = area.Y + area.Height / 2;
        if (_labelled[k])
        {
            int cls = FieldOrder.ClassOf(f, standings[_rows[k]].CarIdx);
            float lw = LabelWidth(p, f, cls), lh = p.LineHeight(p.Label) + 4 * d;
            if (Inside(x + 3 * d, x + lw)) p.Pill(new RectangleF(x + 3 * d, mid - lh / 2, lw - 3 * d, lh), ClassLabel(f, cls), p.ClassColor(f.Session, cls), p.Label);
        }
        else if (lead > 10 * d)
            p.Line(x + 4 * d, mid, x + lead - 4 * d, mid, HudPalette.Alpha(p.P.LineStrong, 110), 1);
        return x + lead;
    }

    private float LabelWidth(HudPainter p, TelemetryFrame f, int cls) => p.Measure(ClassLabel(f, cls), p.Label) + 15 * p.Density;

    private static double? Apart(StandingRow ahead, StandingRow r, bool byClass, out int laps)
    {
        laps = Math.Max(0, byClass ? r.ClassLapsDown - ahead.ClassLapsDown : r.LapsDown - ahead.LapsDown);
        double? a = byClass ? (ahead.ClassPosition == 1 ? 0 : ahead.GapToClassLeader) : ahead.Position == 1 ? 0 : ahead.GapToLeader;
        double? b = byClass ? r.GapToClassLeader : r.GapToLeader;
        return a is { } x && b is { } y ? Math.Max(0, y - x) : null;
    }

    private bool GroupByClass(HudView v, IReadOnlyList<StandingRow> standings, int n)
    {
        var f = v.Frame;
        int count = 0;
        for (int k = 0; k < n; k++)
        {
            int cls = FieldOrder.ClassOf(f, standings[_rows[k]].CarIdx);
            if (Array.IndexOf(_classIds, cls, 0, count) < 0 && count < MaxClasses) _classIds[count++] = cls;
        }
        if (count < 2) return false;
        int m = 0;
        for (int c = 0; c < count; c++)
            for (int k = 0; k < n; k++)
                if (FieldOrder.ClassOf(f, standings[_rows[k]].CarIdx) == _classIds[c]) _grouped[m++] = _rows[k];
        if (m < n) return false;
        Array.Copy(_grouped, _rows, m);
        return true;
    }

    private void Window(int n, int me, float room, float gap, float split)
    {
        float used = _span[0];
        int centre = Math.Max(1, me);
        if (centre >= n || used > room) { if (used <= room) _shown[0] = true; return; }
        float first = _span[centre] + gap + (centre > 1 ? split : 0);
        if (used + first > room)
        {
            if (me > 0 && _span[me] <= room) _shown[me] = true;
            else _shown[0] = true;
            return;
        }
        _shown[0] = true;
        used += first;
        _shown[centre] = true;
        int lo = centre, hi = centre;
        bool grew = true;
        while (grew)
        {
            grew = false;
            if (hi + 1 < n && used + _span[hi + 1] + gap <= room)
            {
                used += _span[++hi] + gap;
                _shown[hi] = true;
                grew = true;
            }
            if (lo > 1)
            {
                float extra = _span[lo - 1] + gap - (lo - 1 == 1 ? split : 0);
                if (used + extra <= room)
                {
                    used += extra;
                    _shown[--lo] = true;
                    grew = true;
                }
            }
        }
    }

    private bool _names = true;
    private string _nameFormat = "last";

    private string ItemName(HudPainter p, TelemetryFrame f, int car) =>
        car == f.PlayerCarIdx ? "You" : _names && ShownName(f, car) is { Length: > 0 } last ? PooledText.Concat(Number(f, car), " ", last) : Number(f, car);

    private string ShownName(TelemetryFrame f, int car) =>
        _nameFormat == "last" ? Strips.Short(f, car) : f.Session.ByCar.TryGetValue(car, out var d) && d.Name.Length > 0 ? RaceFormat.Name(d.Name, _nameFormat) : "";

    private static Color? FriendInk(HudPainter p, HudView v, int car) =>
        car != v.Frame.PlayerCarIdx && RowLooks.On(v, RowLooks.Friends) && v.Frame.Session.ByCar.TryGetValue(car, out var d) && RowLooks.IsFriend(v.Settings.Friends, d.CarNumber, d.Name)
            ? RowLooks.Picked(p, v, RowLooks.FriendColor) ?? (p.P.Night ? p.P.Accent : p.P.GoodText) : null;

    private float ItemWidth(HudPainter p, HudView v, StandingRow r, Font font, Font bold, Font posFont, bool byClass, float pad, float bar)
    {
        float d = p.Density;
        var f = v.Frame;
        float pos = Math.Max(_posW, p.Measure(PooledText.Number("", Math.Max(0, Pos(r, byClass))), posFont));
        float name = p.Measure(ItemName(p, f, r.CarIdx), r.CarIdx == f.PlayerCarIdx ? bold : font);
        float w = pad * 2 + pos + 7 * d + bar + 7 * d + name + 10 * d;
        float tail = f.CarOnPitRoad[r.CarIdx] ? _gapW : Math.Max(_gapW, p.Measure(GapText(p, v, r, ClassGap(v, byClass)), font));
        return MathF.Ceiling(w + tail);
    }

    private void DrawItem(HudPainter p, HudView v, StandingRow r, RectangleF box, Font font, Font bold, Font posFont, bool byClass, float pad, float bar, bool fastest)
    {
        var f = v.Frame;
        float d = p.Density;
        bool me = r.CarIdx == f.PlayerCarIdx;
        if (me)
        {
            p.YouRow(box);
            var line = new RectangleF(box.X, box.Bottom - 3 * d, box.Width, 3 * d);
            p.Glow(line, p.P.Accent);
            p.Fill(line, p.P.Accent);
        }
        var ink = me ? p.P.PlayerText : p.P.Heading;
        float x = box.X + pad;
        string pos = PooledText.Number("", Math.Max(0, Pos(r, byClass)));
        float pw = Math.Max(_posW, p.Measure(pos, posFont));
        if (Inside(x + pw - p.Measure(pos, posFont), x + pw)) p.Text(pos, posFont, ink, new RectangleF(x, box.Y, pw + 1, box.Height), HAlign.Right, VAlign.Center, false);
        x += pw + 7 * d;
        float lh = p.LineHeight(font);
        p.Fill(new RectangleF(x, box.Y + (box.Height - lh) / 2 + 1, bar, lh - 2), ClassColor(p, f, r.CarIdx), bar / 2);
        x += bar + 7 * d;
        string name = ItemName(p, f, r.CarIdx);
        float nw = p.Measure(name, me ? bold : font);
        float tailW = f.CarOnPitRoad[r.CarIdx] ? _gapW : Math.Max(_gapW, p.Measure(GapText(p, v, r, ClassGap(v, byClass)), font));
        float nameW = Math.Max(0, Math.Min(nw + 2, box.Right - pad - tailW - x));
        if (Inside(x, x + nameW)) p.Text(name, me ? bold : font, me ? p.P.PlayerText : FriendInk(p, v, r.CarIdx) ?? p.P.Text, new RectangleF(x, box.Y, nameW, box.Height), HAlign.Left, VAlign.Center);
        var tail = new RectangleF(box.Right - pad - tailW, box.Y, tailW, box.Height);
        if (fastest) p.Fill(new RectangleF(box.X + 2 * d, box.Bottom - 2 * d, box.Width - 4 * d, 2 * d), p.P.Fastest);
        if (f.CarOnPitRoad[r.CarIdx])
        {
            float cw = p.Measure("PIT", p.Label) + 10 * d, ch = p.LineHeight(p.Label) + 3 * d;
            if (Inside(tail.Right - cw, tail.Right)) HudTable.Tag(p, new RectangleF(tail.Right - cw, box.Y + (box.Height - ch) / 2, cw, ch), "PIT", p.P.Heading, HudPalette.On(p.P.Heading));
            return;
        }
        string gap = GapText(p, v, r, ClassGap(v, byClass));
        bool leader = (ClassGap(v, byClass) ? r.ClassPosition : r.Position) == 1;
        var c = me ? p.P.PlayerText : leader ? p.P.Faint : p.P.Muted;
        if (Inside(tail.Right - p.Measure(gap, font), tail.Right)) p.Text(gap, font, c, tail, HAlign.Right, VAlign.Center, false);
    }

    private float _clipLeft = float.NegativeInfinity, _clipRight = float.PositiveInfinity;

    private bool Inside(float left, float right) => left >= _clipLeft - 0.5f && right <= _clipRight + 0.5f;

    private void DrawAround(HudPainter p, HudView v, RectangleF area, IReadOnlyList<StandingRow> standings)
    {
        float d = p.Density, gap = 3 * d;
        var f = v.Frame;
        int meCar = f.PlayerCarIdx;
        var myRow = v.Race.StandingOf(meCar);
        bool multi = f.Session.NumCarClasses > 1;
        int myClass = FieldOrder.ClassOf(f, meCar);
        int n = 0, me = -1;
        for (int i = 0; i < standings.Count; i++)
        {
            if (multi && FieldOrder.ClassOf(f, standings[i].CarIdx) != myClass) continue;
            if (standings[i].CarIdx == meCar) me = n;
            _rows[n++] = i;
        }
        p.Need(p.Bounds.Width, p.LineHeight(p.Bold) + p.LineHeight(p.Small) + 9 * d + p.Bounds.Height - area.Height);
        if (me < 0 || myRow is not { } mine)
        {
            p.Text("Shows once you're in the standings", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        int first = Math.Max(0, Math.Min(me - 2, n - 5));
        double? lapTime = FieldOrder.LapTimeOf(f, meCar);
        Span<RectangleF> boxes = stackalloc RectangleF[5];
        p.Arrange(v, "hstandings.around", area, true, gap, AroundParts, stackalloc float[] { 0, 0, 0, 0, 0 }, boxes);
        for (int slot = 0; slot < 5; slot++)
        {
            var box = boxes[slot];
            int k = first + slot;
            if (k < 0 || k >= n) { p.Fill(box, HudPalette.Alpha(p.P.LineStrong, 40), p.CornerRadius(4)); continue; }
            var r = standings[_rows[k]];
            if (k == me) DrawYou(p, v, box, mine, multi);
            else DrawNeighbour(p, v, box, r, mine, k < me, multi, lapTime);
        }
    }

    private static void CardTop(HudPainter p, RectangleF box, Color c) =>
        p.Fill(new RectangleF(box.X, box.Y, box.Width, MathF.Max(1.5f, 2 * p.Density)), HudPalette.Alpha(c, 210));

    private static (float Top, float LineA, float LineB, bool Two) CardLines(HudPainter p, RectangleF box)
    {
        float a = p.LineHeight(p.Bold), b = p.LineHeight(p.Small);
        bool two = box.Height >= a + b + 2 * p.Density;
        float top = two ? box.Y + (box.Height - a - b) / 2 + p.Density : box.Y;
        return (top, two ? a : box.Height, b, two);
    }

    private void DrawYou(HudPainter p, HudView v, RectangleF box, StandingRow mine, bool multi)
    {
        float d = p.Density;
        var f = v.Frame;
        p.YouRow(box);
        CardTop(p, box, ClassColor(p, f, mine.CarIdx));
        var inner = box.Inflated(-10 * d, 0);
        var (top, la, lb, two) = CardLines(p, box);
        string tag = RaceFormat.Pos(multi ? mine.ClassPosition : mine.Position);
        float tw = p.Measure(tag, p.Bold);
        p.Text(tag, p.Bold, p.P.PlayerText, new RectangleF(inner.X, top, tw + 1, la), HAlign.Left, VAlign.Center, false);
        p.Text("You", p.SmallBold, p.P.PlayerText, new RectangleF(inner.X + tw + 6 * d, top, Math.Max(0, inner.Right - inner.X - tw - 6 * d), la), HAlign.Left, VAlign.Center);
        if (!two || !v.Options.Bool("myLastLap")) return;
        double last = f.CarLastLap[mine.CarIdx];
        string text = PooledText.Concat("Last lap ", RaceFormat.LapTime(last > 0 ? last : null));
        p.Text(text, p.Small, HudPalette.Alpha(p.P.PlayerText, 200), new RectangleF(inner.X, top + la, inner.Width, lb), HAlign.Left, VAlign.Center);
    }

    private static string Trend(double perLap, bool ahead, HudPainter p, out Color color)
    {
        bool closing = perLap < 0;
        string phrase = ahead ? closing ? "you're catching" : "pulling away" : closing ? "closing in" : "dropping back";
        color = closing == ahead ? p.P.GoodText : p.P.DangerText;
        return PooledText.Concat(phrase, ", ", PooledText.Number("", Math.Abs(perLap), "0.0", Inv, " s a lap"));
    }

    private void DrawNeighbour(HudPainter p, HudView v, RectangleF box, StandingRow r, StandingRow mine, bool ahead, bool multi, double? lapTime)
    {
        float d = p.Density;
        var f = v.Frame;
        p.Tile(box);
        var cls = ClassColor(p, f, r.CarIdx);
        CardTop(p, box, cls);
        var inner = box.Inflated(-10 * d, 0);
        var (top, la, lb, two) = CardLines(p, box);
        double? gap = (multi ? r.GapToClassLeader : r.GapToLeader) is { } g && (multi ? mine.GapToClassLeader : mine.GapToLeader) is { } m ? m - g : null;
        int lapsApart = (multi ? mine.ClassLapsDown : mine.LapsDown) - (multi ? r.ClassLapsDown : r.LapsDown);
        string gapText = lapsApart != 0 && f.SessionKind == SessionKind.Race ? HudTable.LapsText(p, lapsApart)
            : gap is { } gg ? PooledText.Number("", Math.Abs(gg), "0.0", Inv, " " + Core.Services.CapsUnits.S) : RaceFormat.Missing;
        double? perLap = v.Race.Gaps.Trend(r.CarIdx) is { } t && lapTime is { } lt ? t * lt : null;
        string name = f.Session.ByCar.TryGetValue(r.CarIdx, out var dr) ? RaceFormat.Name(dr.Name.Length > 0 ? dr.Name : dr.TeamName, "initial") : RaceFormat.Missing;
        string tag = RaceFormat.Pos(multi ? r.ClassPosition : r.Position);
        float tw = p.Measure(tag, p.Bold), gw = p.Measure(gapText, p.Bold);
        p.Text(tag, p.Bold, cls, new RectangleF(inner.X, top, tw + 1, la), HAlign.Left, VAlign.Center, false);
        p.Text(gapText, p.Bold, p.P.Heading, new RectangleF(inner.Right - gw - 1, top, gw + 1, la), HAlign.Right, VAlign.Center, false);
        float nameX = inner.X + tw + 6 * d, nameR = inner.Right - gw - 6 * d;
        if (nameR - nameX >= 24 * d) p.Text(name, p.SmallBold, p.P.Heading, new RectangleF(nameX, top, nameR - nameX, la), HAlign.Left, VAlign.Center);
        if (!two) return;
        float y = top + la;
        string where = ahead ? "ahead" : "behind";
        float ww = p.Measure(where, p.Small);
        p.Text(where, p.Small, p.P.Faint, new RectangleF(inner.Right - ww - 1, y, ww + 1, lb), HAlign.Right, VAlign.Center, false);
        if (perLap is { } pl && Math.Abs(pl) >= Even && lapsApart == 0)
        {
            string trend = Trend(pl, ahead, p, out var color);
            float room = inner.Width - ww - 6 * d;
            if (p.Measure(trend, p.Small) <= room) p.Text(trend, p.Small, color, new RectangleF(inner.X, y, room, lb), HAlign.Left, VAlign.Center, false);
        }
    }

    private void DrawClasses(HudPainter p, HudView v, RectangleF area, IReadOnlyList<StandingRow> standings)
    {
        float d = p.Density, gap = 3 * d;
        var f = v.Frame;
        int count = 0;
        for (int i = 0; i < standings.Count && count < MaxClasses; i++)
        {
            int cls = FieldOrder.ClassOf(f, standings[i].CarIdx);
            if (!v.ClassShown(standings[i].CarIdx) || Array.IndexOf(_classIds, cls, 0, count) >= 0) continue;
            _classIds[count++] = cls;
        }
        var font = p.Small;
        var bold = p.SmallBold;
        float lineH = p.LineHeight(bold) + 6 * d;
        p.Need(p.Bounds.Width, count * lineH + (count - 1) * gap + p.Bounds.Height - area.Height);
        if (count == 0) return;
        int myClass = FieldOrder.ClassOf(f, f.PlayerCarIdx);
        int lines = Math.Clamp((int)((area.Height + gap) / (lineH + gap)), 1, count);
        if (lines < count)
        {
            int mine = Array.IndexOf(_classIds, myClass, 0, count);
            if (mine >= lines) _classIds[lines - 1] = myClass;
        }
        float h = Math.Min(lineH + 6 * d, (area.Height - gap * (lines - 1)) / lines);
        float top = area.Y + (area.Height - h * lines - gap * (lines - 1)) / 2;
        float pillW = 0;
        for (int k = 0; k < lines; k++) pillW = Math.Max(pillW, p.Measure(ClassLabel(f, _classIds[k]), p.Label));
        pillW += 12 * d;
        for (int k = 0; k < lines; k++)
            DrawClassLine(p, v, new RectangleF(area.X, top + k * (h + gap), area.Width, h), _classIds[k], pillW, standings, font, bold);
    }

    private static string ClassLabel(TelemetryFrame f, int classId)
    {
        var drivers = f.Session.Drivers;
        for (int i = 0; i < drivers.Count; i++)
            if (drivers[i].ClassId == classId && drivers[i].Races) return drivers[i].ClassLabel;
        return "";
    }

    private void DrawClassLine(HudPainter p, HudView v, RectangleF line, int classId, float pillW, IReadOnlyList<StandingRow> standings, Font font, Font bold)
    {
        float d = p.Density, gap = 3 * d, pad = 7 * d;
        var f = v.Frame;
        var color = p.ClassColor(f.Session, classId);
        Span<RectangleF> boxes = stackalloc RectangleF[2];
        p.Arrange(v, "hstandings.classes", line, true, gap, LineParts, stackalloc float[] { pillW, 0 }, boxes);
        p.Pill(boxes[0], ClassLabel(f, classId), color, p.Label);
        float x0 = boxes[1].X, room = boxes[1].Right - x0;
        int n = 0, me = -1;
        for (int i = 0; i < standings.Count; i++)
        {
            if (FieldOrder.ClassOf(f, standings[i].CarIdx) != classId) continue;
            if (standings[i].CarIdx == f.PlayerCarIdx) me = n;
            float w = pad * 2 + p.Measure(PooledText.Number("", Math.Max(0, standings[i].ClassPosition)), bold) + 5 * d + (standings[i].CarIdx == f.PlayerCarIdx ? p.Measure("You", bold) : p.Measure(Number(f, standings[i].CarIdx), font));
            _widths[n] = MathF.Ceiling(w);
            _rows[n++] = i;
        }
        string moreSample = "+00 more";
        float moreW = p.Measure(moreSample, font) + 6 * d;
        int shown = 0;
        float used = 0;
        while (shown < n && used + _widths[shown] + (shown > 0 ? gap : 0) <= room - moreW) { used += _widths[shown] + (shown > 0 ? gap : 0); shown++; }
        if (shown == n)
        {
            shown = 0; used = 0;
            while (shown < n && used + _widths[shown] + (shown > 0 ? gap : 0) <= room) { used += _widths[shown] + (shown > 0 ? gap : 0); shown++; }
        }
        shown = Math.Min(shown, v.Options.Int("perClass"));
        bool swap = me >= shown && shown > 0;
        if (swap)
            while (shown > 1 && Sum(shown - 1, gap) + gap + _widths[me] > room - moreW) shown--;
        float x = x0;
        for (int s = 0; s < shown; s++)
        {
            int k = swap && s == shown - 1 ? me : s;
            var r = standings[_rows[k]];
            bool isMe = k == me;
            var box = new RectangleF(x, line.Y, _widths[k], line.Height);
            if (isMe)
            {
                p.YouRow(box);
                if (p.IsPreview && !p.ReducedMotion) YouPulse(p, v, box);
            }
            else p.Tile(box);
            string pos = PooledText.Number("", Math.Max(0, r.ClassPosition));
            float pw = p.Measure(pos, bold);
            p.Text(pos, bold, isMe ? p.P.PlayerText : p.P.Heading, new RectangleF(box.X + pad, box.Y, pw + 2, box.Height), HAlign.Left, VAlign.Center, false);
            p.Text(isMe ? "You" : Number(f, r.CarIdx), isMe ? bold : font, isMe ? p.P.PlayerText : p.P.Text, new RectangleF(box.X + pad + pw + 5 * d, box.Y, box.Right - box.X - pad - pw - 5 * d, box.Height), HAlign.Left, VAlign.Center, false);
            x += _widths[k] + gap;
        }
        int hidden = n - shown;
        if (hidden > 0) p.Text(PooledText.Number("+", hidden, " more"), font, p.P.Faint, new RectangleF(x + 3 * d, line.Y, Math.Max(0, boxes[1].Right - x - 3 * d), line.Height), HAlign.Left, VAlign.Center);
    }

    private void YouPulse(HudPainter p, HudView v, RectangleF box)
    {
        _pulsing = true;
        float wave = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * (v.Now % PulsePeriod) / PulsePeriod));
        int alpha = (int)MathF.Round(wave * 90 / 6) * 6;
        if (alpha > 0) p.Fill(box, HudPalette.Alpha(p.P.Player, alpha));
    }

    private const double PulsePeriod = 1.8;

    private float Sum(int count, float gap)
    {
        float s = 0;
        for (int i = 0; i < count; i++) s += _widths[i] + (i > 0 ? gap : 0);
        return s;
    }
}
