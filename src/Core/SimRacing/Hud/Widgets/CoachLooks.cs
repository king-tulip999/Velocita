using System.Drawing;
using Core.Config;
using Core.SimRacing.Coach;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class CoachWidget
{
    private static readonly string[] CardIds = { "map", "info" };
    private const double CarryZoneM = 25;
    private object? _cardKey;
    private PointF[] _cardLine = Array.Empty<PointF>();
    private PointF[] _cardLoss = Array.Empty<PointF>();
    private Func<double, PointF> _cardAt = _ => PointF.Empty;
    private PlanTurn? _speedTurn;
    private HudUnits _speedUnits;
    private string _speedText = "", _gearText = "";

    internal static string Grade(double lost) => lost < 0.05 ? "A" : lost < 0.15 ? "B" : lost < 0.3 ? "C" : lost < 0.5 ? "D" : "F";

    internal static (double From, double To)? LossZone(CoachCallKind kind, double? brake, double from, double apex, double? throttle, double to) => kind switch
    {
        CoachCallKind.BrakeLater => (brake ?? from, apex),
        CoachCallKind.CarrySpeed => (Math.Max(from, apex - CarryZoneM), Math.Min(to, apex + CarryZoneM)),
        CoachCallKind.ThrottleSooner => (apex, Math.Max(apex + 1, Math.Min(to, throttle ?? to))),
        CoachCallKind.NoClearCall => (brake ?? from, to),
        _ => null,
    };

    private static Color GradeColor(HudPainter p, string grade) => grade switch
    {
        "A" or "B" => p.P.Good,
        "C" => p.P.Warn,
        _ => p.P.Danger,
    };

    private void GradeBadge(HudPainter p, float cx, float cy, string grade, float size)
    {
        var c = GradeColor(p, grade);
        var box = new RectangleF(cx - size / 2, cy - size / 2, size, size);
        p.Fill(box, c, p.CornerRadius(3));
        p.Text(grade, p.Font(Math.Max(9f, size / p.Density * 0.62f), true), HudPalette.On(c), box, HAlign.Center, VAlign.Center, false);
    }

    private string? GroupGrade(CoachGroup g)
    {
        string? worst = null;
        foreach (var t in g.Turns)
        {
            if (Result(t) is not { } r) return null;
            string grade = Grade(r.Lost);
            if (worst is null || string.CompareOrdinal(grade, worst) > 0) worst = grade;
        }
        return worst;
    }

    private CoachGroup? LastDone()
    {
        CoachGroup? done = null;
        foreach (var g in _plan!.Groups)
        {
            if (_d < g.To) break;
            done = g;
        }
        return done;
    }

    private void DrawCard(HudPainter p, HudView v)
    {
        float s = p.Density;
        var o = v.Options;
        var (live, phase, start, goal, d) = Phase();
        var g = Held(live, phase, d);
        var (title, _, cost, _) = CallText(g, p, v.Units);
        string? paused = Paused(v);
        var body = p.Header("Corner card");
        bool bar = o.Bool("brakeBar");
        float barH = bar ? BrakeBarHeight(p) : 0;
        var main = bar ? new RectangleF(body.X, body.Y, body.Width, Math.Max(0, body.Height - barH - 6 * s)) : body;
        float mapW = Math.Min(main.Height, main.Width * 0.42f);
        _sizes[0] = mapW >= 50 * s ? mapW : -1;
        _sizes[1] = 0;
        p.Arrange(v, "coach.card", main, true, 12 * s, CardIds, _sizes.AsSpan(0, 2), _boxes.AsSpan(0, 2));
        if (_boxes[0].Width > 0) CardMap(p, _boxes[0], g);
        var r = _boxes[1];
        float lh = p.LineHeight(Lb), y = r.Y;
        p.Text(TurnHead(p, v, live, phase), Lb, phase == "Approach" ? p.P.Muted : p.P.AccentText, new RectangleF(r.X, y, r.Width, lh));
        y += lh + 2 * s;
        bool quiet = paused is not null || g.Call.Quiet;
        string big = paused is null ? title : p.LabelText(paused);
        var font = p.Font(24f, true);
        if (p.Measure(big, font) > r.Width) font = Vb;
        if (paused is null && p.Measure(big, font) > r.Width) big = p.LabelText(g.Call.Title);
        float bh = p.LineHeight(font);
        if (y + bh <= r.Bottom + 1) p.Text(big, font, quiet ? p.P.Muted : p.P.Heading, new RectangleF(r.X, y, r.Width, bh));
        y += bh + 2 * s;
        if (paused is null && cost.Length > 0 && y + lh <= r.Bottom + 1)
        {
            p.Text(cost, Lb, p.P.DangerText, new RectangleF(r.X, y, r.Width, lh));
            y += lh + 4 * s;
        }
        float sh = p.LineHeight(TxB);
        var turn = g.CallTurn;
        if (!ReferenceEquals(turn, _speedTurn) || v.SpeedUnits != _speedUnits)
        {
            _speedTurn = turn;
            _speedUnits = v.SpeedUnits;
            _speedText = RaceFormat.Speed(turn.MinSpeed, v.SpeedUnits);
            _gearText = turn.Gear > 0 ? PooledText.Number("", turn.Gear) : RaceFormat.Missing;
        }
        if (y + sh <= r.Bottom + 1)
        {
            Stat(p, new RectangleF(r.X, y, r.Width * 0.68f, sh), "Best slowest", _speedText);
            Stat(p, new RectangleF(r.X + r.Width * 0.68f, y, r.Width * 0.32f, sh), "Gear", _gearText);
            y += sh + 4 * s;
        }
        if (o.Bool("grades") && LastDone() is { } done && GroupGrade(done) is { } grade && y + sh <= r.Bottom + 1)
        {
            string caps = p.LabelText("Last corner");
            var small = p.Font(10.5f, true);
            float lw = p.Measure(caps, small) + 6 * s;
            p.Text(caps, small, p.P.Muted, new RectangleF(r.X, y, lw, sh));
            GradeBadge(p, r.X + lw + sh / 2, y + sh / 2, grade, sh);
        }
        if (bar && barH > 0) BrakeBar(p, v, new RectangleF(body.X, body.Bottom - barH, body.Width, barH));
    }

    private void CardMap(HudPainter p, RectangleF r, CoachGroup g)
    {
        float s = p.Density;
        var plan = _plan!;
        p.Fill(r, HudPalette.Alpha(p.P.Text, p.P.Dark ? 8 : 12), p.CornerRadius(6));
        var box = r.Inflated(-10 * s, -10 * s);
        double a = Math.Max(0, g.From - 60), bEnd = Math.Min(plan.Length - plan.Step, g.To + 20);
        var key = (plan, g.Index, box.X, box.Y, box.Width, box.Height);
        if (!Equals(_cardKey, key))
        {
            _cardKey = key;
            var (lx, ly) = plan.Line(plan.Best);
            (_cardLine, _cardAt) = Project(lx, ly, plan.Step, a, bEnd, box, 3);
            var t = g.CallTurn;
            _cardLoss = Array.Empty<PointF>();
            if (LossZone(g.Call.Kind, t.Brake, t.From, t.Apex, t.Throttle, t.To) is { } zone && zone.To > zone.From)
            {
                var pts = new List<PointF>();
                double lo = Math.Max(a, zone.From), hi = Math.Min(bEnd, zone.To);
                for (double m = lo; m < hi; m += 3) pts.Add(_cardAt(m));
                pts.Add(_cardAt(hi));
                if (pts.Count > 1) _cardLoss = pts.ToArray();
            }
        }
        if (_cardLine.Length > 1)
        {
            p.G.DrawLines(p.Pen(p.Sunken(0.25), 10 * s), _cardLine);
            p.G.DrawLines(p.Pen(HudPalette.Alpha(p.P.Heading, 210), 2.5f * s), _cardLine);
        }
        if (_cardLoss.Length > 1)
        {
            if (p.P.Dark && !p.ReducedGlow) p.G.DrawLines(p.Pen(HudPalette.Alpha(p.P.Danger, 70), 11 * s), _cardLoss);
            p.G.DrawLines(p.Pen(p.P.Danger, 5 * s), _cardLoss);
        }
        foreach (var t in g.Turns)
            if (t.Brake is { } br) { var q = _cardAt(br); p.Dot(q.X, q.Y, 3.5f * s, p.P.Heading); p.Dot(q.X, q.Y, 2f * s, p.P.Danger); }
        if (_d >= a && _d <= bEnd) { var c = _cardAt(_d); MapMarks.NowDot(p, c.X, c.Y, 4.5f * s); }
    }

    private float BrakeBarHeight(HudPainter p) => MathF.Ceiling(p.LineHeight(Lb) + 3 * p.Density + 10 * p.Density);

    private double NextBrake()
    {
        var plan = _plan!;
        foreach (var t in plan.Turns)
            if (t.Brake is { } b && b + PastBrakeM > _d) return b - _d;
        return plan.Turns[0].Brake is { } first ? plan.Length - _d + first : double.NaN;
    }

    private void BrakeBar(HudPainter p, HudView v, RectangleF r)
    {
        float s = p.Density, lh = p.LineHeight(Lb);
        double to = NextBrake();
        var bar = new RectangleF(r.X, r.Bottom - 10 * s, r.Width, 10 * s);
        float rad = Math.Min(4 * s, bar.Height / 2);
        p.Fill(bar, p.P.SurfaceAlt, rad);
        if (double.IsNaN(to))
        {
            p.Text(p.LabelText("No brake point ahead"), Lb, p.P.Faint, new RectangleF(r.X, r.Y, r.Width, lh));
            return;
        }
        bool past = to <= 0, near = to <= BoardsM;
        double frac = past ? 1 : Math.Clamp(to / BoardsM, 0, 1);
        var color = past ? p.P.Danger : to < 50 ? p.P.Danger : near ? p.P.Warn : HudPalette.Alpha(p.P.Muted, 160);
        float w = MathF.Round(bar.Width * (float)frac);
        if (w > 1)
        {
            var fill = new RectangleF(bar.X, bar.Y, w, bar.Height);
            if (near && p.P.Dark && !p.ReducedGlow) p.Glow(fill, color, rad);
            p.Fill(fill, color, rad);
        }
        string label = past ? p.LabelText("Brake") : near ? p.LabelText("Brake point in") : p.LabelText("Next brake point in");
        float lw = p.Measure(label, Lb) + 6 * s;
        p.Text(label, Lb, past ? p.P.DangerText : p.P.Muted, new RectangleF(r.X, r.Y, Math.Min(lw, r.Width), lh));
        if (past) return;
        string dist = RaceFormat.Distance(Math.Ceiling(to / 10) * 10, v.Units);
        p.Text(dist, Lb, near ? p.P.Heading : p.P.Text, new RectangleF(r.X + lw, r.Y, Math.Max(0, r.Width - lw), lh));
    }

    private void DebriefGrades(HudPainter p, RectangleF box)
    {
        float s = p.Density, size = 15 * s;
        var plan = _plan!;
        float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
        foreach (var t in plan.Turns)
        {
            if (Result(t) is not { } r) continue;
            var at = _mapAt(Math.Min(t.Apex, plan.Length - plan.Step));
            float dx = at.X - cx, dy = at.Y - cy, len = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
            float bx = Math.Clamp(at.X + dx / len * 12 * s, box.X + size / 2, box.Right - size / 2);
            float by = Math.Clamp(at.Y + dy / len * 12 * s, box.Y + size / 2, box.Bottom - size / 2);
            GradeBadge(p, bx, by, Grade(r.Lost), size);
        }
    }
}
