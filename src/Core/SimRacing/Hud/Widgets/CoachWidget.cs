using System.Drawing;
using System.Globalization;
using Units = Core.Services.CapsUnits;
using Core.Config;
using Core.Services;
using Core.SessionStats;
using Core.SimRacing.Coach;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class CoachWidget : HudWidget
{
    public const string Strip = "strip", Call = "call", RacingLine = "line", Compare = "compare", Debrief = "debrief", Card = "card";
    private const double BoardsM = 200, PastBrakeM = 50, StraightM = 250, TrailM = 160, AheadM = 260, BehindM = 120, OnLineM = 0.5, LineRangeM = 4, BrakeRangeM = 30, SteerRangeDeg = 140;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Strip,
            new HudChoice(Strip, "Coach strip", "One call per turn from your own laps, with your pace, your pedals and the turn coming up"),
            new HudChoice(Call, "One call", "Only the call for the turn coming up, large, with the brake boards counting down"),
            new HudChoice(RacingLine, "Racing line", "A zoomed map that turns with the car: your best lap's line and yours"),
            new HudChoice(Compare, "Compare", "Your pedals, steering, line and brake point against your best lap at this spot"),
            new HudChoice(Debrief, "Lap debrief", "Your pace and the turns where this lap lost the most"),
            new HudChoice(Card, "Corner card", "A small drawing of the next corner with your best line and where you usually lose time")),
        TitleRow,
        HudOption.Bool("pace", "Show pace", true, "The lap time you're on for and the gap to your best"),
        HudOption.Bool("pedals", "Show pedals", false, "Your brake and throttle next to your best lap's at this spot"),
        HudOption.Bool("next", "Show the turn coming up", true, "A small map of the next turn with your best's brake points"),
        HudOption.Bool("boards", "Show brake boards", true, "150, 100 and 50 counting down to where your best brakes"),
        HudOption.Bool("result", "Show the result after each turn", true),
        HudOption.Bool("key", "Show the Now and Best key", true, "The marker key in the title row"),
        HudOption.Bool("cost", "Show what the turn costs", true, "The time the call's turn costs a lap, beside the turn's name"),
        HudOption.Bool("offset", "Show how far off your best line", true, "In the title row"),
        HudOption.Bool("turnsDone", "Show turns done", true),
        HudOption.Choice("callSize", "Call size", "normal", new HudChoice("normal", "Normal"), new HudChoice("large", "Large")),
        HudOption.Choice("direction", "Map direction", "turn", new HudChoice("turn", "Turns with the car"), new HudChoice("north", "North up")),
        HudOption.Choice("zoom", "Zoom", "auto", new HudChoice("auto", "Auto", "Zooms out as you speed up"), new HudChoice("close", "Close"), new HudChoice("far", "Far")),
        HudOption.Bool("chips", "Show turn chips", true, "Each turn's slowest speed on your best lap"),
        HudOption.Bool("grid", "Show grid lines", true),
        HudOption.Bool("speed", "Show speed and gear", true),
        HudOption.Bool("legend", "Show legend", true),
        HudOption.Color("brakeColor", "Braking color"),
        HudOption.Color("partColor", "Part throttle color"),
        HudOption.Color("fullColor", "Full throttle color"),
        HudOption.Set("rows", "Rows", "brake,throttle,steering,line,brakepoint,slowest", null,
            new HudChoice("brake", "Brake"), new HudChoice("throttle", "Throttle"), new HudChoice("steering", "Steering"),
            new HudChoice("line", "Line"), new HudChoice("brakepoint", "Brake point"), new HudChoice("slowest", "Slowest speed")),
        HudOption.Bool("map", "Show map", true),
        HudOption.Bool("lost", "Show most time lost", true),
        HudOption.Int("listed", "Turns listed", 3, 1, 5),
        HudOption.Bool("gained", "Show gained", true),
        HudOption.Bool("straights", "Only open on straights", false, "Shows just the top lines in braking zones and turns"),
        HudOption.Color("lostColor", "Time lost color"),
        HudOption.Color("gainedColor", "Time gained color"),
        HudOption.Color("you", "Your color", "Your bars, line and markers"),
        HudOption.Color("best", "Best color", "Your best's bars and markers"),
        HudOption.Bool("beep", "Brake beep", false, "A short tone where your best lap starts braking for each turn"),
        HudOption.Int("volume", "Beep volume", 60, 0, 100, "%") with { Slider = true },
        HudOption.Bool("brakeBar", "Brake point countdown", false, "A bar that shrinks as you get closer to your best lap's brake point"),
        HudOption.Bool("grades", "Corner grades", false, "An A to F grade per corner against your best lap"),
    };

    public static SizeF Natural(HudOptions o)
    {
        switch (o.Choice("style"))
        {
            case RacingLine:
                return new SizeF(380, 300 + (o.Bool("speed") ? 32 : 0) + (o.Bool("legend") ? 52 : 0));
            case Compare:
                var rows = o.Columns("rows");
                float h = 44;
                for (int i = 0; i < CompareIds.Length; i++)
                    if (rows.Contains(CompareIds[i])) h += RowNatural[i] + RowGap;
                return new SizeF(330, h);
            case Call:
                return new SizeF(400, 124);
            case Debrief:
                return new SizeF(480, o.Bool("map") || o.Bool("lost") || o.Bool("gained") ? 268 : 110);
            case Card:
                return new SizeF(440, 190 + (o.Bool("brakeBar") ? 36 : 0));
            default:
                float w = 400 + (o.Bool("pace") ? 226 : 0) + (o.Bool("pedals") ? 172 : 0) + (o.Bool("next") ? 140 : 0);
                return new SizeF(w, (o.Bool("result") ? 200 : 168) + (o.Bool("titleRow") ? 26 : 0));
        }
    }

    private const double SampleShift = 31;
    private static CoachPlan? _samplePlan;
    private static CoachTurnResult?[]? _sampleResults;

    private CoachPlan? _plan;
    private LapTrace? _lap;
    private double _d, _filled, _lapTime, _speed, _throttle, _brake, _steer;
    private int _gear;
    private double[]? _xs, _ys;
    private bool _hasLine, _sample;
    private int _seenCrossings = -1;
    private static int _beepedCrossings = -1;

    private CoachPlan? _verdictPlan;
    private int _verdictGroup = -2;
    private double _verdictAt = double.MaxValue;
    private string _verdict = "", _verdictTag = "";
    private int _verdictTone;
    private readonly List<(string Label, double Lost, string Why)> _worst = new();
    private double _gained;
    private int _gainedTurns;

    private readonly Dictionary<(CoachGroup Group, HudUnits Units), (string Title, string Detail, string Cost, string Said)> _calls = new();
    private readonly Dictionary<(string, int, Font), (string, string)> _splits = new();
    private PointF[] _points = new PointF[64];
    private double _viewAngle = double.NaN, _viewScale = 2.5;
    private object? _mapKey;
    private readonly List<PointF[]> _mapPieces = new();
    private PointF[] _mapLine = Array.Empty<PointF>();
    private Func<double, PointF> _mapAt = _ => PointF.Empty;
    private object? _nextKey;
    private PointF[] _nextLine = Array.Empty<PointF>();
    private Func<double, PointF> _nextAt = _ => PointF.Empty;

    private Font Lb = null!, Tx = null!, TxB = null!, Vb = null!, Vr = null!, Bg = null!;

    public override void Draw(HudPainter p, HudView v)
    {
        Lb = p.Font(12f, true);
        Tx = p.Font(14f, false);
        TxB = p.Font(14f, true);
        Vb = p.Font(16f, true);
        Vr = p.Font(15f, false);
        Bg = p.Font(26f, true);
        string style = v.Options.Choice("style");
        if (DrawWaiting(p, v, Bare(style) ? null : "Coach")) return;
        Snapshot(p, v);
        if (_plan is null || _lap is null)
        {
            DrawNotReady(p, style, null);
            return;
        }
        if (!_sample && !v.Frame.Driving)
        {
            DrawNotReady(p, style, "Waiting");
            return;
        }
        if (!_sample && v.Options.Bool("beep"))
        {
            int crossings = CoachLive.Shared.BrakeCrossings;
            if (_seenCrossings >= 0 && crossings != _seenCrossings && Interlocked.Exchange(ref _beepedCrossings, crossings) != crossings) Tone.Beep(v.Options.Int("volume"));
            _seenCrossings = crossings;
        }
        Verdicts(v);
        switch (style)
        {
            case RacingLine: DrawLine(p, v); break;
            case Compare: DrawCompare(p, v); break;
            case Debrief: DrawDebrief(p, v); break;
            case Call: DrawCall(p, v); break;
            case Card: DrawCard(p, v); break;
            default: DrawStrip(p, v); break;
        }
    }

    private void Snapshot(HudPainter p, HudView v)
    {
        var f = v.Frame;
        _sample = p.IsPreview || f.Simulated;
        if (_sample)
        {
            _samplePlan ??= CoachPlan.Build(CoachSample.Laps);
            _plan = _samplePlan;
            _lap = CoachSample.You;
            if (_plan is null) return;
            _sampleResults ??= _plan.Turns.Select(t => (CoachTurnResult?)_plan.Result(_lap, t)).ToArray();
            double t = (((v.Now + SampleShift) % _lap.LapTime) + _lap.LapTime) % _lap.LapTime;
            _d = Math.Min(_plan.Length, _lap.DistanceAtTime(t));
            _filled = _d;
            _lapTime = t;
            _speed = _lap.At(TraceChannel.Speed, _d) ?? 0;
            _throttle = _lap.At(TraceChannel.Throttle, _d) ?? 0;
            _brake = _lap.At(TraceChannel.Brake, _d) ?? 0;
            _steer = _lap.At(TraceChannel.Steering, _d) ?? 0;
            _gear = (int)(_lap.At(TraceChannel.Gear, _d) ?? 0);
            (_xs, _ys) = _plan.Line(_lap);
            _hasLine = true;
            return;
        }
        var live = CoachLive.Shared;
        live.Update(f);
        _plan = live.Plan;
        _lap = live.Lap;
        _d = f.LapDist ?? 0;
        _filled = live.Filled;
        _lapTime = f.LapCurrent ?? 0;
        _speed = f.Speed ?? 0;
        _throttle = f.Throttle ?? 0;
        _brake = f.Brake ?? 0;
        _steer = f.Steering ?? 0;
        _gear = f.Gear ?? 0;
        _xs = live.X;
        _ys = live.Y;
        _hasLine = live.HasLine && live.Filled >= 0;
    }

    private CoachTurnResult? Result(PlanTurn t)
    {
        if (_sample) return _d >= Math.Min(t.To, _plan!.Length - 1) ? _sampleResults![t.Index] : null;
        return CoachLive.Shared.Result(t.Index);
    }

    private static bool Bare(string style) => style is Call;

    private void DrawNotReady(HudPainter p, string style, string? why)
    {
        var (head, sub) = why is not null ? ("No calls off track", "Starts when you're out on track")
            : _sample ? ("No sample laps", "")
            : CoachLive.Shared.State switch
            {
                CoachState.NoStats => ("No calls yet", "Needs Session Stats to record your laps"),
                CoachState.Reading => ("Reading your laps", "For this car and track"),
                _ => (PooledText.Number("Needs ", CoachPlan.LeastLaps, " clean laps"), PooledText.Number("", CoachLive.Shared.CleanLaps, " so far in this car and track")),
            };
        RectangleF area;
        if (Bare(style))
        {
            p.Panel();
            area = p.Bounds.Inflated(-12 * p.Density, -6 * p.Density);
        }
        else area = p.Header("Coach");
        float hh = p.LineHeight(Vb), sh = p.LineHeight(Tx);
        bool two = sub.Length > 0 && area.Height >= hh + sh;
        float top = area.Y + (area.Height - hh - (two ? sh : 0)) / 2;
        p.Text(head, Vb, p.P.Muted, new RectangleF(area.X, top, area.Width, hh), HAlign.Center);
        if (two) p.Text(sub, Tx, p.P.Faint, new RectangleF(area.X, top + hh, area.Width, sh), HAlign.Center);
    }

    private string? Paused(HudView v)
    {
        if (_sample) return null;
        var f = v.Frame;
        if (f.OnPitRoad) return PitPaused;
        if (f.TrackWetness is >= 3 || f.DeclaredWet == true) return WetPaused;
        return null;
    }

    private const string PitPaused = "In the pit lane", WetPaused = "Wet track";

    private static string PausedDetail(string paused) => paused == PitPaused ? "Calls start again out on track." : "Calls paused until the track dries.";

    private void Verdicts(HudView v)
    {
        var plan = _plan!;
        if (!ReferenceEquals(plan, _verdictPlan) || _d < _verdictAt - plan.Length / 2)
        {
            _verdictPlan = plan;
            _verdictGroup = -2;
            _calls.Clear();
        }
        _verdictAt = _d;
        int done = -1;
        foreach (var g in plan.Groups)
        {
            bool all = _d >= g.To;
            foreach (var t in g.Turns) all &= Result(t) is not null;
            if (all) done = g.Index;
        }
        if (done == _verdictGroup) return;
        _verdictGroup = done;
        _worst.Clear();
        _gained = 0;
        _gainedTurns = 0;
        var picked = new List<CoachGroupResult>();
        double toBest = 0;
        foreach (var g in plan.Groups)
        {
            if (g.Index > done) break;
            if (CoachPlan.Pick(g, VsUsual) is not { } r) continue;
            picked.Add(r);
            toBest = r.Lost + g.Usual;
            foreach (var t in g.Turns)
                if (VsUsual(t) is { Lost: < -CoachPlan.EvenS } tr) { _gained += tr.Lost; _gainedTurns++; }
        }
        foreach (var r in picked.Where(r => r.Lost > CoachPlan.EvenS).OrderByDescending(r => r.Lost).Take(5))
            _worst.Add((r.Group.Label, r.Lost, r.Reason is { } why ? Short(why, v.Units) : ""));
        var last = done < 0 ? null : picked.LastOrDefault(r => r.Group.Index == done);
        _verdictTag = last is null ? "" : Tag(last, toBest) ?? "";
        _verdictTone = _verdictTag.Length == 0 ? 0 : last!.Lost > 0 ? 1 : -1;
        _verdict = done < 0 ? "No turn finished yet this lap." : last is null ? "" : _verdictTag.Length > 0 ? Why(last, v.Units) : Sentence(last, toBest, v.Units);
    }

    internal static string? Tag(CoachGroupResult r, double toBest) => toBest < CoachPlan.EvenS || Math.Abs(r.Lost) < CoachPlan.EvenS ? null
        : $"{r.Group.Label} · {Math.Abs(r.Lost).ToString("0.00", CultureInfo.CurrentCulture)} {Units.S} {(r.Lost > 0 ? "slower" : "quicker")}";

    internal static string Why(CoachGroupResult r, HudUnits u) => r.Reason is not { } why ? r.Group.Several ? $"Most in Turn {r.Most.Number}." : ""
        : r.Group.Several ? $"Most in Turn {r.Most.Number}: you {Long(why, u)} than usual." : $"You {Long(why, u)} than usual.";

    private CoachTurnResult? VsUsual(PlanTurn t) => Result(t) is { } r ? CoachPlan.VsUsual(t, r) : null;

    internal static string Sentence(CoachGroupResult r, double toBest, HudUnits u)
    {
        string size = Math.Abs(toBest < -CoachPlan.EvenS ? toBest : r.Lost).ToString("0.00", CultureInfo.CurrentCulture);
        if (toBest < -CoachPlan.EvenS) return $"{r.Group.Label}: {size} {Units.S} quicker than your best.";
        if (Math.Abs(toBest) < CoachPlan.EvenS) return $"{r.Group.Label}: level with your best.";
        if (Math.Abs(r.Lost) < CoachPlan.EvenS) return $"{r.Group.Label}: your usual pace.";
        string head = $"{r.Group.Label}: {size} {Units.S} {(r.Lost > 0 ? "slower" : "quicker")} than your usual.";
        if (r.Reason is not { } why) return r.Group.Several ? $"{head} Most in Turn {r.Most.Number}." : head;
        return r.Group.Several ? $"{head} Most in Turn {r.Most.Number}: you {Long(why, u)} than usual." : $"{head} You {Long(why, u)} than usual.";
    }

    private static string Long(CoachReason r, HudUnits u) => r.Kind switch
    {
        CoachReasonKind.Brake => $"braked {RaceFormat.Distance(Math.Abs(r.Amount), u)} {(r.Amount > 0 ? "earlier" : "later")}",
        CoachReasonKind.Throttle => $"got back on the throttle {RaceFormat.Distance(Math.Abs(r.Amount), u)} {(r.Amount > 0 ? "later" : "earlier")}",
        _ => $"were {RaceFormat.Speed(Math.Abs(r.Amount), u)} {(r.Amount < 0 ? "slower" : "faster")} at the slowest point",
    };

    private static string Short(CoachReason r, HudUnits u) => r.Kind == CoachReasonKind.Speed
        ? $"{RaceFormat.Speed(Math.Abs(r.Amount), u)} {(r.Amount < 0 ? "slower" : "faster")} at the slowest point"
        : Long(r, u);

    private (string Title, string Detail, string Cost, string Said) CallText(CoachGroup g, HudPainter p, HudUnits u)
    {
        if (_calls.TryGetValue((g, u), out var done)) return done;
        var c = g.Call;
        string detail = c.Kind switch
        {
            CoachCallKind.BrakeLater => $"Your best brakes {RaceFormat.Distance(c.Size, u)} later than you usually do.",
            CoachCallKind.CarrySpeed => $"Your best is {RaceFormat.Speed(c.Size, u)} faster at the slowest point than you usually are.",
            CoachCallKind.ThrottleSooner => $"Your best is back on the throttle {RaceFormat.Distance(c.Size, u)} sooner than you usually are.",
            CoachCallKind.NoClearCall => "You lose time here, but not the same way each lap.",
            _ => $"You're within {CoachPlan.LeastCostS.ToString("0.00", CultureInfo.CurrentCulture)} {Units.S} of your best here on average.",
        };
        string title = c.Kind switch
        {
            CoachCallKind.BrakeLater => $"Brake {RaceFormat.Distance(c.Size, u)} later",
            CoachCallKind.CarrySpeed => $"Carry {RaceFormat.Speed(c.Size, u)} more",
            CoachCallKind.ThrottleSooner => $"Throttle {RaceFormat.Distance(c.Size, u)} sooner",
            _ => c.Title,
        };
        string cost = c.Quiet ? "" : g.Several ? $"Costs {g.CallTurn.UsualLost.ToString("0.00", CultureInfo.CurrentCulture)} {Units.S} a lap in Turn {g.CallTurn.Number}" : $"Costs {g.CallTurn.UsualLost.ToString("0.00", CultureInfo.CurrentCulture)} {Units.S} a lap";
        string said = c.Quiet ? detail : g.Several
            ? $"{detail} It costs {g.CallTurn.UsualLost.ToString("0.00", CultureInfo.CurrentCulture)} {Units.S} a lap in Turn {g.CallTurn.Number}."
            : $"{detail} It costs {g.CallTurn.UsualLost.ToString("0.00", CultureInfo.CurrentCulture)} {Units.S} a lap.";
        if (_calls.Count >= 64) _calls.Clear();
        return _calls[(g, u)] = (p.LabelText(title), detail, p.LabelText(cost), said);
    }

    private (CoachGroup G, string Phase, double Start, double Goal, double D) Phase()
    {
        var plan = _plan!;
        var g = plan.GroupAhead(_d);
        double d = g.Index == 0 && _d >= plan.Groups[^1].End ? _d - plan.Length : _d;
        var f = g.First;
        var l = g.Last;
        if (f.Brake is { } bp && d < bp) return (g, "Approach", bp - BoardsM, bp, d);
        if (d < l.Apex + 10) return (g, "In", f.Brake ?? f.From, l.Apex, d);
        return (g, "Exit", l.Apex + 10, l.FullThrottle ?? l.To, d);
    }

    private double Gap() => _lapTime - _plan!.ReferenceTime(_d);

    private static Color Tone3(HudPainter p, double x) => x > CoachPlan.EvenS ? p.P.DangerText : x < -CoachPlan.EvenS ? p.P.GoodText : p.P.Muted;

    private (string, string) Lines(HudPainter p, string text, Font font, float width)
    {
        var key = (text, (int)width, font);
        if (_splits.TryGetValue(key, out var done)) return done;
        if (_splits.Count >= 64) _splits.Clear();
        int cut = -1;
        for (int i = text.IndexOf(' '); i >= 0; i = text.IndexOf(' ', i + 1))
        {
            if (p.Measure(text[..i], font) > width) break;
            cut = i;
        }
        return _splits[key] = p.Measure(text, font) <= width || cut <= 0 ? (text, "") : (text[..cut], text[(cut + 1)..]);
    }

    private static readonly string[] StripIds = { "pace", "pedals", "call", "next" };
    private static readonly string[] LineIds = { "map", "stats", "legend" };
    private static readonly string[] CompareIds = { "brake", "throttle", "steering", "line", "brakepoint", "slowest" };
    private static readonly string[] DebriefIds = { "map", "list" };
    private readonly float[] _sizes = new float[6];
    private readonly RectangleF[] _boxes = new RectangleF[6];

    private static Color Pick(HudView v, string key, Color fallback) => v.Options.ColorOf(key) ?? fallback;

    private CoachGroup Held(CoachGroup g, string phase, double d)
    {
        if (_heldGroup is { } h && !ReferenceEquals(h, g) && h.Index == g.Index && !ReferenceEquals(_heldPlan, _plan)
            && (phase != "Approach" || d >= (g.First.Brake ?? g.From) - BoardsM)) return h;
        _heldGroup = g;
        _heldPlan = _plan;
        return g;
    }

    private CoachGroup? _heldGroup;
    private CoachPlan? _heldPlan;

    private string TurnHead(HudPainter p, HudView v, CoachGroup g, string phase)
    {
        string? name = CornerName(v, g);
        if (ReferenceEquals(g, _headGroup) && phase == _headPhase && ReferenceEquals(name, _headName)) return _headText;
        _headGroup = g;
        _headPhase = phase;
        _headName = name;
        string label = PooledText.Concat(phase == "Approach" ? "Next · " : "Now · ", g.Label);
        return _headText = p.LabelText(name is null ? label : PooledText.Concat(label, " · ", name));
    }

    private CoachGroup? _headGroup;
    private string? _headPhase, _headName;
    private string _headText = "";

    private string? CornerName(HudView v, CoachGroup g)
    {
        if (_sample) return null;
        var turns = v.Race.Turns.All;
        var plan = _plan!;
        if (turns.Count == 0 || plan.Length <= 0) return null;
        if (!ReferenceEquals(plan, _namesPlan) || !ReferenceEquals(turns, _namesTurns))
        {
            _namesPlan = plan;
            _namesTurns = turns;
            if (_names.Length < plan.Groups.Count) _names = new string?[plan.Groups.Count];
            foreach (var group in plan.Groups)
            {
                string? found = null;
                double best = NameReachM;
                foreach (var (pct, name) in turns)
                {
                    if (IsNumbered(name)) continue;
                    double at = pct * plan.Length;
                    double off = at < group.First.Apex ? group.First.Apex - at : at > group.Last.Apex ? at - group.Last.Apex : 0;
                    if (off < best) { best = off; found = name; }
                }
                _names[group.Index] = found;
            }
        }
        return g.Index < _names.Length ? _names[g.Index] : null;
    }

    private const double NameReachM = 90;
    private CoachPlan? _namesPlan;
    private object? _namesTurns;
    private string?[] _names = Array.Empty<string?>();

    private static bool IsNumbered(string name)
    {
        int i = name.Length > 1 && (name[0] == 'T' || name[0] == 't') ? 1 : 0;
        if (i >= name.Length) return false;
        for (; i < name.Length; i++) if (!char.IsAsciiDigit(name[i])) return false;
        return true;
    }

    private readonly MapMarks _marks = new();

    public override void Dispose() => _marks.Dispose();

    private void Legend(HudPainter p, string title, string best)
    {
        if (!p.TitleRowShown) return;
        float s = p.Density, h = p.PillHeight, cy = h / 2, r = 4 * s;
        var font = p.Font(10.5f, true);
        string now = p.LabelText("Now"), them = p.LabelText(best);
        float nw = p.Measure(now, font) + 2, bw = p.Measure(them, font) + 2;
        float titleRight = 8 * s + p.MarkSize + 6 * s + p.Measure(p.LabelText(title), p.Font(11f, true)) + 12 * s;
        float x = p.Bounds.Width - 10 * s - bw;
        if (x - 2 * r - 17 * s - nw - 2 * r - 5 * s < titleRight)
        {
            if (best != "Best") Legend(p, title, "Best");
            return;
        }
        p.Text(them, font, p.P.Heading, new RectangleF(x, 0, bw, h), HAlign.Left, VAlign.Center, false);
        x -= r + 5 * s;
        _marks.BestRing(p, x, cy, r);
        x -= r + 12 * s + nw;
        p.Text(now, font, p.P.AccentText, new RectangleF(x, 0, nw, h), HAlign.Left, VAlign.Center, false);
        x -= r + 5 * s;
        MapMarks.NowDot(p, x, cy, r);
    }

    private void DrawStrip(HudPainter p, HudView v)
    {
        float s = p.Density;
        var o = v.Options;
        p.Header("Coach");
        if (v.Options.Bool("key")) Legend(p, "Coach", "Your best");
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        var b = RectangleF.FromLTRB(p.Bounds.X, p.Bounds.Y + top, p.Bounds.Right, p.Bounds.Bottom);
        bool result = o.Bool("result") && b.Height >= 150 * s;
        float verdictH = result ? MathF.Round(32 * s) : 0, pad = 12 * s;
        var area = new RectangleF(b.X, b.Y, b.Width, b.Height - verdictH);
        _sizes[0] = o.Bool("pace") ? 226 * s : -1;
        _sizes[1] = o.Bool("pedals") ? 172 * s : -1;
        _sizes[2] = 0;
        _sizes[3] = o.Bool("next") ? 140 * s : -1;
        float callMin = 300 * s, used = 0;
        for (int i = 0; i < 4; i++) if (_sizes[i] > 0) used += _sizes[i];
        foreach (int drop in DropOrder)
        {
            if (area.Width - used >= callMin) break;
            if (_sizes[drop] > 0) { used -= _sizes[drop]; _sizes[drop] = -1; }
        }
        p.Arrange(v, "coach.strip", area, true, 0, StripIds, _sizes.AsSpan(0, 4), _boxes.AsSpan(0, 4));
        float left = float.MaxValue;
        for (int i = 0; i < 4; i++) if (_boxes[i].Width > 0) left = Math.Min(left, _boxes[i].X);
        for (int i = 0; i < 4; i++)
            if (_boxes[i].Width > 0 && _boxes[i].X > left + 1) p.Divider(_boxes[i].X, area.Y + 6 * s, area.Bottom - 6 * s);
        if (result) p.Seam(p.Bounds, area.Bottom);
        var you = Pick(v, "you", p.P.Accent);
        var best = Pick(v, "best", p.P.Heading);
        var (g, phase, start, goal, d) = Phase();
        if (_boxes[0].Width > 0) StripPace(p, _boxes[0].Inflated(-pad, -pad));
        if (_boxes[1].Width > 0) StripPedals(p, _boxes[1].Inflated(-pad, -pad), you, best);
        if (_boxes[2].Width > 0) StripCall(p, v, _boxes[2].Inflated(-pad, -pad), g, phase, start, goal, d, true);
        if (_boxes[3].Width > 0) DrawNext(p, _boxes[3].Inflated(-pad, -pad), g);
        if (!result) return;
        bool lit = phase == "Approach" && _verdictGroup >= 0 && _d >= _plan!.Groups[Math.Min(_verdictGroup, _plan.Groups.Count - 1)].To;
        float vx = b.X + pad;
        if (_verdictTag.Length > 0)
        {
            float tw = p.Measure(_verdictTag, TxB) + 16 * s, th = p.LineHeight(TxB) + 4 * s;
            var tone = _verdictTone > 0 ? p.P.Danger : p.P.Good;
            p.Fill(new RectangleF(vx, area.Bottom + (verdictH - th) / 2, tw, th), HudPalette.Alpha(tone, lit ? 90 : 45), 4 * s);
            p.Text(_verdictTag, TxB, lit ? _verdictTone > 0 ? p.P.DangerText : p.P.GoodText : p.P.Muted, new RectangleF(vx, area.Bottom, tw, verdictH), HAlign.Center);
            vx += tw + 10 * s;
        }
        p.Text(_verdict, Tx, lit ? p.P.Text : p.P.Faint, new RectangleF(vx, area.Bottom, Math.Max(0, b.Right - pad - vx), verdictH));
    }

    private static readonly int[] DropOrder = { 3, 1, 0 };

    private static readonly string[] CallIds = { "head", "call", "boards" };

    private void DrawCall(HudPainter p, HudView v)
    {
        float s = p.Density;
        p.Panel();
        var (live, phase, start, goal, d) = Phase();
        var r = p.Bounds.Inflated(-12 * s, -10 * s);
        var g = Held(live, phase, d);
        var (title, _, cost, _) = CallText(g, p, v.Units);
        string? paused = Paused(v);
        float lh = p.LineHeight(Lb), gap = 4 * s;
        bool boards = paused is null && v.Options.Bool("boards"), count = true;
        float barH = BoardBarH * s, fullH = p.LineHeight(Bg) + lh, leanH = barH + 2 * s + lh;
        bool quiet = paused is not null || g.Call.Quiet;
        Font normal = p.Font(30f, true), large = quiet ? normal : p.Font(v.Options.Choice("callSize") == "large" ? 44f : 36f, true);
        string bigText = paused is null ? title : p.LabelText(paused);
        float Room() => r.Height - lh - gap - (boards ? (count ? fullH : leanH) + gap : 0);
        if (boards && Room() < p.LineHeight(Bg)) count = false;
        if (boards && Room() < p.LineHeight(Bg)) boards = false;
        float room = Room();
        var font = p.LineHeight(large) <= room && p.Measure(bigText, large) <= r.Width ? large
            : p.LineHeight(normal) <= room && p.Measure(bigText, normal) <= r.Width ? normal : Bg;
        if (paused is null && p.Measure(bigText, font) > r.Width) bigText = p.LabelText(g.Call.Title);
        float ch = Math.Min(p.LineHeight(font), Math.Max(0, room));
        float used = lh + gap + ch + (boards ? gap + (count ? fullH : leanH) : 0);
        if (r.Height > used) r = new RectangleF(r.X, r.Y + (r.Height - used) / 2, r.Width, used);
        _sizes[0] = lh;
        _sizes[1] = ch;
        _sizes[2] = boards ? count ? fullH : leanH : -1;
        p.Arrange(v, "coach.call", r, false, gap, CallIds, _sizes.AsSpan(0, 3), _boxes.AsSpan(0, 3));
        var head = _boxes[0];
        string turn = TurnHead(p, v, live, phase);
        float costW = paused is null && cost.Length > 0 && v.Options.Bool("cost") ? p.Measure(cost, Lb) + 2 : 0;
        if (costW > 0 && p.Measure(turn, Lb) + 12 * s + costW > head.Width) costW = 0;
        p.Text(turn, Lb, phase == "Approach" ? p.P.Muted : p.P.AccentText, new RectangleF(head.X, head.Y, head.Width - costW, head.Height));
        if (costW > 0) p.Text(cost, Lb, p.P.Faint, new RectangleF(head.Right - costW, head.Y, costW, head.Height), HAlign.Right);
        p.Text(bigText, font, quiet ? p.P.Muted : p.P.Heading, _boxes[1]);
        if (boards) Boards(p, v, _boxes[2], live, phase, start, goal, d, count, barH);
    }

    private void StripPace(HudPainter p, RectangleF r)
    {
        float s = p.Density, lh = p.LineHeight(Lb), y = r.Y;
        p.Text(p.LabelText("On pace for"), Lb, p.P.Muted, new RectangleF(r.X, y, r.Width, lh));
        y += lh;
        double gap = Gap();
        var hero = p.Font(32f, true);
        float bigH = p.LineHeight(hero);
        if (y + bigH + p.LineHeight(Vb) > r.Bottom + 1) { hero = Bg; bigH = p.LineHeight(Bg); }
        p.Text(RaceFormat.LapTime(_plan!.BestTurnsTogether + gap), hero, p.P.Heading, new RectangleF(r.X, y, r.Width, bigH));
        y += bigH + 2 * s;
        float sh = p.LineHeight(Vb);
        if (y + sh > r.Bottom + 1) return;
        var tone = Tone3(p, Math.Abs(gap) < 0.005 ? 0 : gap);
        var (l1, l2) = Lines(p, Off(gap), Vb, r.Width);
        p.Text(l1, Vb, tone, new RectangleF(r.X, y, r.Width, sh));
        if (l2.Length > 0 && y + 2 * sh <= r.Bottom + 1) p.Text(l2, Vb, tone, new RectangleF(r.X, y + sh, r.Width, sh));
    }

    private static string Off(double gap) => Math.Abs(gap) < 0.005 ? "Level with your best"
        : PooledText.Number("", Math.Abs(gap), "0.00", CultureInfo.CurrentCulture, gap > 0 ? " " + Units.S + " slower than your best" : " " + Units.S + " faster than your best");

    private void StripPedals(HudPainter p, RectangleF r, Color you, Color best)
    {
        float s = p.Density, lh = p.LineHeight(Lb);
        var refLap = _plan!.TurnAt(_d).Reference;
        float barH = r.Height - 2 * lh - 4 * s, barW = 16 * s, gap = 6 * s, half = r.Width / 2;
        if (barH < 8 * s) return;
        string youText = p.LabelText("You"), bestText = p.LabelText("Best");
        for (int i = 0; i < 2; i++)
        {
            float cx = r.X + half * i + half / 2, top = r.Y + lh + 2 * s;
            p.Text(p.LabelText(i == 0 ? "Brake" : "Throttle"), Lb, p.P.Muted, new RectangleF(r.X + half * i, r.Y, half, lh), HAlign.Center);
            var mine = new RectangleF(cx - gap / 2 - barW, top, barW, barH);
            var theirs = new RectangleF(cx + gap / 2, top, barW, barH);
            p.Fill(mine, p.P.SurfaceAlt, 3 * s);
            p.Fill(theirs, p.P.SurfaceAlt, 3 * s);
            float mh = (float)(barH * Math.Clamp(i == 0 ? _brake : _throttle, 0, 1));
            float bh = (float)(barH * Math.Clamp(refLap.At(i == 0 ? TraceChannel.Brake : TraceChannel.Throttle, _d) ?? 0, 0, 1));
            if (mh > 0.5f)
            {
                var lit = new RectangleF(mine.X, mine.Bottom - mh, barW, mh);
                p.Glow(lit, you, 3 * s);
                p.Fill(lit, you, 3 * s);
            }
            float my = Math.Clamp(theirs.Bottom - bh, theirs.Y, theirs.Bottom - 3 * s);
            p.Fill(new RectangleF(theirs.X - 2 * s, my - 1.5f * s, barW + 4 * s, 4 * s), p.P.Bg, 2 * s);
            p.Fill(new RectangleF(theirs.X - 1 * s, my - 0.5f * s, barW + 2 * s, 2.5f * s), best, s);
            p.Text(youText, Lb, p.P.Muted, new RectangleF(mine.X - 12 * s, top + barH + 2 * s, barW + 12 * s, lh), HAlign.Right);
            p.Text(bestText, Lb, p.P.Muted, new RectangleF(theirs.X, top + barH + 2 * s, barW + 16 * s, lh));
        }
    }

    private void StripCall(HudPainter p, HudView v, RectangleF r, CoachGroup live, string phase, double start, double goal, double d, bool detailed)
    {
        float s = p.Density, lh = p.LineHeight(Lb), y = r.Y;
        var g = Held(live, phase, d);
        var (title, _, cost, said) = CallText(g, p, v.Units);
        string? paused = Paused(v);
        string head = TurnHead(p, v, live, phase);
        bool approach = phase == "Approach";
        float costW = paused is null && cost.Length > 0 && !detailed ? p.Measure(cost, Lb) + 2 : 0;
        if (costW > 0 && p.Measure(head, Lb) + 12 * s + costW > r.Width) costW = 0;
        p.Text(head, Lb, approach ? p.P.Muted : p.P.AccentText, new RectangleF(r.X, y, r.Width - costW, lh));
        if (costW > 0) p.Text(cost, Lb, p.P.Faint, new RectangleF(r.Right - costW, y, costW, lh), HAlign.Right);
        y += lh;
        bool boards = paused is null && v.Options.Bool("boards"), count = boards, quiet = paused is not null || g.Call.Quiet;
        float barH = BoardBarH * s, fullH = p.LineHeight(Bg) + lh, leanH = barH + 2 * s + lh;
        string bigText = paused is null ? title : p.LabelText(paused);
        Font normal = p.Font(30f, true), large = quiet ? normal : p.Font(v.Options.Choice("callSize") == "large" ? 44f : 36f, true);
        Font Fit(float room) => p.LineHeight(large) <= room && p.Measure(bigText, large) <= r.Width ? large
            : p.LineHeight(normal) <= room && p.Measure(bigText, normal) <= r.Width ? normal : Bg;
        var callFont = Fit(r.Bottom - y - (boards ? fullH : 0));
        if (boards && p.LineHeight(callFont) > r.Bottom - y - fullH)
        {
            count = false;
            callFont = Fit(r.Bottom - y - leanH);
        }
        if (boards && p.LineHeight(callFont) > r.Bottom - y - leanH)
        {
            barH = ThinBarH * s;
            leanH = barH + 2 * s + lh;
            callFont = Fit(r.Bottom - y - leanH);
        }
        if (boards && p.LineHeight(callFont) > r.Bottom - y - leanH)
        {
            boards = false;
            callFont = Fit(r.Bottom - y);
        }
        if (paused is null && p.Measure(bigText, callFont) > r.Width) bigText = p.LabelText(g.Call.Title);
        float boardsH = !boards ? 0 : count ? fullH : leanH, ch = p.LineHeight(callFont);
        p.Text(bigText, callFont, quiet ? p.P.Muted : p.P.Heading, new RectangleF(r.X, y, r.Width, ch));
        y += ch;
        float bh = p.LineHeight(Tx);
        if (paused is not null || detailed)
        {
            string text = paused is null ? said : PausedDetail(paused);
            float textRoom = r.Bottom - y - boardsH;
            if (textRoom >= (quiet ? bh : 2 * bh))
            {
                var (l1, l2) = Lines(p, text, Tx, r.Width);
                p.Text(l1, Tx, p.P.Text, new RectangleF(r.X, y, r.Width, bh));
                if (l2.Length > 0 && textRoom >= 2 * bh) p.Text(l2, Tx, p.P.Text, new RectangleF(r.X, y + bh, r.Width, bh));
            }
        }
        if (boards) Boards(p, v, new RectangleF(r.X, r.Bottom - boardsH, r.Width, boardsH), live, phase, start, goal, d, count, barH);
    }

    private const float BoardBarH = 22, ThinBarH = 12;

    private void Boards(HudPainter p, HudView v, RectangleF r, CoachGroup g, string phase, double start, double goal, double d, bool count, float barH)
    {
        float s = p.Density, lh = p.LineHeight(Lb);
        double? brake = phase == "Approach" ? goal : phase == "In" && g.First.Brake is { } passed && d < passed + PastBrakeM ? passed : null;
        float left = r.X;
        if (count && brake is { } to)
        {
            bool past = d >= to;
            string number = past ? p.LabelText("Brake") : RaceFormat.Distance(Math.Ceiling((to - d) / 10) * 10, v.Units);
            float nw = Math.Max(p.Measure(number, Bg), p.Measure(RaceFormat.Distance(200, v.Units), Bg)) + 12 * s, nh = p.LineHeight(Bg);
            p.Text(number, Bg, past ? p.P.DangerText : p.P.Heading, new RectangleF(r.X, r.Y, nw, nh));
            if (!past) p.Text(p.LabelText("To brake"), Lb, p.P.Muted, new RectangleF(r.X, r.Y + nh, nw, lh));
            left += nw;
        }
        var bar = new RectangleF(left, count ? r.Y + (p.LineHeight(Bg) - barH) / 2 : r.Y, r.Right - left, barH);
        float rad = Math.Min(4 * s, barH / 2);
        p.Fill(bar, p.P.SurfaceAlt, rad);
        float by = bar.Bottom + 2 * s;
        if (brake is { } bp)
        {
            double from = bp - BoardsM, span = BoardsM + PastBrakeM;
            float X(double m) => bar.X + bar.Width * (float)Math.Clamp((m - from) / span, 0, 1);
            float bx = X(bp);
            var zone = new RectangleF(bx, bar.Y, bar.Right - bx, bar.Height);
            bool past = d >= bp;
            p.Gradient(zone, HudPalette.Alpha(p.P.Danger, past ? 170 : 110), past ? p.P.Danger : HudPalette.Alpha(p.P.Danger, 220), rad);
            Rail(p, new RectangleF(bar.X, bar.Y, MathF.Round(Math.Min(X(d), bx) - bar.X), bar.Height), rad);
            string word = p.LabelText("Brake");
            if (barH > ThinBarH * s && p.Measure(word, Lb) + 10 * s <= zone.Width) p.Text(word, Lb, HudPalette.On(p.P.Danger), zone, HAlign.Center);
            for (int i = 1; i <= 3; i++)
                p.Text(RaceFormat.Distance(50 * i, v.Units), Lb, p.P.Faint, new RectangleF(X(bp - 50 * i) - 30 * s, by, 60 * s, lh), HAlign.Center);
        }
        else
        {
            double frac = Math.Clamp((d - start) / Math.Max(1, goal - start), 0, 1);
            Rail(p, new RectangleF(bar.X, bar.Y, MathF.Round((float)(bar.Width * frac)), bar.Height), rad);
            p.Fill(new RectangleF(bar.Right - 5 * s, bar.Y, 5 * s, bar.Height), p.P.Danger, rad);
            p.Text(p.LabelText(phase == "In" ? g.First.Brake is null ? "Turn in" : "Braking" : "Slowest point"), Lb, p.P.Muted, new RectangleF(bar.X, by, bar.Width / 2, lh));
            string end = phase == "In" ? g.Several ? "Slowest point of the last turn" : "Slowest point" : g.Last.FullThrottle is null ? "End of the turn" : "Your best on full throttle";
            p.Text(p.LabelText(end), Lb, p.P.DangerText, new RectangleF(bar.X + bar.Width / 2, by, bar.Width / 2, lh), HAlign.Right);
        }
    }

    private static void Rail(HudPainter p, RectangleF r, float radius)
    {
        if (r.Width < 2) return;
        p.Glow(r, p.P.Heading, radius);
        p.Gradient(r, HudPalette.Alpha(p.P.Heading, 70), p.P.Heading, radius);
    }

    private static readonly string[] LegendWords = { "braking", "part throttle", "full throttle" };

    private void DrawNext(HudPainter p, RectangleF r, CoachGroup g)
    {
        var plan = _plan!;
        float lh = p.LineHeight(Lb);
        if (!ReferenceEquals(g, _aheadGroup)) { _aheadGroup = g; _aheadText = p.LabelText(g.Label + " ahead"); }
        p.Text(_aheadText, Lb, p.P.Muted, new RectangleF(r.X, r.Y, r.Width, lh));
        var box = new RectangleF(r.X, r.Y + lh + 4 * p.Density, r.Width, r.Height - lh - 4 * p.Density);
        double a = Math.Max(0, g.From - 60), bEnd = Math.Min(plan.Length, g.To + 20);
        var key = (plan, g.Index, box.X, box.Y, box.Width, box.Height);
        if (!Equals(_nextKey, key))
        {
            _nextKey = key;
            var (lx, ly) = plan.Line(plan.Best);
            (_nextLine, _nextAt) = Project(lx, ly, plan.Step, a, bEnd, box, 4);
        }
        float s = p.Density;
        if (_nextLine.Length > 1)
        {
            p.G.DrawLines(p.Pen(p.Sunken(0.25), 9 * s), _nextLine);
            p.G.DrawLines(p.Pen(HudPalette.Alpha(p.P.Muted, 200), 2 * s), _nextLine);
        }
        foreach (var t in g.Turns)
            if (t.Brake is { } br) { var q = _nextAt(br); p.Dot(q.X, q.Y, 3.5f * s, p.P.Danger); }
        if (_d >= a && _d <= bEnd) { var c = _nextAt(_d); MapMarks.NowDot(p, c.X, c.Y, 4.5f * s); }
    }

    private CoachGroup? _aheadGroup;
    private string _aheadText = "";

    private static (PointF[] Line, Func<double, PointF> At) Project(double[] x, double[] y, double step, double from, double to, RectangleF box, double every)
    {
        double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
        for (double d = from; d <= to; d += step)
        {
            double px = LapReplay.At(x, step, d), py = LapReplay.At(y, step, d);
            x0 = Math.Min(x0, px); x1 = Math.Max(x1, px); y0 = Math.Min(y0, py); y1 = Math.Max(y1, py);
        }
        double k = Math.Min(box.Width / Math.Max(1, x1 - x0), box.Height / Math.Max(1, y1 - y0));
        double ox = box.X + (box.Width - (x1 - x0) * k) / 2, oy = box.Y + (box.Height - (y1 - y0) * k) / 2;
        PointF At(double d) => new((float)(ox + (LapReplay.At(x, step, d) - x0) * k), (float)(oy + (y1 - LapReplay.At(y, step, d)) * k));
        var points = new List<PointF>();
        for (double d = from; d < to; d += every) points.Add(At(d));
        points.Add(At(to));
        return (points.ToArray(), At);
    }

    private float LegendHeight(HudPainter p, float width)
    {
        float s = p.Density, dot = 4 * s, row = p.LineHeight(Tx) + 2 * s;
        float lx = 2 * (dot * 2 + 6 * s) + p.Measure("Now, thin", Tx) + p.Measure("Your best, wide:", Tx) + 24 * s;
        int rows = 1;
        for (int i = 0; i < LegendWords.Length; i++)
        {
            float need = p.Measure(LegendWords[i], Tx) + 12 * s;
            if (lx + need - 12 * s > width) { rows++; lx = 0; }
            lx += need;
        }
        return rows * row + 8 * s;
    }

    private void DrawLine(HudPainter p, HudView v)
    {
        float s = p.Density;
        var o = v.Options;
        var plan = _plan!;
        var refLap = plan.TurnAt(_d).Reference;
        double off = _hasLine && _xs is not null ? plan.Offset(_xs, _ys!, Math.Min(_d, _filled), refLap) : double.NaN;
        string? right = !o.Bool("offset") ? null : double.IsNaN(off) ? "Your line isn't available" : Side(off);
        var body = p.Header("Racing line", right, double.IsNaN(off) ? p.P.Muted : Math.Abs(off) < OnLineM ? p.P.GoodText : p.P.WarnText);
        var full = new RectangleF(p.Bounds.X, body.Y, p.Bounds.Width, body.Bottom - body.Y);
        _sizes[0] = 0;
        _sizes[1] = o.Bool("speed") ? p.LineHeight(Vb) + 12 * s : -1;
        _sizes[2] = o.Bool("legend") ? LegendHeight(p, body.Width) : -1;
        float least = 90 * s;
        if (_sizes[2] > 0 && full.Height - Math.Max(0, _sizes[1]) - _sizes[2] < least) _sizes[2] = -1;
        if (_sizes[1] > 0 && full.Height - _sizes[1] < least) _sizes[1] = -1;
        p.Arrange(v, "coach.line", full, false, 0, LineIds, _sizes.AsSpan(0, 3), _boxes.AsSpan(0, 3));
        var you = Pick(v, "you", p.P.Accent);
        if (_boxes[0].Height > 0)
        {
            LineMap(p, v, _boxes[0], you);
            float bbh = BrakeBarHeight(p);
            if (o.Bool("brakeBar") && _boxes[0].Height >= bbh + 60 * s)
            {
                var strip = new RectangleF(body.X, _boxes[0].Y + 10 * s, Math.Min(body.Width * 0.45f, 220 * s), bbh);
                p.Fill(strip.Inflated(6 * s, 4 * s), p.Solid(p.PanelColor, 210), p.CornerRadius(4));
                BrakeBar(p, v, strip);
            }
        }
        if (_boxes[1].Height > 0)
        {
            var r = _boxes[1];
            p.Seam(p.Bounds, r.Y);
            float y = r.Y + 6 * s, sh = p.LineHeight(Vb), x = body.X, w = body.Width;
            Stat(p, new RectangleF(x, y, w * 0.38f, sh), "Speed now", RaceFormat.Speed(_speed, v.SpeedUnits));
            Stat(p, new RectangleF(x + w * 0.38f, y, w * 0.46f, sh), "Your best here", RaceFormat.Speed(refLap.At(TraceChannel.Speed, _d) ?? 0, v.SpeedUnits));
            Stat(p, new RectangleF(x + w * 0.85f, y, w * 0.15f, sh), "Gear", _gear > 0 ? PooledText.Number("", _gear) : RaceFormat.Missing);
        }
        if (_boxes[2].Height > 0)
        {
            var r = _boxes[2];
            if (_boxes[1].Height <= 0 || _boxes[1].Y > r.Y) p.Seam(p.Bounds, r.Y);
            float x = body.X, edge = x + body.Width, row = p.LineHeight(Tx) + 2 * s, y = r.Y + 4 * s, dot = 4 * s;
            MapMarks.NowDot(p, x + dot, y + row / 2, dot);
            float lx = Swatch(p, x + dot * 2 + 6 * s, y, row, "Now, thin", p.P.AccentText);
            _marks.BestRing(p, lx + dot, y + row / 2, dot);
            lx = Swatch(p, lx + dot * 2 + 6 * s, y, row, "Your best, wide:", p.P.Heading);
            for (int i = 0; i < LegendWords.Length; i++)
            {
                string word = LegendWords[i];
                if (lx + p.Measure(word, Tx) > edge) { lx = x; y += row; }
                lx = Swatch(p, lx, y, row, word, PhaseColor(p, v, i));
            }
        }
    }

    private static Color PhaseColor(HudPainter p, HudView v, int i) => i switch
    {
        0 => Pick(v, "brakeColor", p.P.Danger),
        1 => Pick(v, "partColor", p.P.Warn),
        _ => Pick(v, "fullColor", p.P.Good),
    };

    private void LineMap(HudPainter p, HudView v, RectangleF area, Color you)
    {
        float s = p.Density;
        var o = v.Options;
        var plan = _plan!;
        var g = p.G;
        var state = g.Save();
        g.SetClip(area);
        var (bx, by) = plan.Line(plan.Best);
        double h = Math.Atan2(LapReplay.At(by, plan.Step, Math.Min(plan.Length, _d + 12)) - LapReplay.At(by, plan.Step, Math.Max(0, _d - 12)),
            LapReplay.At(bx, plan.Step, Math.Min(plan.Length, _d + 12)) - LapReplay.At(bx, plan.Step, Math.Max(0, _d - 12)));
        bool north = o.Choice("direction") == "north";
        double want = north ? 0 : Math.PI / 2 - h;
        if (double.IsNaN(_viewAngle)) _viewAngle = want;
        _viewAngle += Math.IEEERemainder(want - _viewAngle, 2 * Math.PI) * (north ? 1 : 0.12);
        double target = o.Choice("zoom") switch
        {
            "close" => 4.2,
            "far" => 1.4,
            _ => Math.Clamp(4 - (_speed * 3.6 - 70) / 150 * 2.4, 1.6, 4),
        } * s;
        _viewScale += (target - _viewScale) * 0.05;
        float CX = area.X + area.Width / 2, CY = area.Y + area.Height * (north ? 0.5f : 0.7f);
        if (o.Bool("grid"))
        {
            float step25 = (float)(25 * _viewScale);
            if (step25 > 4)
                for (float gy = CY - step25 * MathF.Floor((CY - area.Y) / step25); gy <= area.Bottom; gy += step25)
                    p.Line(area.X, gy, area.Right, gy, HudPalette.Alpha(p.P.LineStrong, 50), 1);
        }
        double cxw = _hasLine && _xs is not null && _filled >= 0 ? LapReplay.At(_xs, plan.Step, Math.Min(_d, _filled)) : LapReplay.At(bx, plan.Step, _d);
        double cyw = _hasLine && _ys is not null && _filled >= 0 ? LapReplay.At(_ys, plan.Step, Math.Min(_d, _filled)) : LapReplay.At(by, plan.Step, _d);
        if (!double.IsFinite(cxw) || !double.IsFinite(cyw)) { cxw = LapReplay.At(bx, plan.Step, _d); cyw = LapReplay.At(by, plan.Step, _d); }
        double ca = Math.Cos(_viewAngle), sa = Math.Sin(_viewAngle), scale = _viewScale;
        PointF P(double wx, double wy)
        {
            double dx = wx - cxw, dy = wy - cyw;
            return new PointF((float)(CX + (dx * ca - dy * sa) * scale), (float)(CY - (dx * sa + dy * ca) * scale));
        }
        double from = Math.Max(0, _d - BehindM), to = Math.Min(plan.Length - plan.Step, _d + AheadM);
        var braking = p.Pen(HudPalette.Alpha(PhaseColor(p, v, 0), 150), 9 * s);
        var part = p.Pen(HudPalette.Alpha(PhaseColor(p, v, 1), 150), 9 * s);
        var fullPen = p.Pen(HudPalette.Alpha(PhaseColor(p, v, 2), 150), 9 * s);
        double step = 2 * plan.Step;
        for (double d = from; d < to; d += step)
        {
            var r = plan.TurnAt(d).Reference;
            var (rx, ry) = plan.Line(r);
            double br = LapReplay.At(r[TraceChannel.Brake]!, r.StepM, d), th = LapReplay.At(r[TraceChannel.Throttle]!, r.StepM, d);
            g.DrawLine(br > 0.05 ? braking : th >= CoachPlan.FullOn ? fullPen : part,
                P(LapReplay.At(rx, plan.Step, d), LapReplay.At(ry, plan.Step, d)), P(LapReplay.At(rx, plan.Step, d + step), LapReplay.At(ry, plan.Step, d + step)));
        }
        if (_hasLine && _xs is not null && _ys is not null)
        {
            int n = 0;
            for (double d = Math.Max(0, _d - TrailM); d <= Math.Min(_d, _filled); d += step)
            {
                double px = LapReplay.At(_xs, plan.Step, d), py = LapReplay.At(_ys, plan.Step, d);
                if (!double.IsFinite(px) || !double.IsFinite(py)) continue;
                if (n == _points.Length) Array.Resize(ref _points, n * 2);
                _points[n++] = P(px, py);
            }
            if (n > 1)
            {
                if (_trail.Length != n) _trail = new PointF[n];
                Array.Copy(_points, _trail, n);
                g.DrawLines(p.Pen(HudPalette.Alpha(p.P.Accent, p.P.Dark ? 70 : 40), 8 * s), _trail);
                g.DrawLines(p.Pen(p.P.Bg, 5 * s), _trail);
                g.DrawLines(p.Pen(you, 3 * s), _trail);
            }
        }
        foreach (var t in plan.Turns)
        {
            if (t.Apex < from || t.Apex > to) continue;
            var (rx, ry) = plan.Line(t.Reference);
            if (t.Brake is { } b && b > from && b < to) { var q = P(LapReplay.At(rx, plan.Step, b), LapReplay.At(ry, plan.Step, b)); p.Dot(q.X, q.Y, 4 * s, PhaseColor(p, v, 0)); }
            if (!o.Bool("chips")) continue;
            var low = CoachPlan.Lowest(t.Reference[TraceChannel.Speed]!, t.Reference.StepM, t);
            var at = P(LapReplay.At(rx, plan.Step, low.At), LapReplay.At(ry, plan.Step, low.At));
            string chip = TurnChip(t, v.Units);
            float tw = p.Measure(chip, TxB) + 16 * s, chH = 26 * s;
            var box = new RectangleF(Math.Clamp(at.X + 10 * s, area.X + 4 * s, area.Right - tw - 4 * s), Math.Clamp(at.Y - chH / 2, area.Y + 4 * s, area.Bottom - chH - 4 * s), tw, chH);
            p.Fill(box, p.P.Bg, chH / 2);
            p.Outline(box, p.P.LineStrong, 1, chH / 2);
            p.Text(chip, TxB, p.P.Heading, box, HAlign.Center);
        }
        MapMarks.NowDot(p, CX, CY, 6 * s);
        g.Restore(state);
    }

    private PointF[] _trail = Array.Empty<PointF>();

    private float Swatch(HudPainter p, float x, float y, float h, string text, Color c)
    {
        float tw = p.Measure(text, Tx);
        p.Text(text, Tx, c, new RectangleF(x, y, tw + 2, h));
        return x + tw + 12 * p.Density;
    }

    private void Stat(HudPainter p, RectangleF r, string label, string value)
    {
        string caps = p.LabelText(label);
        var small = p.Font(10.5f, true);
        float lw = p.Measure(caps, small) + 5 * p.Density;
        p.Text(caps, small, p.P.Muted, new RectangleF(r.X, r.Y, lw, r.Height));
        p.Text(value, TxB, p.P.Heading, new RectangleF(r.X + lw, r.Y, r.Width - lw, r.Height));
    }

    private readonly Dictionary<(int, HudUnits), string> _chips = new();

    private string TurnChip(PlanTurn t, HudUnits u)
    {
        if (_chips.TryGetValue((t.Number, u), out var c) && ReferenceEquals(_verdictPlan, _plan)) return c;
        if (_chips.Count > 64) _chips.Clear();
        return _chips[(t.Number, u)] = $"Turn {t.Number} · best {RaceFormat.Speed(t.MinSpeed, u)}";
    }

    private static string Side(double m) => Math.Abs(m) < OnLineM ? "On your best line"
        : PooledText.Number("", Math.Abs(m), "0.0", CultureInfo.CurrentCulture, m > 0 ? " " + Units.M + " left of your best" : " " + Units.M + " right of your best");

    private static string Steer(double rad)
    {
        double deg = rad * 180 / Math.PI;
        return Math.Abs(deg) < 2 ? "Straight" : PooledText.Number("", Math.Abs(deg), "0", CultureInfo.CurrentCulture, deg < 0 ? "° right" : "° left");
    }

    private static string OnLine(double m) => Math.Abs(m) < OnLineM ? "On your best"
        : PooledText.Number("", Math.Abs(m), "0.0", CultureInfo.CurrentCulture, m > 0 ? " " + Units.M + " left" : " " + Units.M + " right");

    public const float RowGap = 12;
    private static readonly float[] RowNatural = { 40, 40, 58, 82, 82, 44 };

    private float RowHeight(HudPainter p, int i)
    {
        float s = p.Density, lh = p.LineHeight(Lb), bh = p.LineHeight(Vb), twin = TwinH * s + 4 * s;
        return i switch
        {
            0 or 1 => lh + twin,
            2 => lh + twin + lh,
            5 => lh + 4 * s + bh,
            _ => lh + twin + lh + bh,
        } + RowGap * s;
    }

    private const float TwinH = 18;

    private void DrawCompare(HudPainter p, HudView v)
    {
        float s = p.Density;
        var o = v.Options;
        var plan = _plan!;
        var r = plan.TurnAt(_d).Reference;
        var room = p.HeaderBody();
        var rows = o.Columns("rows");
        for (int i = 0; i < CompareIds.Length; i++) _sizes[i] = rows.Contains(CompareIds[i]) ? RowHeight(p, i) : -1;
        var order = o.Arranged("coach.compare", CompareIds);
        float used = 2 * s;
        for (int k = 0; k < order.Count; k++)
        {
            int i = order[k];
            if (_sizes[i] < 0) continue;
            if (used + _sizes[i] - RowGap * s > room.Height + 1) _sizes[i] = -1;
            else used += _sizes[i];
        }
        var body = p.Header("Compare with your best", bodyHeight: used - RowGap * s + 4 * s);
        if (o.Bool("key")) Legend(p, "Compare with your best", "Your best here");
        p.Arrange(v, "coach.compare", new RectangleF(body.X, body.Y + 2 * s, body.Width, body.Height), false, 0, CompareIds, _sizes.AsSpan(0, 6), _boxes.AsSpan(0, 6));
        var you = Pick(v, "you", p.P.AccentText);
        var best = Pick(v, "best", p.P.Heading);
        for (int i = 0; i < CompareIds.Length; i++)
        {
            var box = _boxes[i];
            if (box.Height <= 0) continue;
            float x = box.X, y = box.Y, w = box.Width;
            switch (i)
            {
                case 0: Pair(p, x, y, w, "Brake pedal", _brake, r.At(TraceChannel.Brake, _d) ?? 0, you, best); break;
                case 1: Pair(p, x, y, w, "Throttle", _throttle, r.At(TraceChannel.Throttle, _d) ?? 0, you, best); break;
                case 2:
                    double bs = r.At(TraceChannel.Steering, _d) ?? 0;
                    Slider(p, x, y, w, "Steering", Steer(_steer), p.P.Heading, "Left", "Right", Math.Clamp(-_steer * 180 / Math.PI / SteerRangeDeg, -1, 1), Math.Clamp(-bs * 180 / Math.PI / SteerRangeDeg, -1, 1), you, null, p.P.Muted);
                    break;
                case 3:
                    double off = _hasLine && _xs is not null ? plan.Offset(_xs, _ys!, Math.Min(_d, _filled), r) : double.NaN;
                    bool on = !double.IsNaN(off) && Math.Abs(off) < OnLineM;
                    Slider(p, x, y, w, "Line", double.IsNaN(off) ? "Not available" : OnLine(off), double.IsNaN(off) ? p.P.Muted : p.P.Heading, "4 m left", "4 m right",
                        double.IsNaN(off) ? double.NaN : Math.Clamp(-off / LineRangeM, -1, 1), 0, you,
                        double.IsNaN(off) ? "Your line isn't available" : LineSaid(off), double.IsNaN(off) ? p.P.Muted : on ? p.P.GoodText : p.P.WarnText);
                    break;
                case 4: BrakePoint(p, v, x, y, w, you); break;
                default: Slowest(p, v, x, y, w, plan); break;
            }
        }
    }

    private static string LineSaid(double m) => Math.Abs(m) < OnLineM ? "Same line as your best lap."
        : PooledText.Number("You are ", Math.Abs(m), "0.0", CultureInfo.CurrentCulture, m > 0 ? " " + Units.M + " left of your best line." : " " + Units.M + " right of your best line.");

    private void BrakePoint(HudPainter p, HudView v, float x, float y, float w, Color you)
    {
        var (g, _, _, _, _) = Phase();
        var c = g.First;
        double? mine = null;
        if (_lap is not null && c.Brake is not null)
        {
            var on = LapReplay.Onsets(_lap[TraceChannel.Brake]!, _lap.StepM, CoachPlan.BrakeOn, CoachPlan.BrakeOff, CoachPlan.BrakeQuietM);
            foreach (double o in on) if (o > c.PrevApex && o <= c.Apex && o <= _filled) { mine = o; break; }
        }
        double? diff = mine is { } m2 && c.Brake is { } rb ? m2 - rb : null;
        bool same = diff is { } sd && Math.Abs(sd) < CoachPlan.SameBrakeM;
        string value = c.Brake is null ? "No braking here" : diff is not { } dv ? "Not braked yet"
            : same ? "Same" : PooledText.Concat(RaceFormat.Distance(Math.Abs(dv), v.Units), dv < 0 ? " earlier" : " later");
        string said = c.Brake is null ? "Your best doesn't brake for this turn." : diff is not { } dd ? "You haven't braked for this turn yet."
            : same ? "You braked where your best did." : PooledText.Concat("You braked ", RaceFormat.Distance(Math.Abs(dd), v.Units), dd < 0 ? " earlier than your best." : " later than your best.");
        var tone = diff is { } df ? same ? p.P.GoodText : df < 0 ? p.P.DangerText : p.P.WarnText : p.P.Muted;
        Slider(p, x, y, w, PooledText.Number("Brake point · Turn ", c.Number), value, diff is null ? p.P.Muted : p.P.Heading, "30 m earlier", "30 m later",
            diff is { } d3 ? Math.Clamp(d3 / BrakeRangeM, -1, 1) : double.NaN, 0, you, said, tone);
    }

    private void Slowest(HudPainter p, HudView v, float x, float y, float w, CoachPlan plan)
    {
        PlanTurn? last = null;
        foreach (var t in plan.Turns) if (t.Apex + 30 <= _d) last = t;
        float s = p.Density, lh = p.LineHeight(Lb), bh = p.LineHeight(Vb);
        string label = p.LabelText(last is null ? "Slowest point" : PooledText.Number("Slowest · T", last.Number));
        if (last is null || _lap is null)
        {
            p.Text(label, Lb, p.P.Muted, new RectangleF(x, y, w, lh));
            p.Text("No turn done yet", Tx, p.P.Muted, new RectangleF(x, y + lh + 4 * s, w, bh));
            return;
        }
        double slowest = CoachPlan.Lowest(_lap[TraceChannel.Speed]!, _lap.StepM, last).Speed, gap = slowest - last.MinSpeed;
        NowBest(p, label, x, y, w, lh, RaceFormat.Speed(slowest, v.SpeedUnits), RaceFormat.Speed(last.MinSpeed, v.SpeedUnits));
        bool same = Math.Abs(gap) < CoachPlan.SameSpeedMs;
        string said = same ? "As fast as your best in the corner."
            : PooledText.Concat(RaceFormat.Speed(Math.Abs(gap), v.SpeedUnits), gap < 0 ? " slower than your best in the corner." : " faster than your best in the corner.");
        p.Text(said, TxB, same || gap > 0 ? p.P.GoodText : p.P.DangerText, new RectangleF(x, y + lh + 4 * s, w, bh));
    }

    private void NowBest(HudPainter p, string label, float x, float y, float w, float h, string now, string best)
    {
        float s = p.Density;
        string nowCaps = p.LabelText("Now"), bestCaps = p.LabelText("Best");
        float bw = p.Measure(best, TxB) + 2, bl = p.Measure(bestCaps, Lb) + 4 * s, nw = p.Measure(now, TxB) + 2, nl = p.Measure(nowCaps, Lb) + 4 * s;
        float right = x + w;
        p.Text(best, TxB, p.P.Heading, new RectangleF(right - bw, y, bw, h), HAlign.Right);
        right -= bw + bl;
        p.Text(bestCaps, Lb, p.P.Faint, new RectangleF(right, y, bl, h));
        right -= 10 * s + nw;
        p.Text(now, TxB, p.P.Heading, new RectangleF(right, y, nw, h), HAlign.Right);
        right -= nl;
        p.Text(nowCaps, Lb, p.P.Faint, new RectangleF(right, y, nl, h));
        p.Text(label, Lb, p.P.Muted, new RectangleF(x, y, Math.Max(0, right - x - 6 * s), h));
    }

    private void Pair(HudPainter p, float x, float y, float w, string label, double you, double best, Color youColor, Color bestColor)
    {
        float s = p.Density, lh = p.LineHeight(Lb);
        you = Math.Clamp(you, 0, 1);
        best = Math.Clamp(best, 0, 1);
        NowBest(p, p.LabelText(label), x, y, w, lh, PooledText.Number("", (long)Math.Round(you * 100), "%"), PooledText.Number("", (long)Math.Round(best * 100), "%"));
        float top = y + lh + 4 * s, mid = top + TwinH * s / 2, th = 8 * s;
        var track = new RectangleF(x, mid - th / 2, w, th);
        p.Fill(track, p.P.SurfaceAlt, th / 2);
        float fw = MathF.Round((float)(w * you));
        if (fw > 1)
        {
            var lit = new RectangleF(x, track.Y, fw, th);
            p.Glow(lit, youColor, th / 2);
            p.Gradient(lit, HudPalette.Alpha(youColor, 110), youColor, th / 2);
        }
        float bx = x + (float)(w * best);
        bx = Math.Clamp(bx, x + 2 * s, x + w - 2 * s);
        p.Fill(new RectangleF(bx - 3.5f * s, top - 1.5f * s, 7 * s, TwinH * s + 3 * s), p.P.Bg, 3 * s);
        p.Fill(new RectangleF(bx - 2 * s, top, 4 * s, TwinH * s), bestColor, 2 * s);
    }

    private void Slider(HudPainter p, float x, float y, float w, string label, string value, Color valueColor, string left, string right, double you, double best, Color youColor, string? said, Color saidColor)
    {
        float s = p.Density, lh = p.LineHeight(Lb), bh = p.LineHeight(Vb);
        float vw = p.Measure(value, TxB) + 2;
        p.Text(value, TxB, valueColor, new RectangleF(x + w - vw, y, vw, lh), HAlign.Right);
        p.Text(p.LabelText(label), Lb, p.P.Muted, new RectangleF(x, y, Math.Max(0, w - vw - 8 * s), lh));
        float top = y + lh + 4 * s, mid = top + TwinH * s / 2, th = 8 * s, dot = 6 * s;
        p.Fill(new RectangleF(x, mid - th / 2, w, th), p.P.SurfaceAlt, th / 2);
        p.Fill(new RectangleF(x + w / 2, top + 2 * s, 1, TwinH * s - 4 * s), p.P.LineStrong);
        float span = w / 2 - dot - 2 * s;
        if (!double.IsNaN(best)) _marks.BestRing(p, x + w / 2 + (float)(best * span), mid, dot);
        if (!double.IsNaN(you)) MapMarks.NowDot(p, x + w / 2 + (float)(you * span), mid, dot);
        float ey = top + TwinH * s;
        p.Text(p.LabelText(left), Lb, p.P.Faint, new RectangleF(x, ey, w / 2, lh));
        p.Text(p.LabelText(right), Lb, p.P.Faint, new RectangleF(x + w / 2, ey, w / 2, lh), HAlign.Right);
        if (said is not null) p.Text(said, TxB, saidColor, new RectangleF(x, ey + lh, w, bh));
    }

    private void DrawDebrief(HudPainter p, HudView v)
    {
        float s = p.Density;
        var o = v.Options;
        var plan = _plan!;
        float sh = p.LineHeight(Vb);
        double nextBrake = double.MaxValue;
        foreach (var t in plan.Turns) if (t.Brake is { } b && b > _d) { nextBrake = b - _d; break; }
        if (nextBrake == double.MaxValue && plan.Turns[0].Brake is { } first) nextBrake = plan.Length - _d + first;
        bool list = o.Bool("lost") || o.Bool("gained"), anyBody = o.Bool("map") || list;
        bool open = anyBody && (!o.Bool("straights") || _throttle >= CoachPlan.FullOn && nextBrake >= StraightM);
        var hero = p.Font(30f, true);
        float lh = p.LineHeight(Lb), heroH = p.LineHeight(hero), headH = lh + heroH + 6 * s;
        var body = p.Header("Lap debrief", LapLabel(v), null, open ? float.NaN : headH);
        float x = body.X, w = body.Width, y = body.Y;
        double gap = Gap();
        string paceLabel = p.LabelText("This lap, on pace for"), vsLabel = p.LabelText("Against your best");
        if (p.Measure(paceLabel, Lb) + p.Measure(vsLabel, Lb) + 16 * s > w) { paceLabel = p.LabelText("On pace for"); vsLabel = p.LabelText("Vs your best"); }
        p.Text(paceLabel, Lb, p.P.Muted, new RectangleF(x, y, w * 0.55f, lh));
        p.Text(RaceFormat.LapTime(plan.BestTurnsTogether + gap), hero, p.P.Heading, new RectangleF(x, y + lh, w * 0.55f, heroH));
        p.Text(vsLabel, Lb, p.P.Muted, new RectangleF(x + w * 0.5f, y, w * 0.5f, lh), HAlign.Right);
        var side = p.Font(22f, true);
        p.Text(Against(gap), side, Tone3(p, gap), new RectangleF(x + w * 0.4f, y + lh, w * 0.6f, heroH), HAlign.Right, VAlign.Bottom);
        y += lh + heroH + 10 * s;
        if (!open || body.Bottom - y < 60 * s) return;
        _sizes[0] = o.Bool("map") ? list ? w * 0.48f : 0 : -1;
        _sizes[1] = list ? 0 : -1;
        p.Arrange(v, "coach.debrief", new RectangleF(x, y, w, body.Bottom - y), true, 12 * s, DebriefIds, _sizes.AsSpan(0, 2), _boxes.AsSpan(0, 2));
        var lostColor = Pick(v, "lostColor", p.P.Danger);
        var gainedColor = Pick(v, "gainedColor", p.P.Good);
        if (_boxes[0].Width > 0) DebriefMap(p, _boxes[0], lostColor, gainedColor, o.Bool("grades"));
        if (_boxes[1].Width > 0) DebriefList(p, v, _boxes[1], lostColor, gainedColor);
    }

    private void DebriefMap(HudPainter p, RectangleF mapBox, Color lostColor, Color gainedColor, bool grades)
    {
        float s = p.Density;
        var plan = _plan!;
        var key = (plan, mapBox.X, mapBox.Y, mapBox.Width, mapBox.Height);
        if (!Equals(_mapKey, key))
        {
            _mapKey = key;
            var (lx, ly) = plan.Line(plan.Best);
            var (all, at) = Project(lx, ly, plan.Step, 0, plan.Length - plan.Step, mapBox, 8);
            _mapLine = all;
            _mapAt = at;
            _mapPieces.Clear();
            foreach (var t in plan.Turns)
            {
                var piece = new List<PointF>();
                for (double d = t.From; d < Math.Min(t.To, plan.Length - plan.Step); d += 8) piece.Add(at(d));
                piece.Add(at(Math.Min(t.To, plan.Length - plan.Step)));
                _mapPieces.Add(piece.ToArray());
            }
        }
        if (_mapLine.Length > 1) p.G.DrawLines(p.Pen(HudPalette.Mix(p.PanelColor, p.P.Text, 0.16), 6 * s), _mapLine);
        foreach (var t in plan.Turns)
        {
            var piece = _mapPieces[t.Index];
            if (piece.Length < 2) continue;
            var res = VsUsual(t);
            if (res is null) continue;
            var col = res.Lost > CoachPlan.EvenS ? lostColor : res.Lost < -CoachPlan.EvenS ? gainedColor : p.P.Muted;
            if (p.P.Dark && !p.ReducedGlow) p.G.DrawLines(p.Pen(HudPalette.Alpha(col, 60), 9 * s), piece);
            p.G.DrawLines(p.Pen(col, 4.5f * s), piece);
        }
        var car = _mapAt(Math.Min(_d, plan.Length - plan.Step));
        MapMarks.NowDot(p, car.X, car.Y, 4.5f * s);
        if (grades) DebriefGrades(p, mapBox);
    }

    private static string Against(double gap) => Math.Abs(gap) < 0.005 ? "Level"
        : PooledText.Number("", Math.Abs(gap), "0.00", CultureInfo.CurrentCulture, gap > 0 ? " " + Units.S + " slower" : " " + Units.S + " faster");

    private int? _lapFor;
    private string _lapText = "";

    private string? LapLabel(HudView v)
    {
        var lap = v.Frame.Lap;
        if (lap != _lapFor) { _lapFor = lap; _lapText = lap is > 0 ? PooledText.Number("Lap ", lap.Value) : ""; }
        return _lapText.Length > 0 ? _lapText : null;
    }

    private void DebriefList(HudPainter p, HudView v, RectangleF r, Color lostColor, Color gainedColor)
    {
        float s = p.Density, sh = p.LineHeight(Tx) + 3 * s, key = Math.Min(p.Measure(p.LabelText("Most gained"), Lb) + 14 * s, r.Width * 0.45f), x = r.X + key, w = r.Width - key, y = r.Y;
        if (v.Options.Bool("lost"))
        {
            p.Text(p.LabelText("Most lost"), Lb, p.P.Muted, new RectangleF(r.X, y, key, sh));
            if (_worst.Count == 0)
            {
                p.Text("Nothing lost yet", Tx, p.P.Muted, new RectangleF(x, y, w, sh));
                y += sh;
            }
            int most = v.Options.Int("listed");
            for (int i = 0; i < _worst.Count && i < most && y + sh <= r.Bottom + 1; i++)
            {
                var (label, lost, why) = _worst[i];
                string head = PooledText.Concat(label, ": ", PooledText.Number("", lost, "0.00", CultureInfo.CurrentCulture, " " + Units.S));
                float hw = Math.Min(w, p.Measure(head, TxB) + 2);
                p.Text(head, TxB, lostColor, new RectangleF(x, y, hw, sh));
                y += sh;
                if (why.Length == 0) continue;
                string more = PooledText.Concat(" · ", why);
                if (hw + p.Measure(more, Tx) <= w) p.Text(more, Tx, p.P.Text, new RectangleF(x + hw, y - sh, w - hw, sh));
                else if (y + sh <= r.Bottom + 1) { p.Text(why, Tx, p.P.Text, new RectangleF(x, y, w, sh)); y += sh; }
            }
            y += 4 * s;
        }
        if (v.Options.Bool("gained") && y + sh <= r.Bottom + 1)
        {
            p.Text(p.LabelText("Most gained"), Lb, p.P.Muted, new RectangleF(r.X, y, key, sh));
            string gained = _gainedTurns == 0 ? "Nothing gained yet"
                : PooledText.Concat(PooledText.Number("", -_gained, "0.00", CultureInfo.CurrentCulture, " " + Units.S + " in "), RaceFormat.Count(_gainedTurns, "turn"));
            p.Text(gained, _gainedTurns == 0 ? Tx : TxB, _gainedTurns == 0 ? p.P.Muted : gainedColor, new RectangleF(x, y, w, sh));
            y += sh + 4 * s;
        }
        if (!v.Options.Bool("turnsDone") || y + sh > r.Bottom + 1) return;
        int done = 0;
        foreach (var t in _plan!.Turns) if (_d >= t.To) done++;
        p.Text(p.LabelText("Turns done"), Lb, p.P.Muted, new RectangleF(r.X, y, key, sh));
        p.Text(PooledText.Number("", done, " of ", _plan.Turns.Count), Tx, p.P.Text, new RectangleF(x, y, w, sh));
    }
}
