using System.Drawing;
using System.Globalization;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class TrafficWidget : HudWidget
{
    public const string Ladder = "ladder", Timeline = "timeline", Rear = "rear", Chevrons = "chevrons";

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Ladder,
            new HudChoice(Ladder, "Ladder", "You in the middle row; a rail places each car by its gap"),
            new HudChoice(Timeline, "Timeline", "Cars on a line from behind to ahead; the most urgent car spelled out underneath"),
            new HudChoice(Rear, "Rear strip", "A thin line behind you: faster cars coming up, each with the seconds until it reaches you"),
            new HudChoice(Chevrons, "Chevron stack", "One chevron per closing car in its class color: pointing back for cars behind, forward for cars you're catching")),
        TitleRow,
        HudOption.Number("window", "Within", 6, 1, 30, 0.5, Units.S),
        HudOption.Int("max", "Cars at most", 5, 1, 12),
        HudOption.Bool("sameClass", "Include my class", false),
        HudOption.Bool("hero", "Next car summary", true, "The time until the next car reaches you, with its name and pace in words"),
        HudOption.Bool("legend", "Column names", true),
        HudOption.Bool("highlight", "Highlight the next car", true),
        HudOption.Bool("scaleLabels", "Scale labels", true),
        HudOption.Bool("corner", "Corner they reach you", false, "The turn where each closing car will likely reach you, if both keep this pace"),
    };

    private const double TextEvery = 0.3, MeetWithin = 120, LeaveMargin = 0.5, NowWithin = 0.3;
    private const string BlueFlag = "BLUE FLAG";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string Seconds = " " + Core.Services.Units.S, Behind = Seconds + " behind", Ahead = Seconds + " ahead", BothWays = Seconds + " both ways";

    private readonly List<(int Car, double Gap)> _cars = new(), _shown = new();
    private readonly List<int> _order = new();
    private readonly List<bool> _threats = new(), _closings = new();
    private readonly List<RectangleF> _placed = new();
    private readonly TrafficMotion _motion = new();
    private readonly double[] _gap = new double[TelemetryFrame.MaxCars], _gapText = new double[TelemetryFrame.MaxCars], _textAt = new double[TelemetryFrame.MaxCars];
    private readonly double?[] _meet = new double?[TelemetryFrame.MaxCars];
    private readonly bool[] _threat = new bool[TelemetryFrame.MaxCars], _closing = new bool[TelemetryFrame.MaxCars], _inside = new bool[TelemetryFrame.MaxCars];
    private readonly double?[] _rate = new double?[TelemetryFrame.MaxCars];
    private readonly string?[] _corner = new string?[TelemetryFrame.MaxCars];
    private readonly int[] _faster = new int[TelemetryFrame.MaxCars];
    private int? _urgent;
    private float _blue;

    public override bool HasContent(HudView v) => Gather(v) > 0;

    private int Gather(HudView v)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        _cars.Clear();
        if ((uint)me >= TelemetryFrame.MaxCars || f.AloneOnTrack) return 0;
        double window = v.Options.Number("window");
        bool same = v.Options.Bool("sameClass");
        int myClass = FieldOrder.ClassOf(f, me);
        double? myLap = FieldOrder.LapTimeOf(f, me);
        for (int i = 0; i < TelemetryFrame.MaxCars; i++)
        {
            bool was = _inside[i];
            _inside[i] = false;
            if (i == me || !f.CarActive(i) || f.CarOnPitRoad[i] || !same && FieldOrder.ClassOf(f, i) == myClass) continue;
            if (FieldOrder.GapSeconds(f, me, i, v.Race.Profile) is not { } g || Math.Abs(g) > window + (was ? LeaveMargin : 0)) continue;
            if (PullingAway(g, v.Race.Gaps.Trend(i), Faster(FieldOrder.LapTimeOf(f, i), myLap))) continue;
            _inside[i] = true;
            _cars.Add((i, g));
        }
        _cars.Sort((a, b) => Math.Abs(a.Gap).CompareTo(Math.Abs(b.Gap)));
        return _cars.Count;
    }

    internal static bool Faster(double? lap, double? mine) => lap is { } l && mine is { } m && l < m * 0.98;

    internal static bool PullingAway(double gap, double? trend, bool faster) => faster && gap > 0 && trend is > 0.01;

    internal static void LadderOrder(IReadOnlyList<(int Car, double Gap)> cars, List<int> order)
    {
        order.Clear();
        for (int i = 0; i < cars.Count; i++) if (cars[i].Gap > 0) Insert(cars, order, 0, i);
        int you = order.Count;
        order.Add(-1);
        for (int i = 0; i < cars.Count; i++) if (cars[i].Gap <= 0) Insert(cars, order, you + 1, i);
    }

    private static void Insert(IReadOnlyList<(int Car, double Gap)> cars, List<int> order, int from, int index)
    {
        int at = from;
        while (at < order.Count && cars[order[at]].Gap >= cars[index].Gap) at++;
        order.Insert(at, index);
    }

    internal static int? PickUrgent(int? current, IReadOnlyList<(int Car, double Gap)> cars, IReadOnlyList<bool> threat, IReadOnlyList<bool> closing)
    {
        int best = -1, held = -1;
        for (int i = 0; i < cars.Count && best < 0; i++) if (threat[i]) best = i;
        for (int i = 0; i < cars.Count && best < 0; i++) if (closing[i]) best = i;
        for (int i = 0; i < cars.Count; i++) if (cars[i].Car == current) held = i;
        if (held < 0 || !closing[held] || best >= 0 && threat[best] && !threat[held]) return best < 0 ? null : cars[best].Car;
        return current;
    }

    internal static float TimelineX(double gap, double window, float left, float width) =>
        left + (float)((Math.Clamp(gap, -window, window) + window) / (2 * window)) * width;

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Traffic")) return;
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        string style = v.Options.Choice("style");
        bool timeline = style == Timeline;
        bool corner = v.Options.Bool("corner");
        double window = v.Options.Number("window");
        float d = p.Density;
        _motion.Begin(v.Now, p.ReducedMotion);
        var area = p.Header("Traffic");
        float blue = f.Flags.HasFlag(RaceFlags.Blue) ? 1 : 0;
        _blue = _motion.Fresh ? blue : _motion.Toward(_blue, blue);
        if (p.TitleRowShown && _blue > 0.02f) BlueBadge(p);
        float heroH = v.Options.Bool("hero") ? HeroHeight(p) : 0;
        if (style == Rear) p.NeedBelow(area, RearHeight(p, v));
        else if (style == Chevrons) p.NeedBelow(area, ChevronsHeight(p, v));
        else if (timeline) p.NeedBelow(area, heroH + AxisHeight(p));
        else p.NeedBelow(area, heroH + (v.Options.Bool("legend") ? LegendHeight(p) : 0) + RowHeight(p) * v.Options.Int("max") + 4 * d);
        _shown.Clear();
        _threats.Clear();
        _closings.Clear();
        if ((uint)me < TelemetryFrame.MaxCars)
        {
            Gather(v);
            double? myLap = FieldOrder.LapTimeOf(f, me);
            int max = v.Options.Int("max");
            for (int i = 0; i < _cars.Count; i++)
            {
                var (car, gap) = _cars[i];
                double? trend = v.Race.Gaps.Trend(car);
                bool closing = trend is < -0.01;
                bool threat = Faster(FieldOrder.LapTimeOf(f, car), myLap) && gap < 0 && closing;
                bool seen = _motion.Visible(car, out _, out _);
                _gap[car] = gap;
                _closing[car] = closing;
                _threat[car] = threat;
                _faster[car] = Faster(FieldOrder.LapTimeOf(f, car), myLap) ? 1 : Faster(myLap, FieldOrder.LapTimeOf(f, car)) ? -1 : 0;
                if (_motion.Fresh || !seen || v.Now - _textAt[car] >= TextEvery || v.Now < _textAt[car])
                {
                    _textAt[car] = v.Now;
                    _gapText[car] = gap;
                    _meet[car] = closing ? v.Race.Gaps.TimeToCatch(car, gap) : null;
                    _rate[car] = closing && trend is { } tr && myLap is { } l ? -tr * l : null;
                    _corner[car] = corner && _meet[car] is { } meet && meet < MeetWithin ? CornerAt(v, meet, myLap) : null;
                }
            }
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < _cars.Count && _shown.Count < max; i++)
                {
                    var (car, gap) = _cars[i];
                    int rank = _threat[car] ? 0 : _closing[car] ? 1 : 2;
                    if (rank != pass) continue;
                    _shown.Add((car, gap));
                    _threats.Add(_threat[car]);
                    _closings.Add(_closing[car]);
                }
            SortByMeet();
            _urgent = PickUrgent(_urgent, _shown, _threats, _closings);
        }
        int? next = _urgent ?? (_shown.Count > 0 ? _shown[0].Car : null);
        if (style == Rear) DrawRear(p, v, f, area, window, next);
        else if (style == Chevrons) DrawChevrons(p, v, f, area, window, next);
        else if (timeline) DrawTimeline(p, v, f, area, window, heroH, next);
        else DrawLadder(p, v, f, area, window, heroH, next);
    }

    private void SortByMeet()
    {
        for (int i = 1; i < _shown.Count; i++)
        {
            var item = _shown[i];
            bool threat = _threats[i], closing = _closings[i];
            double key = Key(item.Car, item.Gap);
            int j = i - 1;
            while (j >= 0 && Key(_shown[j].Car, _shown[j].Gap) > key)
            {
                _shown[j + 1] = _shown[j];
                _threats[j + 1] = _threats[j];
                _closings[j + 1] = _closings[j];
                j--;
            }
            _shown[j + 1] = item;
            _threats[j + 1] = threat;
            _closings[j + 1] = closing;
        }
    }

    private double Key(int car, double gap) => Math.Abs(gap) < NowWithin ? -1 : _meet[car] is { } t ? t : 10000 + Math.Abs(gap);

    private static readonly string[] Blocks = { "hero", "list" };
    private static readonly string[] LadderParts = { "class", "name", "status", "gap" };
    private static readonly string[] TimelineParts = { "hero", "axis" };

    private static float HeroHeight(HudPainter p) => MathF.Ceiling(Math.Max(p.LineHeight(p.Huge), p.LineHeight(p.Bold) + p.LineHeight(p.Small) + 4 * p.Density) + 12 * p.Density);

    private static float LegendHeight(HudPainter p) => MathF.Ceiling(p.LineHeight(p.Label) + 6 * p.Density);

    private static float AxisHeight(HudPainter p) => 86 * p.Density;

    private bool IsNow(int car) => Math.Abs(_gapText[car]) < NowWithin;

    private static string Secs(double s) => PooledText.Number("", s, s < 10 ? "0.0" : "0", Inv);

    private void DrawHero(HudPainter p, TelemetryFrame f, RectangleF r, double window, int? next)
    {
        float d = p.Density;
        var big = p.Huge;
        var inner = r.Inflated(-4 * d, 0);
        if (next is not { } car)
        {
            float cw = MathF.Ceiling(p.Measure("Clear", big) + 2);
            p.Text("Clear", big, p.P.GoodText, new RectangleF(inner.X, inner.Y, cw, inner.Height), HAlign.Left, VAlign.Center, false);
            p.Text(PooledText.Number("No other class within ", window, "0.#", Inv, Seconds), p.Small, p.P.Muted, RectangleF.FromLTRB(inner.X + cw + 12 * d, inner.Y, inner.Right, inner.Bottom), HAlign.Left, VAlign.Center);
            return;
        }
        bool now = IsNow(car), behind = _gapText[car] < 0;
        double? meet = _meet[car];
        string value;
        string? unit = null;
        if (now) value = p.LabelText("Now");
        else if (meet is { } t && t < MeetWithin)
        {
            value = Secs(t);
            unit = Units.S;
        }
        else
        {
            value = PooledText.Number("", Math.Abs(_gapText[car]), "0.0", Inv);
            unit = Units.S;
        }
        bool hot = now || meet is < 5;
        var tone = hot ? p.P.WarnText : p.P.Heading;
        float vw = MathF.Ceiling(p.Measure(value, big) + (unit is null ? 2 : p.Measure(unit, p.SmallBold) + 4 * d));
        var valueBox = new RectangleF(inner.X, inner.Y, vw, inner.Height);
        if (unit is null) p.Text(value, big, tone, valueBox, HAlign.Left, VAlign.Center, false);
        else p.Number(value, unit, big, tone, valueBox, HAlign.Left, VAlign.Center);
        float x = inner.X + vw + 12 * d, lh1 = p.LineHeight(p.Bold), lh2 = p.LineHeight(p.Small), top = inner.Y + (inner.Height - lh1 - lh2 - 2 * d) / 2;
        if (x > inner.Right - 40 * d) return;
        var pill = PillBox(x, top, lh1, d);
        ClassPill(p, f, pill, car, 1);
        p.Text(NameOf(f, car), p.Bold, p.P.Heading, RectangleF.FromLTRB(pill.Right + 6 * d, top, inner.Right, top + lh1));
        var say = RectangleF.FromLTRB(x, top + lh1 + 2 * d, inner.Right, top + lh1 + 2 * d + lh2);
        if (now)
        {
            p.Text(behind ? "Passing you now · let them by" : "Alongside now · you're passing them", p.Small, p.P.WarnText, say);
            return;
        }
        string kind = _faster[car] > 0 ? "Faster class" : _faster[car] < 0 ? "Slower class" : "Same pace";
        string gapWords = PooledText.Number("", Math.Abs(_gapText[car]), "0.0", Inv, behind ? Behind : Ahead);
        if (_corner[car] is { } turn) gapWords = PooledText.Concat(gapWords, behind ? " · reaches you at " : " · you reach them at ", turn);
        string text = _rate[car] is { } rate
            ? PooledText.Concat(kind, behind ? PooledText.Number(", gaining ", rate, "0.0", Inv, " " + Core.Services.Units.S + " a lap · ") : PooledText.Number(", you gain ", rate, "0.0", Inv, " " + Core.Services.Units.S + " a lap · "), gapWords)
            : PooledText.Concat(kind, " · not closing · ", gapWords);
        p.Text(text, p.Small, p.P.Muted, say);
    }

    private void DrawLadder(HudPainter p, HudView v, TelemetryFrame f, RectangleF area, double window, float heroH, int? next)
    {
        float d = p.Density, rowH = RowHeight(p), h = rowH - 2 * d, legendH = LegendHeight(p);
        bool hero = heroH > 0 && area.Height >= heroH + legendH + rowH;
        Span<RectangleF> blocks = stackalloc RectangleF[2];
        p.Arrange(v, "traffic.ladder.parts", area, false, 0, Blocks, stackalloc float[] { hero ? heroH : -1, 0 }, blocks);
        if (hero)
        {
            DrawHero(p, f, blocks[0], window, next);
            float sy = MathF.Round(blocks[0].Y > blocks[1].Y ? blocks[0].Y : blocks[0].Bottom) + 0.5f;
            p.Line(area.X - 4 * d, sy, area.Right + 4 * d, sy, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        }
        var list = hero ? blocks[1] : area;
        bool legend = v.Options.Bool("legend") && list.Height >= legendH + rowH * 2;
        bool highlight = v.Options.Bool("highlight");
        int fits = Math.Max(1, (int)((list.Height - (legend ? legendH : 0) + 2 * d) / rowH));
        if (_shown.Count > fits) _shown.RemoveRange(fits, _shown.Count - fits);
        float top = list.Y + (legend ? legendH : 0) + 2 * d;
        for (int i = 0; i < _shown.Count; i++) _motion.Show(_shown[i].Car, top + i * rowH);
        _motion.End();

        Span<RectangleF> cols = stackalloc RectangleF[4];
        p.Arrange(v, "traffic.ladder", RectangleF.FromLTRB(list.X, list.Y, list.Right - 2 * d, list.Bottom), true, 0, LadderParts, stackalloc float[] { 50 * d, 0, (v.Options.Bool("corner") ? 122 : 86) * d, 56 * d }, cols);
        float left = cols[0].X, right = cols[0].Right;
        for (int i = 1; i < cols.Length; i++)
        {
            left = Math.Min(left, cols[i].X);
            right = Math.Max(right, cols[i].Right);
        }
        if (legend)
        {
            var lf = p.Label;
            var lc = p.LabelColor;
            p.Text(p.LabelText("Class"), lf, lc, new RectangleF(cols[0].X + 4 * d, list.Y, cols[0].Width, legendH), HAlign.Left, VAlign.Center, false);
            p.Text(p.LabelText("Driver"), lf, lc, new RectangleF(cols[1].X, list.Y, cols[1].Width, legendH), HAlign.Left, VAlign.Center, false);
            p.Text(p.LabelText("Reaches you"), lf, lc, new RectangleF(cols[2].X - 20 * d, list.Y, cols[2].Width + 20 * d, legendH), HAlign.Right, VAlign.Center, false);
            p.Text(p.LabelText("Gap"), lf, lc, new RectangleF(cols[3].X, list.Y, cols[3].Width - 8 * d, legendH), HAlign.Right, VAlign.Center, false);
        }
        if (_shown.Count == 0)
        {
            p.Text(PooledText.Number("Clear for ", window, "0.#", Inv, Seconds), p.Small, p.P.Muted, new RectangleF(left, top, right - left, h), HAlign.Center);
            return;
        }
        int row = 0;
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            if (!_motion.Visible(car, out float y, out float a)) continue;
            var band = new RectangleF(left - 4 * d, y, right - left + 8 * d, h);
            if (highlight && car == next)
            {
                p.Gradient(band, Faded(HudPalette.Alpha(p.P.Warn, 46), a), Faded(HudPalette.Alpha(p.P.Warn, 0), a));
                p.Fill(new RectangleF(band.X, y, 3 * d, h), Faded(p.P.Warn, a));
            }
            else if (row++ % 2 == 1) p.Fill(band, Faded(HudPalette.Alpha(p.P.Heading, 5), a));
            ClassPill(p, f, PillBox(cols[0].X + 4 * d, y, h, d), car, a);
            p.Text(NameOf(f, car), p.Body, Faded(p.P.Text, a), RectangleF.FromLTRB(cols[1].X, y, cols[1].Right, y + h));
            bool now = IsNow(car);
            string status = now ? "now" : !_closing[car] ? "" : _meet[car] is { } t && t < MeetWithin ? _corner[car] is { } turn ? PooledText.Concat(turn, " · ", PooledText.Concat(Secs(t), Seconds)) : PooledText.Concat("in ", Secs(t), Seconds) : "closing";
            p.Text(status, now ? p.SmallBold : p.Small, Faded(now ? p.P.WarnText : p.P.Muted, a), RectangleF.FromLTRB(cols[2].X - 20 * d, y, cols[2].Right, y + h), HAlign.Right);
            p.Text(PooledText.Number(_gapText[car] > 0 ? "+" : "−", Math.Abs(_gapText[car]), "0.0", Inv), p.Font(16f, true), Faded(highlight && car == next ? p.P.WarnText : p.P.Heading, a), RectangleF.FromLTRB(cols[3].X, y, cols[3].Right - 8 * d, y + h), HAlign.Right);
        }
    }

    private void DrawTimeline(HudPainter p, HudView v, TelemetryFrame f, RectangleF area, double window, float heroH, int? next)
    {
        float d = p.Density;
        foreach (var (car, _) in _shown) _motion.Show(car, 0);
        _motion.End();
        float axisH = AxisHeight(p);
        bool hero = heroH > 0 && area.Height >= heroH + 52 * d;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "traffic.timeline", area, false, 0, TimelineParts, stackalloc float[] { hero ? heroH : -1, 0 }, parts);
        if (hero)
        {
            DrawHero(p, f, parts[0], window, next);
            float sy = MathF.Round(parts[0].Y > parts[1].Y ? parts[0].Y : parts[0].Bottom) + 0.5f;
            p.Line(area.X - 4 * d, sy, area.Right + 4 * d, sy, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        }
        var axis = hero ? parts[1] : area;
        bool labels = axis.Height >= axisH * 0.85f, words = labels && v.Options.Bool("scaleLabels"), caption = words && axis.Height >= axisH;
        double most = 0;
        foreach (var (car, _) in _shown) if (_meet[car] is { } t && t < MeetWithin) most = Math.Max(most, t);
        double span = most <= 20 ? 20 : most <= 40 ? 40 : most <= 60 ? 60 : MeetWithin;
        float ay = axis.Y + (labels ? 34 * d : axis.Height / 2), left = area.X + 18 * d, youX = area.Right - 14 * d, end = youX - 22 * d;
        p.Gradient(new RectangleF(left, ay - 3 * d, youX - left, 6 * d), HudPalette.Alpha(p.P.LineStrong, 120), HudPalette.Alpha(p.P.Warn, 90), 3 * d);
        var tiny = p.Tiny;
        float lh = p.LineHeight(tiny);
        for (int k = 0; k <= 4; k++)
        {
            double m = span * k / 4;
            float x = At(m, span, left, end);
            p.Fill(new RectangleF(x, ay + 6 * d, 1, 5 * d), p.P.LineStrong);
            if (!words) continue;
            string label = k == 0 ? "here" : PooledText.Number("", m, "0", Inv, Seconds);
            p.Text(label, tiny, p.P.Faint, new RectangleF(x - 24 * d, ay + 12 * d, 48 * d, lh), HAlign.Center, VAlign.Center, false);
        }
        if (caption) p.Text("Time until they reach you →", tiny, p.P.Faint, new RectangleF(left, axis.Bottom - lh - 4 * d, area.Width - 36 * d, lh));
        if (p.P.Dark) p.Dot(youX, ay, 10 * d, HudPalette.Alpha(p.P.Player, 60));
        p.Dot(youX, ay, 7.5f * d, p.P.Heading);
        p.Dot(youX, ay, 6 * d, p.P.Player);
        if (words) p.Text(p.LabelText("You"), p.Label, p.P.AccentText, new RectangleF(youX - 20 * d, ay - 13 * d - p.LineHeight(p.Label), 40 * d, p.LineHeight(p.Label)), HAlign.Center, VAlign.Center, false);
        _placed.Clear();
        foreach (var (car, _) in _shown) TimelineCar(p, f, car, ay, span, left, end, labels, youX);
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
            if (!_motion.Live(car)) TimelineCar(p, f, car, ay, span, left, end, labels, youX);
        if (_shown.Count == 0 && !hero) p.Text(PooledText.Number("Clear for ", window, "0.#", Inv, BothWays), p.Small, p.P.Faint, new RectangleF(left, ay - 20 * d, end - left, 14 * d), HAlign.Center);
    }

    private static float At(double m, double span, float left, float end) => end - (float)Math.Clamp(m / span, 0, 1) * (end - left);

    private void TimelineCar(HudPainter p, TelemetryFrame f, int car, float ay, double span, float left, float end, bool pills, float youX)
    {
        if (!_motion.Visible(car, out _, out float a)) return;
        float d = p.Density;
        float x;
        if (IsNow(car)) x = youX - 14 * d;
        else if (_meet[car] is { } t && t < MeetWithin) x = At(t, span, left, end);
        else return;
        var color = ClassColor(p, f, car);
        bool hot = IsNow(car) || _meet[car] is < 6;
        if (hot && p.P.Dark) p.Dot(x, ay, 11 * d, Faded(HudPalette.Alpha(color, 70), a));
        p.Dot(x, ay, 7.5f * d, Faded(HudPalette.Alpha(p.P.Bg, 230), a));
        p.Dot(x, ay, 6 * d, Faded(color, a));
        var arrow = Faded(HudPalette.Alpha(color, 150), a);
        p.Line(x + 9 * d, ay, x + 17 * d, ay, arrow, 1.5f * d);
        p.Line(x + 17 * d, ay, x + 13.5f * d, ay - 3 * d, arrow, 1.5f * d);
        p.Line(x + 17 * d, ay, x + 13.5f * d, ay + 3 * d, arrow, 1.5f * d);
        if (!pills) return;
        var pillFont = p.Font(10, true);
        string label = f.Session.ByCar.GetValueOrDefault(car)?.ClassLabel ?? "";
        float pw = p.Measure(label, pillFont) + 10 * d, ph = 16 * d;
        var upBox = new RectangleF(x - pw / 2, ay - 9 * d - ph, pw, ph);
        var downBox = new RectangleF(x - pw / 2, ay + 9 * d, pw, ph);
        bool upFree = true, downFree = true;
        foreach (var taken in _placed)
        {
            if (taken.IntersectsWith(upBox.Inflated(2 * d, 0))) upFree = false;
            if (taken.IntersectsWith(downBox.Inflated(2 * d, 0))) downFree = false;
        }
        if (!upFree && !downFree) return;
        var box = upFree ? upBox : downBox;
        _placed.Add(box);
        p.Pill(box, label, Faded(color, a), pillFont, Faded(HudPalette.On(color), a));
    }

    private static float RowHeight(HudPainter p) => p.LineHeight(p.Body) * 1.4f * p.Density;

    private static float Round(HudPainter p, float r) => p.Look.Corner > 0 ? r * p.Density : 0;

    private static RectangleF PillBox(float x, float rowY, float rowH, float d) => new(x, rowY + (rowH - 18 * d) / 2, 40 * d, 18 * d);

    private static Color Faded(Color c, float alpha) => HudPalette.Alpha(c, (int)Math.Round(c.A * Math.Clamp(alpha, 0, 1)));

    private static Color ClassColor(HudPainter p, TelemetryFrame f, int car) => p.ClassColor(f.Session, f.Session.ByCar.GetValueOrDefault(car)?.ClassId ?? 0);

    private static string NameOf(TelemetryFrame f, int car) => f.Session.ByCar.GetValueOrDefault(car)?.Name ?? PooledText.Number("Car ", car);

    private static void ClassPill(HudPainter p, TelemetryFrame f, RectangleF r, int car, float alpha)
    {
        var bg = ClassColor(p, f, car);
        p.Pill(r, f.Session.ByCar.GetValueOrDefault(car)?.ClassLabel ?? "", Faded(bg, alpha), p.Font(11, true), Faded(HudPalette.On(bg), alpha));
    }

    private void BlueBadge(HudPainter p)
    {
        float d = p.Density, h = 18 * d;
        var font = p.Font(11, true);
        float w = p.Measure(BlueFlag, font) + 16 * d;
        var r = new RectangleF(p.Bounds.Width - 8 * d - w, (p.PillHeight - h) / 2, w, h);
        p.Pill(r, BlueFlag, Faded(HudPalette.FlagBlue, _blue), font, Faded(Color.White, _blue));
    }
}

internal sealed partial class RadarWidget : HudWidget
{
    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Lanes,
            new HudChoice(Lanes, "Lanes", "Ahead, behind and beside you in three lanes"),
            new HudChoice(TrackStyle, "Track radar", "Round, all the way around you, on the shape of the track, so corners and the other side of a hairpin show. Halo until the track has a map"),
            new HudChoice(HaloStyle, "Halo", "Round, all the way around you, with the cars straightened into lanes and a ring that lights up toward close cars. Works without a track map"),
            new HudChoice(SidesStyle, "Side bars", "Only two thin bars at the widget's left and right edges, filling where a car is alongside. Make the widget as wide as your screen to put them at its sides"),
            new HudChoice(ArcStyle, "Rear arc", "A half circle behind you that fills toward cars closing from behind, and at its ends for cars alongside")),
        HudOption.Number("range", "Range", 20, 8, 80, 1, Units.M, "How far around you cars show"),
        HudOption.Bool("distances", "Distances", true, "To the nearest car ahead and behind"),
        HudOption.Bool("tickLabels", "Distance labels", true),
        HudOption.Bool("rings", "Distance rings", true),
        HudOption.Bool("sideMarks", "Red edge for a car beside you", true),
        HudOption.Bool("word", "Car left / right word", true, "Car left, Car right or 3 wide under the radar"),
        HudOption.Bool("sideLanes", "Cars beside you in a lane", true, "From iRacing's car left / car right warning. A car keeps the side it came alongside on; two cars arriving level at once may swap"),
        HudOption.Bool("offTrack", "Off-track cars", true, "Ringed in amber. iRacing says a car is off the track, not where it went, so it stays on the track's line"),
        HudOption.Bool("glow", "Glow toward close cars", true, "On the rim, in the direction of each car within range"),
        HudOption.Bool("arrows", "Arrows for cars just out of range", true, "On the rim, up to about twice the range"),
        HudOption.Choice("carColors", "Car colors", "distance", new HudChoice("distance", "By how close"), new HudChoice("class", "By class"),
            new HudChoice(RadarSteps.Choice, "Distance steps", "One color for far cars, one for close and one for very close, at distances you set")),
        RadarSteps.CloseAt,
        RadarSteps.TouchAt,
        RadarSteps.FarColor,
        RadarSteps.CloseColor,
        RadarSteps.TouchColor,
        HudOption.Choice("carShape", "Car shape", "block",
            new HudChoice("block", "Block"), new HudChoice("gt", "GT"), new HudChoice("proto", "Prototype"), new HudChoice("open", "Open wheel"), new HudChoice("stock", "Stock car"), new HudChoice("dot", "Dot")),
        HudOption.Bool("overlap", "Overlap amount", false, "How far alongside the nearest car beside you is, in car lengths. Car length is learned from your first few overlaps, so it shows once that's known"),
        RadarRingLook.Count,
        RadarRingLook.Opacity,
        RadarClosing.On,
        RadarClosing.Speed,
    };

    private const float ClosingRate = 0.2f;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const double NearMetres = 3, CloseMetres = 8;

    private readonly RadarSlide _slide = new();
    private readonly List<(double Offset, double Lateral)> _placed = new();
    private readonly double[] _shift = new double[TelemetryFrame.MaxCars], _width = new double[TelemetryFrame.MaxCars];
    private readonly Dictionary<int, (double Offset, double At, double Rate)> _rates = new();
    private readonly PointF[] _marker = new PointF[3];
    private readonly PointF[] _closing = new PointF[4];

    private bool _near;

    public override bool HasContent(HudView v)
    {
        if (!v.Frame.Driving) return _near = false;
        if (RadarModel.Alongside(v.Frame.Sides) > 0) return _near = true;
        double range = v.Options.Number("range");
        return _near = v.Race.Radar.Gather(v.Frame, _near ? range + Math.Max(3, range * 0.15) : range).Count > 0;
    }

    private double Rate(int car, double offset, double now)
    {
        if (!_rates.TryGetValue(car, out var last) || now < last.At || now - last.At > 1) { _rates[car] = (offset, now, 0); return 0; }
        if (now - last.At < 0.01) return last.Rate;
        double closing = (Math.Abs(last.Offset) - Math.Abs(offset)) / (now - last.At);
        double rate = last.Rate + (closing - last.Rate) * 0.25;
        _rates[car] = (offset, now, rate);
        return rate;
    }

    private static Color CarColor(HudPainter p, double offset, double lateral, double range)
    {
        double k = Math.Min(1, Math.Abs(lateral));
        double inline = Math.Clamp(1 - Math.Abs(offset) / range + 0.3, 0.3, 1);
        var hue = HudPalette.Mix(p.P.Warn, p.P.Danger, k);
        return HudPalette.Mix(p.PanelColor, hue, inline + (1 - inline) * k);
    }

    private static Color LaneColor(HudPainter p, HudView v, int car, double offset, double lateral, double range, double? length)
    {
        string mode = v.Options.Choice("carColors");
        if (mode == RadarSteps.Choice) return RadarSteps.For(p, v.Options, Math.Abs(lateral) >= 0.5 ? 0 : Math.Max(0, Math.Abs(offset) - (length ?? RadarAround.DefaultCarLength)));
        if (mode == "class" && v.Frame.Session.ByCar.TryGetValue(car, out var driver)) return p.ClassColor(v.Frame.Session, driver.ClassId);
        return CarColor(p, offset, lateral, range);
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v)) return;
        string style = v.Options.Choice("style");
        if (style == SidesStyle)
        {
            DrawSides(p, v);
            return;
        }
        if (style == ArcStyle)
        {
            DrawArc(p, v);
            return;
        }
        if (style != Lanes)
        {
            DrawAround(p, v, style);
            return;
        }
        var f = v.Frame;
        double range = v.Options.Number("range"), now = v.Now;
        var cars = WithSample(p, v, v.Race.Radar.Gather(f, range));
        double? length = v.Race.Radar.CarLength;
        p.Panel();
        float pad = 8 * p.Density;
        var parts = WordParts(p, v, "radar.lanes", p.Bounds.Inflated(-pad, -pad));
        var area = parts.Radar;
        float laneW = Math.Min(area.Width / 3, area.Height * 0.24f), carW = laneW * 0.62f;
        float cx = area.X + area.Width / 2, cy = area.Y + area.Height / 2;
        float scale = (float)(area.Height / 2 / range);
        float meH = length is { } l ? (float)(l * scale) : carW * 1.8f;
        carW = Math.Min(carW, Math.Max(meH * 0.5f, laneW * 0.3f));
        var edge = RadarAroundDraw.Edge(p);
        int body = Body(v);

        _placed.Clear();
        double leftK = 0, rightK = 0;
        for (int i = 0; i < cars.Count; i++)
        {
            double lateral = _slide.Lateral(cars[i].CarIdx, cars[i].Lane, now, p.ReducedMotion);
            _placed.Add((cars[i].Offset, lateral));
            if (lateral < 0) leftK = Math.Max(leftK, -lateral); else rightK = Math.Max(rightK, lateral);
        }
        _slide.Prune(now);
        if (length is { } carLength) RadarModel.Split(_placed, carLength, _shift, _width);
        else for (int i = 0; i < _placed.Count; i++) { _shift[i] = 0; _width[i] = 1; }

        SideWash(p, cx - laneW, laneW, area, leftK);
        SideWash(p, cx + laneW, laneW, area, rightK);
        var sides = cars.Count > 0 && cars[^1].CarIdx == SampleCar ? SampleSides(cars[^1].Offset, length ?? RadarAround.DefaultCarLength) : f.Sides;
        bool marks = v.Options.Bool("sideMarks");
        if (marks && sides is CarSides.Left or CarSides.LeftRight or CarSides.TwoLeft) SideBar(p, Math.Max(p.Bounds.X + 2 * p.Density, cx - laneW * 1.5f - 1), area, sides == CarSides.TwoLeft);
        if (marks && sides is CarSides.Right or CarSides.LeftRight or CarSides.TwoRight) SideBar(p, Math.Min(p.Bounds.Right - 2 * p.Density, cx + laneW * 1.5f + 1) - BarWidth(p, sides == CarSides.TwoRight), area, sides == CarSides.TwoRight);
        var guide = HudPalette.Alpha(p.P.LineStrong, 230);
        p.Line(cx - laneW / 2, area.Y, cx - laneW / 2, area.Bottom, guide);
        p.Line(cx + laneW / 2, area.Y, cx + laneW / 2, area.Bottom, guide);
        double tick = range <= 30 ? 5 : 10;
        var tiny = p.Tiny;
        float th = p.LineHeight(tiny), labelRoom = cx - laneW / 2 - 4 * p.Density - area.X;
        bool tickLabels = v.Options.Bool("tickLabels");
        for (double m = tick; m <= range; m += tick)
        {
            float up = cy - (float)(m * scale), down = cy + (float)(m * scale);
            Tick(p, cx, laneW, up);
            Tick(p, cx, laneW, down);
            if (!tickLabels || Math.Abs(m % 10) > 1e-6) continue;
            string label = PooledText.Number("", m, "0", Inv);
            if (p.Measure(label, tiny) + 2 > labelRoom) continue;
            if (up - th / 2 >= area.Y) p.Text(label, tiny, p.P.Faint, new RectangleF(area.X, up - th / 2, labelRoom, th), HAlign.Left, VAlign.Center, false);
            if (down + th / 2 <= area.Bottom) p.Text(label, tiny, p.P.Faint, new RectangleF(area.X, down - th / 2, labelRoom, th), HAlign.Left, VAlign.Center, false);
        }

        RadarCar? ahead = null, behind = null;
        bool closing = v.Options.Bool("closingArrows");
        double closingAt = RadarClosing.MetresPerSecond(v.Options);
        bool sampled = false;
        for (int i = 0; i < cars.Count; i++)
        {
            var c = cars[i];
            var (offset, lateral) = _placed[i];
            if (closing && c.Offset < 0 && (p.IsPreview ? !sampled : RadarClosing.Fast(Rate(c.CarIdx, c.Offset, now), closingAt)))
            {
                sampled = true;
                float cxCar = cx + (float)lateral * laneW + (float)_shift[i] * carW * 0.27f;
                float front = cy - (float)(offset * scale) - meH / 2 - 2 * p.Density;
                float size = Math.Clamp(carW * 0.45f, 4 * p.Density, 8 * p.Density);
                if (front - size * 1.4f > area.Y) RadarClosing.Draw(p, cxCar, front - size * 0.6f, 0, size, _closing);
            }
            var color = LaneColor(p, v, c.CarIdx, offset, lateral, range, length);
            float w = carW * (float)_width[i], x = cx + (float)lateral * laneW + (float)_shift[i] * carW * 0.27f;
            if (c.Lane == RadarLane.Inline)
            {
                if (c.Offset > 0 && ahead is null) ahead = c;
                if (c.Offset < 0 && behind is null) behind = c;
            }
            if (length is null && Math.Abs(lateral) < 0.5)
            {
                float y = cy - (float)(offset * scale);
                p.Fill(new RectangleF(x - w / 2, y - 1.5f * p.Density, w, 3 * p.Density), color);
                continue;
            }
            float top = length is null ? cy - meH / 2 : cy - (float)(offset * scale) - meH / 2;
            RadarAroundDraw.Silhouette(p, new RectangleF(x - w / 2, top + 1, w, Math.Max(2, meH - 2)), color, edge, null, body);
        }
        RadarAroundDraw.Silhouette(p, new RectangleF(cx - carW / 2, cy - meH / 2, carW, meH), p.P.Heading, edge, p.P.Player, body);

        if (v.Options.Bool("distances"))
        {
            var font = p.Font(12, true);
            float lh = p.LineHeight(font), marker = 6 * p.Density, tx = cx + laneW / 2 + 5;
            var textBox = new RectangleF(tx + marker + 2, 0, area.Right - tx - marker - 2, lh);
            if (textBox.Width >= p.Measure("00 M", font))
            {
                Distance(p, v, ahead, length, now, font, textBox, tx, marker, cy, scale, area);
                Distance(p, v, behind, length, now, font, textBox, tx, marker, cy, scale, area);
            }
        }
        Word(p, parts.Word, sides, true, Overlap(v, cars, length));
    }

    private static readonly string[] WordIds = { "radar", "word" };

    internal static float WordHeight(HudPainter p) => MathF.Ceiling(p.LineHeight(p.Label) + 8 * p.Density);

    internal static (RectangleF Radar, RectangleF Word) WordParts(HudPainter p, HudView v, string group, RectangleF area)
    {
        float wordH = WordHeight(p);
        bool word = v.Options.Bool("word") && area.Height >= wordH * 4;
        Span<RectangleF> boxes = stackalloc RectangleF[2];
        p.Arrange(v, group, area, false, 4 * p.Density, WordIds, stackalloc float[] { 0, word ? wordH : -1 }, boxes);
        return (word ? boxes[0] : area, word ? boxes[1] : RectangleF.Empty);
    }

    internal static string? SideWord(CarSides sides) => sides switch
    {
        CarSides.Left => "Car left",
        CarSides.Right => "Car right",
        CarSides.LeftRight or CarSides.TwoLeft or CarSides.TwoRight => "3 wide",
        _ => null,
    };

    internal static void Word(HudPainter p, RectangleF r, CarSides sides, bool clear, string? overlap = null)
    {
        if (r.Width <= 0) return;
        float d = p.Density;
        var font = p.Font(11f, true);
        if (SideWord(sides) is not { } word)
        {
            if (clear) p.Text("clear", p.Small, p.P.Faint, r, HAlign.Center, VAlign.Center, false);
            return;
        }
        string text = p.LabelText(word);
        float w = MathF.Min(r.Width, MathF.Ceiling(p.Measure(text, font) + 14 * d)), h = MathF.Min(r.Height, MathF.Ceiling(p.LineHeight(font) + 4 * d));
        float extra = overlap is null ? 0 : MathF.Ceiling(p.Measure(overlap, p.SmallBold) + 2);
        if (extra > 0 && w + 6 * d + extra > r.Width)
        {
            extra = 0;
            text = p.LabelText(overlap!);
            w = MathF.Min(r.Width, MathF.Ceiling(p.Measure(text, font) + 14 * d));
        }
        float x0 = r.X + (r.Width - w - (extra > 0 ? 6 * d + extra : 0)) / 2;
        if (extra > 0) p.Text(overlap!, p.SmallBold, p.P.DangerText, new RectangleF(x0 + w + 6 * d, r.Y, extra, r.Height), HAlign.Left, VAlign.Center, false);
        var box = new RectangleF(x0, r.Y + (r.Height - h) / 2, w, h);
        p.Glow(box, p.P.Danger, p.CornerRadius(4));
        p.Pill(box, text, p.P.Danger, font, HudPalette.On(p.P.Danger));
    }

    private static void SideWash(HudPainter p, float center, float laneW, RectangleF area, double k)
    {
        if (k > 0.01) p.Fill(new RectangleF(center - laneW / 2 + 2, area.Y, laneW - 4, area.Height), HudPalette.Alpha(p.P.Danger, (int)(41 * k)));
    }

    private static float BarWidth(HudPainter p, bool two) => (two ? 5 : 3) * p.Density;

    private static void SideBar(HudPainter p, float x, RectangleF area, bool two) =>
        p.Fill(new RectangleF(x, area.Y, BarWidth(p, two), area.Height), p.P.Danger, p.CornerRadius(3));

    private static void Tick(HudPainter p, float cx, float laneW, float y)
    {
        p.Line(cx - laneW / 2 - 3, y, cx - laneW / 2, y, p.P.Faint);
        p.Line(cx + laneW / 2, y, cx + laneW / 2 + 3, y, p.P.Faint);
    }

    private void Distance(HudPainter p, HudView v, RadarCar? car, double? length, double now, Font font, RectangleF textBox, float tx, float marker, float cy, float scale, RectangleF area)
    {
        if (car is not { } c) return;
        float lh = textBox.Height;
        float y = Math.Clamp(cy - (float)(c.Offset * scale), area.Y + lh / 2, area.Bottom - lh / 2);
        double gap = Math.Max(0, Math.Abs(c.Offset) - (length ?? RadarAround.DefaultCarLength));
        string text = RaceFormat.Distance(gap, v.Units);
        var ink = gap < NearMetres ? p.P.DangerText : gap < CloseMetres ? p.P.WarnText : p.P.Muted;
        p.Text(length is null ? RaceFormat.About(text) : text, font, ink, textBox with { Y = y - lh / 2 }, HAlign.Left, VAlign.Center, false);
        if (Rate(c.CarIdx, c.Offset, now) <= ClosingRate) return;
        float d = c.Offset > 0 ? 1 : -1, h = marker / 2;
        _marker[0] = new PointF(tx, y - h * d);
        _marker[1] = new PointF(tx + marker, y - h * d);
        _marker[2] = new PointF(tx + marker / 2, y + h * d);
        p.G.FillPolygon(p.Brush(ink), _marker);
    }
}

