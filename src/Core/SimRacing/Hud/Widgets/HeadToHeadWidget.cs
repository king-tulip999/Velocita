using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class HeadToHeadWidget : HudWidget
{
    public const string Rows = "rows", Ticker = "ticker", Corners = "corners", Map = "map", Battle = "battle", Trend = "trend", Tug = "tug", Grid = "grid", FaceOff = "faceoff";
    private const double Hysteresis = 0.25, InRange = 1.0, PieceScale = 0.1, Even = 0.02, PieceEven = 0.004;
    private const int MapSamples = 240, SamplesPerPiece = MapSamples / DuelLog.Pieces;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Rows,
            new HudChoice(Rows, "Duel rows", "Ahead, you and behind, with each sector, last lap, gap and trend"),
            new HudChoice(Ticker, "Ticker", "One line per close car: gap, the sector that swung most, trend"),
            new HudChoice(Corners, "Corner bars", "Time gained and lost through 24 parts of the lap, with turn names"),
            new HudChoice(Map, "Track map", "Time gained and lost painted on the track map"),
            new HudChoice(Battle, "Battle line", "Both gaps on one bar, and where to attack or defend"),
            new HudChoice(Trend, "Gap trend", "The gap at the line each lap, and whether anyone catches before the flag"),
            new HudChoice(Tug, "Tug of war", "One bar per car that slides toward you or them as the gap changes"),
            new HudChoice(Grid, "Sector grid", "Each sector side by side for you and them, the winner's cell lit"),
            new HudChoice(FaceOff, "Face-off", "Your number big on one side, theirs on the other, the gap between")),
        TitleRow,
        HudOption.Number("within", "Show a car within", 2, 0.5, 10, 0.1, Units.S, "A car shows once the gap to it is this small, and goes again a little after it grows past it"),
        HudOption.Choice("cars", "Cars", "both", new HudChoice("both", "Ahead and behind"), new HudChoice("ahead", "Only the car ahead"), new HudChoice("behind", "Only the car behind")),
        HudOption.Bool("colorKey", "Color key", true, "A line under the rows that says what the sector colors mean"),
        HudOption.Bool("zones", "Attack and defend zones", true, "The shaded zones each side of you on the line, with their names"),
        HudOption.Choice("sectors", "Sectors", "all", new HudChoice("all", "Every sector line"), new HudChoice("3", "Merge to 3", "Joins iRacing's sector lines into three parts of the lap")),
    };

    private readonly DuelSnapshot _ahead = new(), _behind = new();
    private readonly MySectors _mine = new();
    private bool _stickyAhead, _stickyBehind, _showAhead, _showBehind;
    private double _aheadGap, _behindGap;
    private double? _aheadTrend, _behindTrend;
    private const double PreviewSwing = 0.35, PreviewPeriod = 7;
    private long _seq = long.MinValue;
    private IReadOnlyList<double>? _rawStarts;
    private int _target = -1;
    private int[] _groups = Array.Empty<int>();
    private IReadOnlyList<double> _starts = Array.Empty<double>();
    private readonly PointF[] _tri = new PointF[3];
    private readonly List<(string Text, Font Font, Color Color, bool Space)> _runs = new();
    private readonly HudMapSource _maps = new();

    public override bool HasContent(HudView v)
    {
        Refresh(v, false);
        return _showAhead || _showBehind;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Head to head")) return;
        Refresh(v, p.IsPreview);
        if (p.IsPreview && v.Frame.Simulated && !p.ReducedMotion) Drift(v.Now);
        string style = v.Options.Choice("style");
        if (style != Ticker && p.Bounds.Height < p.PillHeight + 64 * p.Density)
        {
            DrawTicker(p, v);
            return;
        }
        switch (style)
        {
            case Ticker: DrawTicker(p, v); break;
            case Corners: DrawCorners(p, v); break;
            case Map: DrawMap(p, v); break;
            case Battle: DrawBattle(p, v); break;
            case Trend: DrawTrend(p, v); break;
            case Tug: DrawTug(p, v); break;
            case Grid: DrawGrid(p, v); break;
            case FaceOff: DrawFaceOff(p, v); break;
            default: DrawRows(p, v); break;
        }
    }

    private void Refresh(HudView v, bool preview)
    {
        var f = v.Frame;
        int target = v.Options.Choice("sectors") == "3" ? 3 : 0;
        var raw = v.Race.Duels.SectorStarts;
        if (!ReferenceEquals(raw, _rawStarts) || target != _target)
        {
            _rawStarts = raw;
            _target = target;
            _groups = DuelSectors.Groups(raw, target);
            _starts = _groups.Select(i => raw[i]).ToArray();
            _seq = long.MinValue;
        }
        if (f.Sequence != _seq)
        {
            _seq = f.Sequence;
            var (a, b) = DuelLog.Rivals(f);
            double now = f.SessionTime ?? 0;
            bool race = f.SessionKind == SessionKind.Race;
            int me = f.PlayerCarIdx;
            var log = v.Race.Duels;
            log.Fill(_ahead, me, a, race, now, a >= 0 && f.CarOnPitRoad[a]);
            log.Fill(_behind, me, b, race, now, b >= 0 && f.CarOnPitRoad[b]);
            log.FillMine(_mine, me, now);
            MergeSectors(_ahead);
            MergeSectors(_behind);
            _aheadGap = _ahead.Gap;
            _behindGap = _behind.Gap;
            _aheadTrend = _ahead.Trend;
            _behindTrend = _behind.Trend;
            _mine.Count = DuelSectors.Merge(_mine.Sector, _mine.Count, _groups);
            string cars = v.Options.Choice("cars");
            double within = v.Options.Number("within");
            _stickyAhead = Visible(_ahead, cars != "behind", within, _stickyAhead);
            _stickyBehind = Visible(_behind, cars != "ahead", within, _stickyBehind);
        }
        _showAhead = _stickyAhead;
        _showBehind = _stickyBehind;
        if (preview && !_showAhead && !_showBehind)
        {
            string cars = v.Options.Choice("cars");
            _showAhead = cars != "behind" && _ahead.HasGap;
            _showBehind = cars != "ahead" && _behind.HasGap;
        }
    }

    private void Drift(double now)
    {
        double phase = 2 * Math.PI * (now % PreviewPeriod) / PreviewPeriod;
        Swing(_ahead, _aheadGap, _aheadTrend, Math.Sin(phase), Math.Cos(phase));
        Swing(_behind, _behindGap, _behindTrend, -Math.Sin(phase), -Math.Cos(phase));
    }

    private static void Swing(DuelSnapshot s, double gap, double? trend, double wave, double slope)
    {
        if (!s.HasGap) return;
        double size = Math.Max(0.1, Math.Abs(gap) + PreviewSwing * wave);
        s.Gap = gap < 0 ? -size : size;
        s.Trend = (trend ?? 0) + (gap < 0 ? -1 : 1) * 0.2 * slope;
    }

    private void MergeSectors(DuelSnapshot s)
    {
        DuelSectors.Merge(s.LastSector, s.Sectors, _groups);
        s.Sectors = DuelSectors.Merge(s.Sector, s.Sectors, _groups);
    }

    private static bool Visible(DuelSnapshot s, bool allowed, double within, bool was)
    {
        if (!allowed || s.Car < 0 || !s.HasGap) return false;
        double g = Math.Abs(s.Gap);
        return g <= within || was && g <= within + Hysteresis;
    }

    private bool Shown(DuelRole r) => r == DuelRole.Ahead ? _showAhead : _showBehind;

    private DuelSnapshot Of(DuelRole r) => r == DuelRole.Ahead ? _ahead : _behind;

    private int ShownCount => (_showAhead ? 1 : 0) + (_showBehind ? 1 : 0);

    private static readonly DuelRole[] Roles = { DuelRole.Ahead, DuelRole.Behind };

    private static Color RoleColor(HudPainter p, DuelRole r) => r == DuelRole.Ahead ? p.P.Attack : p.P.Defend;

    private static string RoleWord(DuelRole r) => r == DuelRole.Ahead ? "Attack" : "Defend";

    private static string WithinText(HudView v) => PooledText.Number("Within ", v.Options.Number("within"), "0.0", Inv, " " + Units.S);

    private static string Nobody(HudView v) => PooledText.Number("Nobody within ", v.Options.Number("within"), "0.0", Inv, " " + Units.S);

    private static string GapText(DuelRole r, double gap) => PooledText.Number(r == DuelRole.Ahead ? "+" : "−", Math.Abs(gap), "0.000", Inv);

    private static string Number(TelemetryFrame f, int car) =>
        f.Session.ByCar.TryGetValue(car, out var d) && d.CarNumber.Length > 0 ? PooledText.Concat("#", d.CarNumber) : RaceFormat.Missing;

    private static string Position(TelemetryFrame f, int car)
    {
        if ((uint)car >= TelemetryFrame.MaxCars) return RaceFormat.Missing;
        int pos = f.CarClassPosition[car] > 0 ? f.CarClassPosition[car] : f.CarPosition[car];
        return pos > 0 ? PooledText.Number("", pos) : RaceFormat.Missing;
    }

    private static string Seconds(double s) => s >= 60 ? RaceFormat.LapTime(s, 2) : PooledText.Number("", s, "0.00", Inv);

    private static string Delta(double v) => RaceFormat.Gap(v, 2);

    private static Color DeltaColor(HudPainter p, double v) => Math.Abs(v) < Even ? p.P.Muted : v < 0 ? p.P.GoodText : p.P.DangerText;

    private float TriangleSide(HudPainter p) => MathF.Round(6 * p.Density);

    private float TagHeight(HudPainter p) => MathF.Ceiling(p.LineHeight(p.Label) + 2 * p.Density);

    private float TagWidth(HudPainter p, DuelRole r) => MathF.Ceiling(p.Measure(p.LabelText(RoleWord(r)), p.Label) + TriangleSide(p) + 15 * p.Density);

    private float WidestTag(HudPainter p) => Math.Max(TagWidth(p, DuelRole.Ahead), TagWidth(p, DuelRole.Behind));

    private void Triangle(HudPainter p, float x, float cy, float side, bool up, Color c)
    {
        float h = side * 0.8f;
        if (up)
        {
            _tri[0] = new PointF(x, cy + h / 2);
            _tri[1] = new PointF(x + side, cy + h / 2);
            _tri[2] = new PointF(x + side / 2, cy - h / 2);
        }
        else
        {
            _tri[0] = new PointF(x, cy - h / 2);
            _tri[1] = new PointF(x + side, cy - h / 2);
            _tri[2] = new PointF(x + side / 2, cy + h / 2);
        }
        p.G.FillPolygon(p.Brush(c), _tri);
    }

    private void Pointer(HudPainter p, float tipX, float cy, float side, bool left, Color c)
    {
        float h = side * 0.6f, back = left ? tipX + side * 0.8f : tipX - side * 0.8f;
        _tri[0] = new PointF(tipX, cy);
        _tri[1] = new PointF(back, cy - h);
        _tri[2] = new PointF(back, cy + h);
        p.G.FillPolygon(p.Brush(c), _tri);
    }

    private float Tag(HudPainter p, DuelRole r, float x, float cy)
    {
        float d = p.Density, h = TagHeight(p), w = TagWidth(p, r), s = TriangleSide(p);
        var c = RoleColor(p, r);
        var box = new RectangleF(x, MathF.Round(cy - h / 2), w, h);
        p.Fill(box, p.Solid(HudPalette.Mix(p.PanelColor, c, 0.24), 230), p.CornerRadius(3));
        Triangle(p, x + 5 * d, box.Y + h / 2, s, r == DuelRole.Ahead, c);
        float tx = x + 5 * d + s + 4 * d;
        p.Text(p.LabelText(RoleWord(r)), p.Label, c, new RectangleF(tx, box.Y, box.Right - tx, h), HAlign.Left, VAlign.Center, false);
        return box.Right;
    }

    private float ChipWidth(HudPainter p, string text) => MathF.Ceiling(p.Measure(p.LabelText(text), p.Label) + 10 * p.Density);

    private float Chip(HudPainter p, string text, float x, float cy)
    {
        float h = TagHeight(p), w = ChipWidth(p, text);
        var box = new RectangleF(x, MathF.Round(cy - h / 2), w, h);
        p.Fill(box, p.Solid(p.P.WarnSoft, 230), p.CornerRadius(3));
        p.Text(p.LabelText(text), p.Label, p.P.WarnText, box, HAlign.Center, VAlign.Center, false);
        return box.Right;
    }

    private static string? Flag(DuelSnapshot s) => s.InPits ? "Pit" : s.OffTrack ? "Off track" : null;

    private void Cell(HudPainter p, RectangleF r, DuelValue c, bool absolute, double now)
    {
        var tile = p.Solid(p.Raised(p.P.Dark ? 0.1 : 0.07), 220);
        float radius = p.CornerRadius(4);
        if (c.State == DuelState.None)
        {
            p.Fill(r, HudPalette.Alpha(tile, 110), radius);
            p.Text(RaceFormat.Missing, p.SmallBold, p.P.Faint, r, HAlign.Center, VAlign.Center, false);
            return;
        }
        bool ghost = c.State == DuelState.Ghost;
        Color fg = absolute ? p.P.Heading : DeltaColor(p, c.Value), bg = tile;
        if (!absolute && c.State == DuelState.Done && Math.Abs(c.Value) >= Even) bg = p.Solid(c.Value < 0 ? p.P.GoodSoft : p.P.DangerSoft, 220);
        if (ghost)
        {
            bg = HudPalette.Alpha(bg, 100);
            fg = HudPalette.Alpha(fg, 120);
        }
        p.Fill(r, bg, radius);
        if (c.State == DuelState.Live)
        {
            p.Outline(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), p.P.Accent, 1, radius);
            int alpha = p.NoFlash ? 255 : (int)(150 + 105 * Math.Abs(Math.Sin(now * Math.PI)));
            float dot = 2 * p.Density;
            p.Dot(r.Right - 4 * p.Density, r.Y + 4 * p.Density, dot, HudPalette.Alpha(p.P.AccentText, alpha));
        }
        p.Text(absolute ? Seconds(c.Value) : Delta(c.Value), p.SmallBold, fg, r, HAlign.Center, VAlign.Center, false);
    }

    private float Space(HudPainter p, Font font) => Math.Max(1, p.Measure("x x", font) - p.Measure("xx", font));

    private void Run(string text, Font font, Color color, bool space = true) => _runs.Add((text, font, color, space));

    private float RunsWidth(HudPainter p)
    {
        float w = 0;
        for (int i = 0; i < _runs.Count; i++)
        {
            var (text, font, _, space) = _runs[i];
            if (i > 0 && space) w += Space(p, font);
            w += p.Measure(text, font);
        }
        return w;
    }

    private void DrawRuns(HudPainter p, RectangleF line)
    {
        float x = line.X;
        for (int i = 0; i < _runs.Count; i++)
        {
            var (text, font, color, space) = _runs[i];
            if (i > 0 && space) x += Space(p, font);
            float w = p.Measure(text, font), room = line.Right - x;
            if (room <= 2) break;
            p.Text(text, font, color, new RectangleF(x, line.Y, Math.Min(w + 2, room), line.Height), HAlign.Left, VAlign.Center, w > room);
            x += w;
        }
        _runs.Clear();
    }

    private void DuelRuns(HudPainter p, DuelSnapshot s, DuelRole r, double? lapsLeft, bool tail)
    {
        var muted = p.P.Muted;
        if (s.TrendLaps == 0)
        {
            Run("Trend after one full lap", p.Small, p.P.Faint);
            return;
        }
        bool ahead = r == DuelRole.Ahead;
        double closing = s.Closing(r);
        if (closing > Even)
        {
            Run(ahead ? "You're closing" : "Closing on you", p.Small, muted);
            Run(PooledText.Number("", closing, "0.00", Inv, PerLap), p.SmallBold, ahead ? p.P.GoodText : p.P.DangerText);
            if (!tail) return;
            Run("·", p.Small, p.P.Faint);
            int need = Math.Max(1, (int)Math.Ceiling(Math.Abs(s.Gap) / closing));
            if (lapsLeft is { } left && need > left) Run("not before the flag", p.Small, muted);
            else
            {
                Run(ahead ? "catch in" : "reaches you in", p.Small, muted);
                Run(RaceFormat.About(RaceFormat.Count(need, "lap")), p.SmallBold, p.P.Heading);
            }
        }
        else if (closing < -Even)
        {
            Run(ahead ? "Pulling away" : "Dropping back", p.Small, muted);
            Run(PooledText.Number("", -closing, "0.00", Inv, PerLap), p.SmallBold, ahead ? p.P.DangerText : p.P.GoodText);
            if (!tail) return;
            Run("·", p.Small, p.P.Faint);
            Run(ahead ? "out of reach at this pace" : "not catching you", p.Small, muted);
        }
        else
        {
            Run("Holding the gap", p.SmallBold, muted);
            if (!tail) return;
            Run("·", p.Small, p.P.Faint);
            Run(ahead ? "not closing" : "not catching you", p.Small, muted);
        }
    }

    private static double? LapsLeft(HudView v) => v.Race.LapsToGoEstimate(v.Frame) is { } t ? Math.Max(0, Math.Floor(t.Laps + 1e-6)) : null;

    private static string? LapOf(HudView v)
    {
        var f = v.Frame;
        int lap = f.Lap ?? (f.LapCompleted ?? 0) + 1;
        if (lap <= 0) return null;
        if (v.Race.LapsToGoEstimate(f) is not { } t) return PooledText.Number("Lap ", lap);
        int total = lap + Math.Max(0, (int)Math.Floor(t.Laps + 1e-6));
        return PooledText.Concat(PooledText.Number("Lap ", lap, " of "), t.Forecast ? "≈" : "", PooledText.Number("", total));
    }

    [ThreadStatic] private static Dictionary<string, string>? _initialed;

    private static string Initialed(TelemetryFrame f, int car)
    {
        if (!f.Session.ByCar.TryGetValue(car, out var d) || d.Name.Length == 0) return "";
        var names = _initialed ??= new Dictionary<string, string>(StringComparer.Ordinal);
        if (names.TryGetValue(d.Name, out var known)) return known;
        if (names.Count >= 1024) names.Clear();
        var parts = d.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return names[d.Name] = parts.Length < 2 ? d.Name : string.Concat(parts[0].AsSpan(0, 1), ". ", string.Join(' ', parts, 1, parts.Length - 1));
    }

    private void KeyRuns(HudPainter p)
    {
        Run("Sector cells:", p.Small, p.P.Muted);
        Run("green = you were quicker,", p.SmallBold, p.P.GoodText);
        Run("red = they were", p.SmallBold, p.P.DangerText);
    }

    private const string PerLap = " " + Units.S + " a lap";

    private void DrawEmpty(HudPainter p, HudView v, string title)
    {
        float h = p.LineHeight(p.Small) * 2.2f;
        p.NeedBelow(p.HeaderBody(), h);
        var area = p.Header(title, null, null, h);
        p.Text(Nobody(v), p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
    }

    private string Zone(HudPainter p, HudView v, int from, int to, Font font, float room)
    {
        var turns = v.Race.Turns.All;
        double a = from / (double)DuelLog.Pieces, b = (to + 1) / (double)DuelLog.Pieces;
        string? first = null, last = null, before = null;
        for (int i = 0; i < turns.Count; i++)
        {
            var (pct, name) = turns[i];
            if (pct >= a && pct < b) { first ??= name; last = name; }
            else if (pct < a) before = name;
        }
        string text = first is not null ? ReferenceEquals(first, last) ? first : PooledText.Concat(first, "–", last!)
            : before is not null ? PooledText.Concat("after ", before) : SectorName(v, a);
        return p.Measure(text, font) <= room ? text : SectorName(v, a);
    }

    private string SectorName(HudView v, double pct) => PooledText.Number("S", LapMath.SectorAt(_starts, pct) + 1);

    private string NextTurn(HudView v, int to)
    {
        double b = (to + 1) / (double)DuelLog.Pieces;
        var turns = v.Race.Turns.All;
        for (int i = 0; i < turns.Count; i++) if (turns[i].Pct >= b) return turns[i].Name;
        return turns.Count > 0 ? turns[0].Name : SectorName(v, b - Math.Floor(b));
    }

    private static (int Best, double BestV, int Worst, double WorstV) Swings(DuelSnapshot s)
    {
        int best = 0, worst = 0;
        double bv = 0, wv = 0;
        for (int i = 0; i <= DuelLog.Pieces - 3; i++)
        {
            double v = s.LastPiece[i] + s.LastPiece[i + 1] + s.LastPiece[i + 2];
            if (v < bv) { bv = v; best = i; }
            if (v > wv) { wv = v; worst = i; }
        }
        return (best, bv, worst, wv);
    }

    private float ZoneRoom(HudPainter p) => 120 * p.Density;

    private static readonly string[] RowsParts = { "pos", "num", "driver", "sectors", "last", "gap" };
    private static readonly string[] RowsBlocks = { "table", "key" };
    private static readonly string[] TickerParts = { "id", "trend" };
    private static readonly string[] CornersParts = { "head", "chart", "turns", "foot" };
    private static readonly string[] MapParts = { "body", "foot" };
    private static readonly string[] MapBodyParts = { "map", "side" };
    private static readonly string[] BattleParts = { "gauge", "rivals" };
    private static readonly string[] TrendParts = { "chart", "foot" };
    private readonly RectangleF[] _cols = new RectangleF[6];

    private static void Place(HudPainter p, HudView v, string group, RectangleF area, bool row, float gap, string[] ids, ReadOnlySpan<float> sizes, Span<RectangleF> boxes, bool register)
    {
        if (register) p.Arrange(v, group, area, row, gap, ids, sizes, boxes);
        else HudArrange.Lay(area, row, gap, v.Options.Arranged(group, ids), sizes, boxes);
    }

    private void DrawRows(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        var font = p.Body;
        var bold = p.Bold;
        var cellFont = p.SmallBold;
        int n = Math.Max(1, _starts.Count);
        float gap = 6 * d, lead = 3 * d + 6 * d, cellGap = 3 * d;
        float posW = MathF.Ceiling(p.Measure("00", bold) + 8 * d);
        float numW = MathF.Ceiling(p.Measure("#000", font) + 2 * d);
        float cellW = MathF.Ceiling(Math.Max(p.Measure("−0.00", cellFont), p.Measure("00.00", cellFont)) + 12 * d);
        float lastW = MathF.Ceiling(p.Measure("0:00.00", cellFont) + 12 * d);
        float gapW = MathF.Ceiling(p.Measure("−0.000", bold) + 2 * d);
        float nameMin = WidestTag(p) + 6 * d + MathF.Ceiling(p.Measure("Megan Price", font));
        float rowH = MathF.Round(p.LineHeight(font) * 1.42f * d);
        float subH = MathF.Ceiling(p.LineHeight(p.Small) + 3 * d);
        float headH = MathF.Ceiling(p.LineHeight(p.Tiny) + 4 * d);
        float fixedW = lead + posW + gap + numW + gap + gap + n * cellW + (n - 1) * cellGap + gap + lastW + gap + gapW;
        bool none = !_showAhead && !_showBehind;
        float content = headH + rowH + (_showAhead ? rowH + subH : 0) + (_showBehind ? rowH + subH : 0) + (none ? subH : 0);
        if (!none && (p.Bounds.Width < fixedW + nameMin + 16 * d || p.HeaderBody().Height < content - 1))
        {
            DrawTicker(p, v);
            return;
        }
        p.NeedWidth(fixedW + nameMin + 16 * d);
        float keyH = MathF.Ceiling(p.LineHeight(p.Small) + 8 * d);
        float full = headH + (rowH + subH) * 2 + rowH;
        p.NeedBelow(p.HeaderBody(), full + (v.Options.Bool("colorKey") ? keyH : 0));
        bool key = !none && v.Options.Bool("colorKey") && p.HeaderBody().Height >= content + keyH - 1;
        var area = p.Header("Head to head", LapOf(v) ?? WithinText(v), null, content + (key ? keyH : 0));
        Span<RectangleF> blocks = stackalloc RectangleF[2];
        p.Arrange(v, "headtohead.rows.parts", new RectangleF(area.X, area.Y, area.Width, content + (key ? keyH : 0)), false, 0, RowsBlocks, stackalloc float[] { content, key ? keyH : -1 }, blocks);
        if (key)
        {
            var keyBox = blocks[1];
            p.Line(area.X - 2 * d, MathF.Round(keyBox.Y) + 0.5f, area.Right + 2 * d, MathF.Round(keyBox.Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 140), 1);
            KeyRuns(p);
            DrawRuns(p, new RectangleF(area.X + 4 * d, keyBox.Y + 2 * d, area.Width - 4 * d, keyH - 2 * d));
        }
        float nameW = Math.Max(40, area.Width - fixedW);
        float sectorsW = n * cellW + (n - 1) * cellGap;
        p.Arrange(v, "headtohead.rows", new RectangleF(area.X + lead, blocks[0].Y, area.Width - lead, content), true, gap, RowsParts, stackalloc float[] { posW, numW, nameW, sectorsW, lastW, gapW }, _cols);
        float posX = _cols[0].X, numX = _cols[1].X, nameX = _cols[2].X, cellsX = _cols[3].X, lastX = _cols[4].X, gapX = _cols[5].X;
        double? lapsLeft = LapsLeft(v);
        float y = blocks[0].Y;

        var tiny = p.Tiny;
        var faint = p.P.Faint;
        p.Text(p.LabelText("Pos"), tiny, faint, new RectangleF(posX, y, posW, headH), HAlign.Center, VAlign.Center, false);
        p.Text("#", tiny, faint, new RectangleF(numX, y, numW, headH), HAlign.Left, VAlign.Center, false);
        p.Text(p.LabelText("Driver"), tiny, faint, new RectangleF(nameX, y, nameW, headH), HAlign.Left, VAlign.Center, false);
        for (int i = 0; i < n; i++)
            p.Text(PooledText.Number("S", i + 1), tiny, faint, new RectangleF(cellsX + i * (cellW + cellGap), y, cellW, headH), HAlign.Center, VAlign.Center, false);
        p.Text(p.LabelText("Last lap"), tiny, faint, new RectangleF(lastX, y, lastW, headH), HAlign.Center, VAlign.Center, false);
        p.Text(p.LabelText("Gap"), tiny, faint, new RectangleF(gapX, y, gapW, headH), HAlign.Right, VAlign.Center, false);
        y += headH;

        void Columns(float rowY, string pos, string num)
        {
            p.Text(pos, bold, p.P.Heading, new RectangleF(posX, rowY, posW, rowH), HAlign.Center, VAlign.Center, false);
            p.Text(num, font, p.P.Muted, new RectangleF(numX, rowY, numW, rowH), HAlign.Left, VAlign.Center);
        }

        float cellY(float rowY) => rowY + MathF.Round(4 * d);
        float cellH = rowH - MathF.Round(8 * d);

        void Rival(DuelRole role, bool alternate)
        {
            var s = Of(role);
            var box = new RectangleF(area.X - 2 * d, y, area.Width + 4 * d, rowH + subH);
            if (alternate) p.Fill(box, HudPalette.Alpha(p.P.Heading, 7));
            p.Fill(new RectangleF(box.X, box.Y, 3 * d, box.Height), RoleColor(p, role));
            Columns(y, Position(f, s.Car), Number(f, s.Car));
            float cy = y + rowH / 2;
            float tx = Tag(p, role, nameX, cy) + 6 * d;
            string? flag = Flag(s);
            float flagW = flag is null ? 0 : ChipWidth(p, flag) + 6 * d;
            float nameRoom = Math.Max(0, nameX + nameW - tx - flagW);
            string name = RaceState.Name(f, s.Car);
            p.Text(name, bold, p.P.Heading, new RectangleF(tx, y, nameRoom, rowH), HAlign.Left, VAlign.Center);
            if (flag is not null) Chip(p, flag, tx + Math.Min(nameRoom, p.Measure(name, bold) + 2) + 6 * d, cy);
            for (int i = 0; i < n; i++)
                Cell(p, new RectangleF(cellsX + i * (cellW + cellGap), cellY(y), cellW, cellH), i < s.Sectors ? s.Sector[i] : DuelValue.Empty, false, v.Now);
            Cell(p, new RectangleF(lastX, cellY(y), lastW, cellH), s.LastLap is { } l ? new DuelValue(l, DuelState.Done) : DuelValue.Empty, false, v.Now);
            p.Text(GapText(role, s.Gap), bold, RoleColor(p, role), new RectangleF(gapX, y, gapW, rowH), HAlign.Right, VAlign.Center, false);
            DuelRuns(p, s, role, lapsLeft, true);
            DrawRuns(p, new RectangleF(nameX, y + rowH - 3 * d, area.Right - nameX, subH));
            y += rowH + subH;
        }

        if (_showAhead) Rival(DuelRole.Ahead, false);
        {
            int me = f.PlayerCarIdx;
            var box = new RectangleF(area.X - 2 * d, y, area.Width + 4 * d, rowH);
            p.YouRow(box);
            if (p.P.HighlightEdge is { } edge) p.Outline(new RectangleF(box.X + 0.5f, box.Y + 0.5f, box.Width - 1, box.Height - 1), edge);
            Columns(y, Position(f, me), Number(f, me));
            float youX = nameX;
            p.Text(RaceState.Name(f, me), bold, p.P.PlayerText, new RectangleF(youX, y, Math.Max(0, nameX + nameW - youX), rowH), HAlign.Left, VAlign.Center);
            for (int i = 0; i < n; i++)
                Cell(p, new RectangleF(cellsX + i * (cellW + cellGap), cellY(y), cellW, cellH), i < _mine.Count ? _mine.Sector[i] : DuelValue.Empty, true, v.Now);
            Cell(p, new RectangleF(lastX, cellY(y), lastW, cellH), _mine.LastLap is { } ml ? new DuelValue(ml, DuelState.Done) : DuelValue.Empty, true, v.Now);
            p.Text(RaceFormat.Missing, bold, p.P.PlayerText, new RectangleF(gapX, y, gapW, rowH), HAlign.Right, VAlign.Center, false);
            y += rowH;
        }
        if (_showBehind) Rival(DuelRole.Behind, _showAhead);
        if (none) p.Text(Nobody(v), p.Small, p.P.Faint, new RectangleF(area.X, y, area.Width, subH), HAlign.Center, VAlign.Center);
    }

    private void DrawTicker(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density, pad = 8 * d, sepGap = 9 * d;
        var gapFont = p.Font(18f, true);
        float h = MathF.Ceiling(Math.Max(p.LineHeight(gapFont), p.LineHeight(p.SmallBold)) + 10 * d), between = 4 * d;
        var small = p.SmallBold;
        var label = p.Label;
        string behindWord = p.LabelText(Units.S + " behind"), aheadWord = p.LabelText(Units.S + " ahead");
        float natural = 3 * d + pad + WidestTag(p) + 8 * d + p.Measure("#000", small) + 5 * d + p.Measure("M. Fernández", small) + 8 * d + p.Measure("0.00", gapFont) + 4 * d
            + Math.Max(p.Measure(behindWord, label), p.Measure(aheadWord, label)) + 6 * d + ChipWidth(p, "Off track")
            + sepGap * 2 + p.Measure("Closing on you 0.00" + PerLap, p.SmallBold) + pad;
        p.Need(MathF.Ceiling(natural), h * 2 + between);
        float y = 0;
        bool any = false, register = true;
        Span<float> sizes = stackalloc float[2];
        Span<RectangleF> parts = stackalloc RectangleF[2];
        foreach (var role in Roles)
        {
            if (!Shown(role)) continue;
            any = true;
            var s = Of(role);
            var box = new RectangleF(0, y, p.Bounds.Width, h);
            p.Panel(box);
            var c = RoleColor(p, role);
            p.Fill(new RectangleF(box.X, box.Y, 3 * d, box.Height), c);
            float cy = box.Y + h / 2, left = box.X + 3 * d + pad, right = box.Right - pad;
            string num = Number(f, s.Car), who = Initialed(f, s.Car);
            float numW = p.Measure(num, small), whoW = who.Length > 0 ? p.Measure(who, small) + 5 * d : 0;
            string gap = PooledText.Number("", Math.Abs(s.Gap), "0.00", Inv);
            float gapW = p.Measure(gap, gapFont);
            string word = role == DuelRole.Ahead ? aheadWord : behindWord;
            float wordW = p.Measure(word, label);
            string? flag = Flag(s);
            sizes[0] = TagWidth(p, role) + 8 * d + numW + 5 * d + whoW + 8 * d + gapW + 4 * d + wordW + (flag is null ? 0 : 6 * d + ChipWidth(p, flag));
            if (s.TrendLaps > 0)
            {
                DuelRuns(p, s, role, null, false);
                sizes[1] = RunsWidth(p);
            }
            else sizes[1] = -1;
            Place(p, v, "headtohead.ticker", new RectangleF(left, box.Y, right - left, h), true, sepGap * 2, TickerParts, sizes, parts, register);
            register = false;
            if (sizes[1] >= 0)
            {
                float sx = (parts[1].X > parts[0].X ? parts[1].X : parts[0].X) - sepGap;
                p.Line(sx, box.Y + 6 * d, sx, box.Bottom - 6 * d, p.P.LineStrong);
                DrawRuns(p, new RectangleF(parts[1].X, box.Y, right - parts[1].X, h));
            }
            float x = Tag(p, role, parts[0].X, cy) + 8 * d;
            p.Text(num, small, p.P.Muted, new RectangleF(x, box.Y, numW + 2, h), HAlign.Left, VAlign.Center, false);
            x += numW + 5 * d;
            if (who.Length > 0)
            {
                p.Text(who, small, p.P.Heading, new RectangleF(x, box.Y, whoW, h), HAlign.Left, VAlign.Center, false);
                x += whoW;
            }
            x += 3 * d;
            p.Text(gap, gapFont, c, new RectangleF(x, box.Y, gapW + 2, h), HAlign.Left, VAlign.Center, false);
            x += gapW + 4 * d;
            p.Text(word, label, p.P.Muted, new RectangleF(x, box.Y + 1 * d, wordW + 2, h), HAlign.Left, VAlign.Center, false);
            x += wordW + 6 * d;
            if (flag is not null) Chip(p, flag, x, cy);
            y += h + between;
        }
        if (!any)
        {
            var box = new RectangleF(0, 0, p.Bounds.Width, h);
            p.Panel(box);
            p.Text(Nobody(v), p.Small, p.P.Faint, box.Inflated(-pad, 0), HAlign.Left, VAlign.Center);
        }
    }

    private float FootLineH(HudPainter p) => MathF.Ceiling(p.LineHeight(p.Small) + 3 * p.Density);

    private void FootLine(HudPainter p, RectangleF line, DuelRole role)
    {
        p.Fill(new RectangleF(line.X, line.Y + 2 * p.Density, 2 * p.Density, line.Height - 4 * p.Density), RoleColor(p, role));
        DrawRuns(p, new RectangleF(line.X + 8 * p.Density, line.Y, line.Width - 8 * p.Density, line.Height));
    }

    private void DrawCorners(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        float width = 320 * d;
        var gapFont = p.Font(18f, true);
        float headH = MathF.Ceiling(p.LineHeight(gapFont) + 6 * d);
        float labelsH = MathF.Ceiling(p.LineHeight(p.Tiny) + 3 * d);
        float footH = FootLineH(p);
        float Block(float chart) => headH + chart + labelsH + 4 * d + footH * 2 + 10 * d;
        float twoChart = 64 * d, oneChart = 86 * d;
        p.NeedWidth(width + 16 * d);
        p.NeedBelow(p.HeaderBody(), Block(twoChart) * 2);
        int shown = ShownCount;
        if (shown == 0) { DrawEmpty(p, v, "Corners"); return; }
        float chartH = shown == 2 ? twoChart : oneChart;
        var area = p.Header("Corners", "Last lap, corner by corner", null, Block(chartH) * shown - 8 * d);
        float y = area.Y;
        double? lapsLeft = LapsLeft(v);
        Span<float> sizes = stackalloc float[] { headH, chartH, labelsH + 4 * d, footH * 2 + 2 * d };
        Span<RectangleF> parts = stackalloc RectangleF[4];
        bool register = true;
        foreach (var role in Roles)
        {
            if (!Shown(role)) continue;
            var s = Of(role);
            var c = RoleColor(p, role);
            Place(p, v, "headtohead.corners", new RectangleF(area.X, y, area.Width, Block(chartH) - 8 * d), false, 0, CornersParts, sizes, parts, register);
            register = false;
            float headY = parts[0].Y;
            float cy = headY + headH / 2;
            float tx = Tag(p, role, area.X, cy) + 6 * d;
            string gap = PooledText.Number(role == DuelRole.Ahead ? "+" : "−", Math.Abs(s.Gap), "0.00", Inv, " " + Units.S);
            float gw = p.Measure(gap, gapFont) + 2;
            Run(Number(f, s.Car), p.Bold, p.P.Muted);
            Run(RaceState.Name(f, s.Car), p.Bold, p.P.Heading);
            DrawRuns(p, new RectangleF(tx, headY, area.Right - tx - gw - 6 * d, headH));
            p.Text(gap, gapFont, c, new RectangleF(area.Right - gw, headY, gw, headH), HAlign.Right, VAlign.Center, false);
            PieceChart(p, v, s, new RectangleF(area.X, parts[1].Y, area.Width, chartH));
            TurnLabels(p, v, new RectangleF(area.X, parts[2].Y, area.Width, labelsH));
            float footY = parts[3].Y + 2 * d;
            p.Line(area.X, MathF.Round(parts[3].Y) + 0.5f, area.Right, MathF.Round(parts[3].Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 140), 1);
            if (s.HasLastPieces)
            {
                var (best, bv, worst, wv) = Swings(s);
                if (bv < -Even)
                {
                    string zone = Zone(p, v, best, best + 2, p.SmallBold, ZoneRoom(p));
                    Run(zone.StartsWith("after ", StringComparison.Ordinal) ? "You gain most" : "You gain most in", p.Small, p.P.Muted);
                    Run(zone, p.SmallBold, p.P.Heading);
                    Run(PooledText.Number("", -bv, "0.00", Inv, " " + Units.S), p.SmallBold, p.P.GoodText);
                }
                if (wv > Even)
                {
                    if (bv < -Even) Run("·", p.Small, p.P.Faint);
                    string zone = Zone(p, v, worst, worst + 2, p.SmallBold, ZoneRoom(p));
                    Run(bv < -Even ? zone.StartsWith("after ", StringComparison.Ordinal) ? "lose most" : "lose most in" : zone.StartsWith("after ", StringComparison.Ordinal) ? "You lose most" : "You lose most in", p.Small, p.P.Muted);
                    Run(zone, p.SmallBold, p.P.Heading);
                    Run(PooledText.Number("", wv, "0.00", Inv, " " + Units.S), p.SmallBold, p.P.DangerText);
                }
                if (bv >= -Even && wv <= Even) Run("Even through every corner", p.Small, p.P.Muted);
                DrawRuns(p, new RectangleF(area.X, footY, area.Width, footH));
            }
            else
            {
                Run("Gained and lost corners after one full lap", p.Small, p.P.Faint);
                DrawRuns(p, new RectangleF(area.X, footY, area.Width, footH));
            }
            DuelRuns(p, s, role, lapsLeft, true);
            DrawRuns(p, new RectangleF(area.X, footY + footH, area.Width, footH));
            y += Block(chartH);
        }
    }

    private void PieceChart(HudPainter p, HudView v, DuelSnapshot s, RectangleF r)
    {
        float d = p.Density, radius = p.CornerRadius(4);
        p.Fill(r, p.Solid(p.Sunken(0.2), 140), radius);
        var starts = _starts;
        for (int i = 1; i < starts.Count; i++)
        {
            float x = r.X + (float)starts[i] * r.Width;
            p.Line(x, r.Y + 1, x, r.Bottom - 1, HudPalette.Alpha(p.P.LineStrong, 120));
        }
        float mid = r.Y + r.Height / 2;
        p.Line(r.X + 1, mid, r.Right - 1, mid, HudPalette.Alpha(p.P.Muted, 70));
        float bw = r.Width / DuelLog.Pieces, half = r.Height / 2 - 5 * d;
        for (int i = 0; i < DuelLog.Pieces; i++)
        {
            var c = s.Piece[i];
            if (c.State == DuelState.None) continue;
            float h = Math.Max(1, (float)Math.Min(1, Math.Abs(c.Value) / PieceScale) * half);
            var color = Math.Abs(c.Value) < PieceEven ? p.P.Faint : c.Value < 0 ? (p.Terminal ? p.P.GoodText : p.P.Good) : p.Terminal ? p.P.DangerText : p.P.Danger;
            bool ghost = c.State == DuelState.Ghost;
            if (ghost) color = HudPalette.Alpha(color, p.Terminal ? 215 : 72);
            var bar = new RectangleF(r.X + i * bw + 1.5f * d, c.Value < 0 ? mid - h : mid + 1, Math.Max(1, bw - 3 * d), h);
            if (!ghost && h > 3 * d && Math.Abs(c.Value) >= PieceEven)
            {
                p.Glow(bar, color, 2);
                p.Fill(bar, p.Terminal ? color : HudPalette.Mix(color, p.PanelColor, 0.4), 2);
                float tip = bar.Height * 0.6f;
                p.Fill(c.Value < 0 ? new RectangleF(bar.X, bar.Y, bar.Width, tip) : new RectangleF(bar.X, bar.Bottom - tip, bar.Width, tip), color, 2);
            }
            else p.Fill(bar, color, 1);
        }
        float cur = r.X + s.CurrentPiece * bw;
        p.Outline(new RectangleF(cur + 0.75f, r.Y + 0.75f, bw - 1.5f, r.Height - 1.5f), p.P.Heading, 1.5f, 2);
        float lh = p.LineHeight(p.Tiny);
        Tag(p, p.LabelText("You gain"), p.P.GoodText, r.X + 5 * d, r.Y + 2 * d, lh);
        Tag(p, p.LabelText("You lose"), p.P.DangerText, r.X + 5 * d, r.Bottom - 2 * d - lh, lh);
    }

    private static void Tag(HudPainter p, string text, Color color, float x, float y, float lh)
    {
        float w = p.Measure(text, p.Tiny) + 6 * p.Density;
        var box = new RectangleF(x - 3 * p.Density, y, w, lh);
        p.Fill(box, p.Solid(p.PanelColor, 235));
        p.Text(text, p.Tiny, color, new RectangleF(x, y, w, lh), HAlign.Left, VAlign.Center, false);
    }

    private void TurnLabels(HudPainter p, HudView v, RectangleF r)
    {
        var turns = v.Race.Turns.All;
        float right = float.NegativeInfinity;
        if (turns.Count == 0)
        {
            var starts = _starts;
            for (int i = 0; i < starts.Count; i++)
            {
                double end = i + 1 < starts.Count ? starts[i + 1] : 1;
                float cx = r.X + (float)((starts[i] + end) / 2) * r.Width;
                string label = PooledText.Number("S", i + 1);
                float w = p.Measure(label, p.Tiny) + 2;
                p.Text(label, p.Tiny, p.P.Faint, new RectangleF(cx - w / 2, r.Y, w, r.Height), HAlign.Center, VAlign.Center, false);
            }
            return;
        }
        for (int i = 0; i < turns.Count; i++)
        {
            var (pct, name) = turns[i];
            float w = p.Measure(name, p.Tiny) + 2;
            float x = Math.Clamp(r.X + (float)pct * r.Width - w / 2, r.X, r.Right - w);
            if (x < right + 3 * p.Density) continue;
            p.Text(name, p.Tiny, p.P.Faint, new RectangleF(x, r.Y, w, r.Height), HAlign.Center, VAlign.Center, false);
            right = x + w;
        }
    }

    private TrackMap? _builtFor;
    private RectangleF _builtIn;
    private float _builtDensity;
    private readonly PointF[] _centre = new PointF[MapSamples + 1], _normal = new PointF[MapSamples + 1];
    private readonly PointF[][] _laneOut = Lanes(), _laneIn = Lanes(), _laneMid = Lanes();
    private readonly PointF[] _edgeOut = new PointF[MapSamples + 1], _edgeIn = new PointF[MapSamples + 1], _edgeOutWide = new PointF[MapSamples + 1], _edgeInWide = new PointF[MapSamples + 1];
    private float _outside = 1;
    private PointF _middle;

    private static PointF[][] Lanes()
    {
        var lanes = new PointF[DuelLog.Pieces][];
        for (int i = 0; i < lanes.Length; i++) lanes[i] = new PointF[SamplesPerPiece + 1];
        return lanes;
    }

    private void BuildMap(HudPainter p, TrackMap map, RectangleF room)
    {
        if (ReferenceEquals(map, _builtFor) && room == _builtIn && p.Density == _builtDensity) return;
        _builtFor = map;
        _builtIn = room;
        _builtDensity = p.Density;
        float d = p.Density;
        var extent = map.Bounds;
        float margin = 22 * d;
        float scale = MapView.FitScale(extent, new SizeF(Math.Max(10, room.Width - margin * 2), Math.Max(10, room.Height - margin * 2)), false);
        var view = new MapView(new PointF(room.X + room.Width / 2, room.Y + room.Height / 2), new PointF(extent.X + extent.Width / 2, extent.Y + extent.Height / 2), scale, 0);
        _middle = view.Screen;
        for (int i = 0; i <= MapSamples; i++) _centre[i] = view.ToScreen(map.At(i / (double)MapSamples));
        double area = 0;
        for (int i = 0; i < MapSamples; i++) area += _centre[i].X * _centre[i + 1].Y - _centre[i + 1].X * _centre[i].Y;
        _outside = area > 0 ? -1 : 1;
        for (int i = 0; i <= MapSamples; i++)
        {
            var a = _centre[Math.Max(0, i - 1)];
            var b = _centre[Math.Min(MapSamples, i + 1)];
            if (i == 0) a = _centre[MapSamples - 1];
            if (i == MapSamples) b = _centre[1];
            float dx = b.X - a.X, dy = b.Y - a.Y, len = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
            _normal[i] = new PointF(-dy / len * _outside, dx / len * _outside);
        }
        PointF Off(int i, float by) => new(_centre[i].X + _normal[i].X * by, _centre[i].Y + _normal[i].Y * by);
        for (int piece = 0; piece < DuelLog.Pieces; piece++)
            for (int j = 0; j <= SamplesPerPiece; j++)
            {
                int i = piece * SamplesPerPiece + j;
                _laneMid[piece][j] = _centre[i];
                _laneOut[piece][j] = Off(i, 3.6f * d);
                _laneIn[piece][j] = Off(i, -3.6f * d);
            }
        for (int i = 0; i <= MapSamples; i++)
        {
            _edgeOut[i] = Off(i, 6.2f * d);
            _edgeIn[i] = Off(i, -6.2f * d);
            _edgeOutWide[i] = Off(i, 8.2f * d);
            _edgeInWide[i] = Off(i, -8.2f * d);
        }
    }

    private PointF MapPoint(double pct, out PointF normal)
    {
        double x = (pct - Math.Floor(pct)) * MapSamples;
        int i = Math.Clamp((int)x, 0, MapSamples - 1);
        float u = (float)(x - i);
        var a = _centre[i];
        var b = _centre[i + 1];
        normal = _normal[i];
        return new PointF(a.X + (b.X - a.X) * u, a.Y + (b.Y - a.Y) * u);
    }

    private void DrawMap(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        float width = 380 * d, mapH = 150 * d;
        var gapFont = p.Font(20f, true);
        float sideRowH = MathF.Ceiling(Math.Max(p.LineHeight(gapFont), TagHeight(p)) + 8 * d);
        float footH = FootLineH(p);
        float Body(int rivals) => mapH + 6 * d + footH * rivals + 4 * d;
        p.NeedWidth(width + 16 * d);
        p.NeedBelow(p.HeaderBody(), Body(2));
        int shown = ShownCount;
        if (shown == 0) { DrawEmpty(p, v, "Track"); return; }
        var area = p.Header("Track", "Where you are quicker", null, Body(shown));
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "headtohead.map", new RectangleF(area.X, area.Y, area.Width, Body(shown)), false, 0, MapParts, stackalloc float[] { mapH + 6 * d, footH * shown + 4 * d }, parts);
        Span<RectangleF> halves = stackalloc RectangleF[2];
        float mapW = MathF.Round(area.Width * 0.5f);
        p.Arrange(v, "headtohead.map.body", new RectangleF(area.X, parts[0].Y, area.Width, mapH), true, 8 * d, MapBodyParts, stackalloc float[] { mapW, 0 }, halves);
        bool two = shown == 2;
        var side = halves[1];
        float y = side.Y + Math.Max(0, (side.Height - sideRowH * shown - p.LineHeight(p.Small) - 6 * d) / 2);
        foreach (var role in Roles)
        {
            if (!Shown(role)) continue;
            var s = Of(role);
            var c = RoleColor(p, role);
            float x = Tag(p, role, side.X, y + sideRowH / 2) + 6 * d;
            string gap = PooledText.Number("", Math.Abs(s.Gap), "0.00", Inv);
            float gw = p.Measure(gap, gapFont) + 2, uw = p.Measure(Units.S, p.SmallBold) + 2;
            p.Text(Units.S, p.SmallBold, p.P.Muted, new RectangleF(side.Right - uw, y, uw, sideRowH), HAlign.Right, VAlign.Center, false);
            p.Text(gap, gapFont, c, new RectangleF(side.Right - uw - 2 * d - gw, y, gw, sideRowH), HAlign.Right, VAlign.Center, false);
            Run(Number(f, s.Car), p.SmallBold, p.P.Muted);
            Run(Initialed(f, s.Car), p.SmallBold, p.P.Heading);
            DrawRuns(p, new RectangleF(x, y, Math.Max(0, side.Right - uw - gw - 8 * d - x), sideRowH));
            y += sideRowH;
        }
        {
            float lh = p.LineHeight(p.Small), x = side.X, ly = y + 4 * d, mark = 12 * d;
            p.Fill(new RectangleF(x, ly + lh / 2 - 1.5f * d, mark, 3 * d), p.P.Good, 1);
            x += mark + 4 * d;
            float w1 = p.Measure("you quicker", p.Small) + 2;
            p.Text("you quicker", p.Small, p.P.Muted, new RectangleF(x, ly, w1, lh), HAlign.Left, VAlign.Center, false);
            x += w1 + 10 * d;
            if (x + mark + 4 * d + p.Measure("they're quicker", p.Small) <= side.Right + 1)
            {
                p.Fill(new RectangleF(x, ly + lh / 2 - 1.5f * d, mark, 3 * d), p.P.Danger, 1);
                x += mark + 4 * d;
                p.Text("they're quicker", p.Small, p.P.Muted, new RectangleF(x, ly, side.Right - x, lh), HAlign.Left, VAlign.Center, false);
            }
        }
        var room = halves[0];
        var map = _maps.Get(p, f);
        if (map is null)
        {
            p.Fill(room, p.Solid(p.Sunken(0.35), 200), p.CornerRadius(4));
            p.Text(_maps.Loading ? "Loading the map" : "No map for this track", p.Body, p.P.Muted, room, HAlign.Center, VAlign.Center);
        }
        else
        {
            BuildMap(p, map, room);
            var g = p.G;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var trackColor = p.P.MapTrack ?? HudPalette.Mix(p.P.Surface, p.P.Text, 0.2);
            var basePen = p.Pen(trackColor, (two ? 15 : 11) * d);
            g.DrawLines(basePen, _centre);
            if (two)
            {
                g.DrawLines(p.Pen(HudPalette.Alpha(p.P.Attack, 150), 1), _edgeOutWide);
                g.DrawLines(p.Pen(HudPalette.Alpha(p.P.Defend, 150), 1), _edgeInWide);
            }
            else
            {
                var edge = HudPalette.Alpha(RoleColor(p, _showAhead ? DuelRole.Ahead : DuelRole.Behind), 150);
                g.DrawLines(p.Pen(edge, 1), _edgeOut);
                g.DrawLines(p.Pen(edge, 1), _edgeIn);
            }
            foreach (var role in Roles)
            {
                if (!Shown(role)) continue;
                var s = Of(role);
                var lanes = !two ? _laneMid : role == DuelRole.Ahead ? _laneOut : _laneIn;
                float w = (two ? 3.4f : 6) * d;
                for (int i = 0; i < DuelLog.Pieces; i++)
                {
                    var c = s.Piece[i];
                    if (c.State == DuelState.None) continue;
                    var color = Math.Abs(c.Value) < PieceEven ? p.P.Faint : c.Value < 0 ? (p.Terminal ? p.P.GoodText : p.P.Good) : p.Terminal ? p.P.DangerText : p.P.Danger;
                    if (c.State == DuelState.Ghost) color = HudPalette.Alpha(color, p.Terminal ? 215 : 80);
                    g.DrawLines(p.FlatPen(color, w), lanes[i]);
                }
            }
            var starts = _starts;
            for (int i = 0; i < starts.Count; i++)
            {
                var at = MapPoint(starts[i], out var nrm);
                float reach = (two ? 10 : 8) * d;
                p.Line(at.X - nrm.X * reach, at.Y - nrm.Y * reach, at.X + nrm.X * reach, at.Y + nrm.Y * reach, i == 0 ? p.P.Heading : p.P.AccentText, i == 0 ? 2 * d : 1.5f * d);
            }
            foreach (var role in Roles)
            {
                if (!Shown(role)) continue;
                int car = Of(role).Car;
                if ((uint)car >= TelemetryFrame.MaxCars || f.CarLapDistPct[car] < 0) continue;
                var at = MapPoint(f.CarLapDistPct[car], out _);
                if (p.P.Dark) p.Dot(at.X, at.Y, 10 * d, HudPalette.Alpha(RoleColor(p, role), 50));
                p.Dot(at.X, at.Y, 7 * d, p.P.Bg);
                p.Dot(at.X, at.Y, 5.5f * d, RoleColor(p, role));
            }
            if (f.PlayerCarIdx is var me && (uint)me < TelemetryFrame.MaxCars && f.CarLapDistPct[me] >= 0)
            {
                var at = MapPoint(f.CarLapDistPct[me], out _);
                if (p.P.Dark) p.Dot(at.X, at.Y, 11 * d, HudPalette.Alpha(p.P.Player, 60));
                p.Dot(at.X, at.Y, 7 * d, p.P.Heading);
                p.Dot(at.X, at.Y, 5.5f * d, p.P.Player);
            }
            g.SmoothingMode = old;
        }
        y = parts[1].Y + 4 * d;
        foreach (var role in Roles)
        {
            if (!Shown(role)) continue;
            var s = Of(role);
            var c = RoleColor(p, role);
            if (!s.HasLastPieces)
            {
                Run(Number(f, s.Car), p.SmallBold, c);
                Run("needs one full lap", p.Small, p.P.Faint);
                FootLine(p, new RectangleF(area.X, y, area.Width, footH), role);
                y += footH;
                continue;
            }
            var (best, bv, worst, wv) = Swings(s);
            bool ahead = role == DuelRole.Ahead;
            int from = ahead ? best : worst;
            double by = ahead ? -bv : wv;
            if (by <= Even)
            {
                Run(Number(f, s.Car), p.SmallBold, c);
                Run(ahead ? "you're not quicker anywhere" : "they're not quicker anywhere", p.Small, p.P.Muted);
            }
            else
            {
                Run(ahead ? "Your best chance: into" : "Cover into", p.Small, p.P.Muted);
                Run(NextTurn(v, from + 2), p.SmallBold, p.P.Heading);
                Run(ahead ? ", where you gain" : ", where they gain", p.Small, p.P.Muted, false);
                Run(PooledText.Number("", by, "0.00", Inv, " " + Units.S), p.SmallBold, ahead ? p.P.GoodText : p.P.DangerText);
            }
            FootLine(p, new RectangleF(area.X, y, area.Width, footH), role);
            y += footH;
        }
    }

    private void DrawBattle(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        float width = 380 * d, gaugeH = 78 * d;
        float lineH = MathF.Ceiling(Math.Max(TagHeight(p) + 6 * d, FootLineH(p)));
        p.NeedWidth(width + 16 * d);
        p.NeedBelow(p.HeaderBody(), gaugeH + 6 * d + lineH * 2);
        float rivalsH = lineH * Math.Max(1, ShownCount) + 2 * d;
        var area = p.Header("Battle", WithinText(v), null, gaugeH + 6 * d + rivalsH);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "headtohead.battle", new RectangleF(area.X, area.Y, area.Width, gaugeH + 6 * d + rivalsH), false, 0, BattleParts, stackalloc float[] { gaugeH + 6 * d, rivalsH }, parts);
        float top = parts[0].Y;
        double within = v.Options.Number("within");
        double span = Math.Max(Math.Ceiling(within * 1.5), 2);
        double step = span <= 4 ? 1 : span <= 8 ? 2 : 5;
        float cx = area.X + area.Width / 2, half = area.Width / 2 - 22 * d;
        float X(double s) => cx + (float)(s / span) * half;
        float lineY = top + 46 * d, zoneH = 24 * d;
        float zone = X(Math.Min(InRange, span)) - cx;
        var label = p.Label;
        float lh = p.LineHeight(label);
        if (v.Options.Bool("zones"))
        {
            p.Gradient(new RectangleF(cx, lineY - zoneH / 2, zone, zoneH), HudPalette.Alpha(p.P.Attack, 0), HudPalette.Alpha(p.P.Attack, 90));
            p.Gradient(new RectangleF(cx - zone, lineY - zoneH / 2, zone, zoneH), HudPalette.Alpha(p.P.Defend, 90), HudPalette.Alpha(p.P.Defend, 0));
            p.Text(p.LabelText("Attack zone"), label, p.P.Attack, new RectangleF(cx + 30 * d, top, area.Right - 8 * d - cx - 30 * d, lh), HAlign.Right, VAlign.Center, false);
            p.Text(p.LabelText("Defend zone"), label, p.P.Defend, new RectangleF(area.X + 8 * d, top, cx - 30 * d - area.X - 8 * d, lh), HAlign.Left, VAlign.Center, false);
        }
        p.Line(area.X + 8 * d, lineY, area.Right - 8 * d, lineY, HudPalette.Alpha(p.P.Muted, 90));
        var tiny = p.Tiny;
        float th = p.LineHeight(tiny);
        for (double t = -span; t <= span + 1e-6; t += step)
        {
            float x = X(t);
            p.Line(x, lineY + zoneH / 2 + 1 * d, x, lineY + zoneH / 2 + 5 * d, HudPalette.Alpha(p.P.Muted, 130));
            if (Math.Abs(t) < 1e-6) continue;
            string text = PooledText.Number(t > 0 ? "+" : "−", Math.Abs(t), "0", Inv, " " + Units.S);
            p.Text(text, tiny, p.P.Faint, new RectangleF(x - 20 * d, lineY + zoneH / 2 + 5 * d, 40 * d, th), HAlign.Center, VAlign.Center, false);
        }
        foreach (var role in Roles)
        {
            var s = Of(role);
            if (s.Car < 0 || !s.HasGap) continue;
            bool on = Shown(role), ahead = role == DuelRole.Ahead;
            double gap = Math.Abs(s.Gap);
            float x = X((ahead ? 1 : -1) * Math.Min(gap, span));
            var color = on ? RoleColor(p, role) : HudPalette.Alpha(p.P.Faint, 150);
            if (on && gap < InRange && p.P.Dark) p.Dot(x, lineY, 12 * d, HudPalette.Alpha(color, 55));
            p.Dot(x, lineY, 8 * d, p.P.Bg);
            p.Dot(x, lineY, 6.5f * d, color);
            if (gap > span) Pointer(p, ahead ? x + 16 * d : x - 16 * d, lineY, 7 * d, !ahead, color);
            string num = Number(f, s.Car);
            float nw = p.Measure(num, p.SmallBold) + 2;
            p.Text(num, p.SmallBold, color, new RectangleF(Math.Clamp(x - nw / 2, area.X, area.Right - nw), lineY - 9 * d - p.LineHeight(p.SmallBold), nw, p.LineHeight(p.SmallBold)), HAlign.Center, VAlign.Center, false);
        }
        if (p.P.Dark) p.Dot(cx, lineY, 12 * d, HudPalette.Alpha(p.P.Player, 60));
        p.Dot(cx, lineY, 8.5f * d, p.P.Heading);
        p.Dot(cx, lineY, 7 * d, p.P.Player);
        string you = p.LabelText("You");
        p.Text(you, label, p.P.AccentText, new RectangleF(cx - 20 * d, lineY + zoneH / 2 + 5 * d, 40 * d, th), HAlign.Center, VAlign.Center, false);
        float y = parts[1].Y + 2 * d;
        if (ShownCount == 0)
        {
            p.Text(Nobody(v), p.Small, p.P.Faint, new RectangleF(area.X, y, area.Width, lineH), HAlign.Center, VAlign.Center);
            return;
        }
        p.Line(area.X - 2 * d, MathF.Round(parts[1].Y) + 0.5f, area.Right + 2 * d, MathF.Round(parts[1].Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        double? lapsLeft = LapsLeft(v);
        foreach (var role in Roles)
        {
            if (!Shown(role)) continue;
            var s = Of(role);
            float tx = Tag(p, role, area.X, y + lineH / 2) + 6 * d;
            Run(Number(f, s.Car), p.SmallBold, p.P.Heading);
            DuelRuns(p, s, role, lapsLeft, true);
            DrawRuns(p, new RectangleF(tx, y, area.Right - tx, lineH));
            y += lineH;
        }
    }

    internal static double TrendTick(double maxGap)
    {
        double want = maxGap * 0.8;
        foreach (double step in TrendSteps) if (step >= want * 0.6 && step <= want) return step;
        double best = TrendSteps[0];
        foreach (double step in TrendSteps) if (step <= want) best = step;
        return best;
    }

    private static readonly double[] TrendSteps = { 0.2, 0.5, 1, 2, 5 };

    private readonly PointF[][] _history = Enumerable.Range(0, DuelSnapshot.HistoryLaps + 2).Select(n => new PointF[n]).ToArray();

    private void DrawTrend(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        float width = 320 * d, chartH = 130 * d, labelsH = MathF.Ceiling(p.LineHeight(p.Tiny) + 3 * d);
        float footH = MathF.Ceiling(Math.Max(TagHeight(p) + 6 * d, FootLineH(p)));
        p.NeedWidth(width + 16 * d);
        p.NeedBelow(p.HeaderBody(), chartH + labelsH + 6 * d + footH * 2 + 2 * d);
        int lap = f.Lap ?? (f.LapCompleted ?? 0) + 1;
        var togo = v.Race.LapsToGoEstimate(f);
        int left = togo is { } t ? Math.Max(0, (int)Math.Floor(t.Laps + 1e-6)) : -1;
        string right = left >= 0
            ? PooledText.Concat(PooledText.Number("Lap ", lap), " · ", togo!.Value.Forecast ? RaceFormat.About(PooledText.Number("", left, " to go")) : PooledText.Number("", left, " to go"))
            : PooledText.Number("Lap ", lap);
        int lines = ShownCount;
        float chartPartH = chartH + labelsH + 6 * d, footPartH = footH * Math.Max(1, lines) + 2 * d;
        var area = p.Header("Gap trend", right, null, chartPartH + footPartH);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "headtohead.trend", new RectangleF(area.X, area.Y, area.Width, chartPartH + footPartH), false, 0, TrendParts, stackalloc float[] { chartPartH, footPartH }, parts);
        double within = v.Options.Number("within");
        double maxX = 0, maxGap = within * 1.2;
        foreach (var role in Roles)
        {
            var s = Of(role);
            if (!Shown(role)) continue;
            for (int i = 0; i < s.HistoryCount; i++)
            {
                maxX = Math.Max(maxX, s.HistoryX[i]);
                maxGap = Math.Max(maxGap, Math.Min(8, Math.Abs(s.HistoryGap[i]) * 1.1));
            }
        }
        double tick = TrendTick(maxGap);
        string tickText = PooledText.Number("", tick, tick < 1 ? "0.0" : "0", Inv, " " + Units.S);
        float axis = MathF.Ceiling(Math.Max(p.Measure("YOU", p.Tiny), p.Measure(PooledText.Concat("+", tickText), p.Tiny)) + 8 * d);
        var chart = new RectangleF(area.X + axis, parts[0].Y, area.Width - axis, chartH);
        double l0 = Math.Max(0, Math.Floor(maxX) - 6), l1 = l0 + 9;
        float X(double x) => chart.X + 4 * d + (float)((x - l0) / (l1 - l0)) * (chart.Width - 8 * d);
        float mid = chart.Y + chart.Height / 2, halfH = chart.Height / 2 - 12 * d;
        float Y(double g) => mid - (float)(Math.Clamp(g, -maxGap, maxGap) / maxGap) * halfH;
        p.Fill(chart, p.Solid(p.Sunken(0.2), 140), p.CornerRadius(4));
        p.Fill(RectangleF.FromLTRB(chart.X, mid - 6 * d, chart.Right, mid + 6 * d), HudPalette.Alpha(p.P.Player, 46));
        p.Line(chart.X + 1, mid, chart.Right - 1, mid, HudPalette.Alpha(p.P.Player, 200), 1.5f);
        float lh = p.LineHeight(p.Tiny);
        p.Text(p.LabelText("You"), p.Tiny, p.P.AccentText, new RectangleF(area.X, mid - lh / 2, axis - 4 * d, lh), HAlign.Right, VAlign.Center, false);
        foreach (double g in stackalloc double[] { tick, -tick })
        {
            float gy = Y(g);
            p.Line(chart.X + 1, gy, chart.Right - 1, gy, HudPalette.Alpha(p.P.LineStrong, 90), 1);
            p.Text(PooledText.Concat(g > 0 ? "+" : "−", tickText), p.Tiny, p.P.Muted, new RectangleF(area.X, gy - lh / 2, axis - 4 * d, lh), HAlign.Right, VAlign.Center, false);
        }
        float nowX = X(maxX);
        p.Line(nowX, chart.Y + 3 * d, nowX, chart.Bottom - 3 * d, HudPalette.Alpha(p.P.Muted, 90), 1);
        float nowW = p.Measure("now", p.Tiny) + 2;
        float lastRight = float.NegativeInfinity;
        p.Text("now", p.Tiny, p.P.Text, new RectangleF(nowX - nowW / 2, chart.Bottom + 2 * d, nowW, lh), HAlign.Center, VAlign.Center, false);
        for (double l = l0; l <= l1; l++)
        {
            string label = PooledText.Number("L", (long)l + 1);
            float w = p.Measure(label, p.Tiny) + 2, x = Math.Clamp(X(l) - w / 2, chart.X, chart.Right - w);
            if (x < lastRight + 2 * d || x + w > nowX - nowW / 2 - 3 * d && x < nowX + nowW / 2 + 3 * d) continue;
            p.Text(label, p.Tiny, p.P.Faint, new RectangleF(x, chart.Bottom + 2 * d, w, lh), HAlign.Center, VAlign.Center, false);
            lastRight = x + w;
        }
        var g2 = p.G;
        var mode = g2.SmoothingMode;
        g2.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var role in Roles)
        {
            var s = Of(role);
            if (!Shown(role) || s.HistoryCount == 0) continue;
            int sign = role == DuelRole.Ahead ? 1 : -1;
            int start = 0;
            while (start < s.HistoryCount && s.HistoryX[start] < l0) start++;
            int count = s.HistoryCount - start;
            if (count <= 0) continue;
            var pts = _history[count];
            for (int i = 0; i < count; i++) pts[i] = new PointF(X(s.HistoryX[start + i]), Y(sign * Math.Abs(s.HistoryGap[start + i])));
            var c = RoleColor(p, role);
            if (count > 1)
            {
                if (p.P.Dark) g2.DrawLines(p.Pen(HudPalette.Alpha(c, 50), 5 * d), pts);
                g2.DrawLines(p.Pen(c, 2.2f * d), pts);
            }
            var last = pts[count - 1];
            if (s.TrendLaps > 0)
            {
                double lastX = s.HistoryX[s.HistoryCount - 1], gap = Math.Abs(s.HistoryGap[s.HistoryCount - 1]);
                double ahead = Math.Max(0, l1 - lastX);
                var end = new PointF(X(l1), Y(sign * Math.Max(0, gap - s.Closing(role) * ahead)));
                Dashed(p, last, end, HudPalette.Alpha(c, 160), 1.5f * d, 4 * d);
            }
            p.Dot(last.X, last.Y, 4.5f * d, c);
        }
        g2.SmoothingMode = mode;
        foreach (var role in Roles)
        {
            var s = Of(role);
            if (!Shown(role) || s.HistoryCount == 0) continue;
            int sign = role == DuelRole.Ahead ? 1 : -1;
            var c = RoleColor(p, role);
            string tag = PooledText.Concat(Number(f, s.Car), " ", PooledText.Number("", Math.Abs(s.Gap), "0.00", Inv, " " + Units.S));
            var font = p.Font(11f, true);
            float tw = p.Measure(tag, font) + 10 * d, tagH = p.LineHeight(font) + 2 * d;
            float px = X(s.HistoryX[s.HistoryCount - 1]), py = Y(sign * Math.Abs(s.HistoryGap[s.HistoryCount - 1]));
            float ty = Math.Clamp(sign > 0 ? py - 8 * d - tagH : py + 8 * d, chart.Y + 2 * d, chart.Bottom - 2 * d - tagH);
            var box = new RectangleF(Math.Max(chart.X + 2 * d, px - 8 * d - tw), ty, tw, tagH);
            p.Pill(box, tag, c, font, HudPalette.On(c));
        }
        float y = parts[1].Y + 2 * d;
        if (lines == 0)
        {
            p.Text(Nobody(v), p.Small, p.P.Faint, new RectangleF(area.X, y, area.Width, footH), HAlign.Center, VAlign.Center);
            return;
        }
        double? lapsLeft = left >= 0 ? left : null;
        foreach (var role in Roles)
        {
            if (!Shown(role)) continue;
            var s = Of(role);
            float tx = Tag(p, role, area.X, y + footH / 2) + 6 * d;
            Run(Number(f, s.Car), p.SmallBold, p.P.Heading);
            DuelRuns(p, s, role, lapsLeft, true);
            DrawRuns(p, new RectangleF(tx, y, area.Right - tx, footH));
            y += footH;
        }
    }

    private static void Dashed(HudPainter p, PointF a, PointF b, Color c, float width, float dash)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y, len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1) return;
        float ux = dx / len, uy = dy / len;
        var pen = p.Pen(c, width);
        for (float t = 0; t < len; t += dash * 2)
        {
            float e = Math.Min(len, t + dash);
            p.G.DrawLine(pen, a.X + ux * t, a.Y + uy * t, a.X + ux * e, a.Y + uy * e);
        }
    }
}
