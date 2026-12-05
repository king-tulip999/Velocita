using System.Drawing;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class SessionWidget : HudWidget
{
    public const string Tall = "tall", StripStyle = "strip", PositionFirst = "position", Grid = "grid";
    private const string LongClock = "8:88:88", LongLaps = "888 / 888", LongPosition = "P88";
    private const float CapRatio = 0.7f;

    private readonly List<(string Id, string Label, string Value)> _cells = new();
    private readonly List<int> _rest = new();
    private readonly List<Color> _tones = new();
    private readonly List<float> _inline = new();
    private string _status = "", _className = "";
    private Color _statusColor, _statusDot;
    private readonly Dictionary<string, string> _eights = new(StringComparer.Ordinal);

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Tall,
            new HudChoice(Tall, "Tall", "The first value big with the second beside it, a progress bar and the rest in a line under it"),
            new HudChoice(StripStyle, "Strip", "One low row for the top or bottom edge of the screen"),
            new HudChoice(PositionFirst, "Position first", "Your position big, with time and laps left beside it"),
            new HudChoice(Grid, "Grid", "The first value big beside a grid of the rest"),
            new HudChoice(RingStyle, "Countdown ring", "The first value inside a ring that empties as the session runs down, the rest beside it"),
            new HudChoice(TrackStyle, "Progress track", "The session as a line from start to flag with a marker at how far through you are"),
            new HudChoice(FlipStyle, "Flip clock", "The first value in big flip-card digits, the rest under it")),
        TitleRow,
        HudOption.Columns("fields", "Shows", "remain,lapsleft,lap,cpos",
            new HudChoice("remain", "Time left"), new HudChoice("lapsleft", "Laps left", "Timed races: estimated from the pace"), new HudChoice("elapsed", "Time elapsed"),
            new HudChoice("lap", "Lap"), new HudChoice("pos", "Position"), new HudChoice("cpos", "Position in class"), new HudChoice("phase", "Phase"), new HudChoice("track", "Track"),
            new HudChoice("temps", "Air / track temperature"), new HudChoice("inc", "Incidents"), new HudChoice("clock", "Time of day"),
            new HudChoice("finish", "Estimated finish (time of day)"),
            new HudChoice("irchange", "iRating gain / loss (est.)", "Races: what you'd gain or lose if the race finished in this order"),
            new HudChoice("offtracks", "Off-tracks", "Every time all four wheels left the track this session, and where the last one was"),
            new HudChoice("consistency", "Consistency", "Half the spread of your last 5 clean laps"),
            new HudChoice("trend", "Track temperature trend", "Change over the last 10 minutes (needs 5 minutes of readings)"),
            new HudChoice("pitwindow", "Pit window", "Laps (and time) until the fuel pit window opens, then until it closes, from the fuel plan"),
            new HudChoice("start", "Race start countdown", "Time until the race session, then the get-in-car countdown, warm-up and pace laps. iRacing gives no time for warm-up or pace laps")),
        HudOption.Bool("progress", "Progress bar", true),
        HudOption.Bool("status", "Session status", true, "Racing, Caution, Red flag, Final lap or Checkered, with a colored dot"),
        HudOption.Choice(ClockFromKey, "Time of day from", "pc", new HudChoice("pc", "This PC"), new HudChoice("sim", "The sim", "The time of day on track in iRacing")),
        HudOption.Choice(ClockHoursKey, "Clock", "overlay", new HudChoice("overlay", "Overlay setting"), new HudChoice("12", "12 hour"), new HudChoice("24", "24 hour")),
    };

    public const string ClockFromKey = "clockFrom", ClockHoursKey = "clockHours";

    private static bool Clock24(HudView v) => v.Options.Choice(ClockHoursKey) switch { "12" => false, "24" => true, _ => v.Settings.Clock24h };

    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        if (f.Status != SimStatus.Connected)
        {
            var a = p.Header("Session");
            p.Text(f.Status == SimStatus.Waiting ? "iRacing is running · no session yet" : "Waiting for iRacing", p.Body, p.P.Muted, a, HAlign.Center, VAlign.Center);
            return;
        }
        var session = f.CurrentSession;
        string title = session?.Name is { Length: > 0 } n ? n : v.Race.SessionLabel;
        string track = f.Session.TrackDisplayName;
        Collect(p, v);
        (_status, _statusColor, _statusDot) = Status(p, f);
        if (!v.Options.Bool("status")) _status = "";
        bool bar = v.Options.Bool("progress");
        double? done = session?.Laps is > 0 and var total && f.LapCompleted is { } lc ? (lc + (f.LapDistPct ?? 0)) / total
            : f.SessionTimeTotal is > 0 && f.SessionTimeRemain is { } rem ? 1 - rem / f.SessionTimeTotal.Value : null;
        switch (v.Options.Choice("style"))
        {
            case StripStyle: DrawStrip(p, v, title, track, bar, done); break;
            case PositionFirst: DrawPosition(p, v, title, track, bar, done); break;
            case Grid: DrawGrid(p, v, title, track, bar, done); break;
            case RingStyle: DrawRing(p, v, title, track, done); break;
            case TrackStyle: DrawTrack(p, v, title, track, done); break;
            case FlipStyle: DrawFlip(p, v, title, track, bar, done); break;
            default: DrawTall(p, v, title, track, bar, done); break;
        }
    }

    private void Collect(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var session = f.CurrentSession;
        int me = f.PlayerCarIdx;
        var cells = _cells;
        cells.Clear();
        _tones.Clear();
        _className = f.Session.Player?.ClassLabel is { Length: > 0 } cls ? cls : "class";
        foreach (var id in v.Options.Columns("fields"))
        {
            switch (id)
            {
                case "remain": cells.Add((id, "Time left", Strips.TimeLeft(v) ?? RaceFormat.Missing)); break;
                case "lapsleft": cells.Add((id, "Laps left", Strips.LapsLeft(v) ?? RaceFormat.Missing)); break;
                case "elapsed": cells.Add((id, "Elapsed", RaceFormat.Clock(f.SessionTime))); break;
                case "lap": cells.Add((id, "Lap", f.Lap is { } l ? (session?.Laps is > 0 and var total ? PooledText.Number("", l, " / ", total) : PooledText.Number("", l)) : RaceFormat.Missing)); break;
                case "pos": cells.Add((id, "Overall", (uint)me < TelemetryFrame.MaxCars && f.CarPosition[me] > 0 ? RaceFormat.Pos(f.CarPosition[me]) : RaceFormat.Missing)); break;
                case "cpos":
                    cells.Add((id, PooledText.Concat("In ", _className),
                        v.Race.StandingOf(me)?.ClassPosition is > 0 and var cp ? RaceFormat.Pos(cp) : RaceFormat.Missing));
                    break;
                case "phase": cells.Add((id, "Phase", RaceControl.SessionPhaseLabel(f.Phase) is { Length: > 0 } ph ? ph : RaceFormat.Missing)); break;
                case "track": cells.Add((id, "Track", f.Session.TrackConfig.Length > 0 ? f.Session.TrackConfig : f.Session.TrackDisplayName)); break;
                case "temps": cells.Add((id, "Air / track", PooledText.Concat(RaceFormat.Temp(f.AirTemp, v.TempUnits), " / ", RaceFormat.Temp(f.TrackTemp, v.TempUnits)))); break;
                case "inc": cells.Add((id, "Incidents", f.Incidents is { } i ? (f.Session.NextIncidentLimit(i) is { } lim ? PooledText.Number("", i, "x / ", lim, "x") : PooledText.Number("", i, "x")) : RaceFormat.Missing)); break;
                case "clock":
                    if (v.Options.Choice(ClockFromKey) == "sim")
                        cells.Add((id, "Sim time", f.SimTimeOfDay is { } sim ? RaceFormat.TimeOfDay(DateTime.Today.AddSeconds(sim % 86400), Clock24(v)) : RaceFormat.Missing));
                    else cells.Add((id, "Time", RaceFormat.TimeOfDay(DateTime.Now, Clock24(v))));
                    break;
                case "start":
                    var (startLabel, startValue) = SessionCountdown.Of(f.SessionKind, f.Phase, f.SessionTimeRemain, SessionCountdown.RaceLater(f.Session, f.SessionNum));
                    cells.Add((id, startLabel, startValue));
                    break;
                case "finish":
                    double? togo = v.Race.Fuel?.LapsToGo ?? (f.SessionKind == SessionKind.Race ? v.Race.LapsToGo(f) : null);
                    double? left = session?.Laps is > 0 ? (togo is { } lt && LapMath.Stats(v.Race.Laps.Laps, 5)?.Average is { } avg ? lt * avg : null) : f.SessionTimeRemain;
                    cells.Add((id, "Finish at", left is { } s ? RaceFormat.TimeOfDay(DateTime.Now.AddSeconds(s), Clock24(v)) : RaceFormat.Missing));
                    break;
                case "irchange":
                    cells.Add((id, "iRating ± est.", v.Race.IRatingChangeOf(me) is { } ir ? RaceFormat.Signed(Math.Round(ir), "0") : RaceFormat.Missing));
                    break;
                case "offtracks":
                    var limits = v.Race.TrackLimits;
                    cells.Add((id, "Off-tracks", limits.Count == 0 ? "0" : limits.Offs[^1].Pct >= 0 ? PooledText.Concat(PooledText.Number("", limits.Count, " · "), v.Race.Turns.Where(limits.Offs[^1].Pct, caps: true)) : PooledText.Number("", limits.Count)));
                    break;
                case "consistency":
                    cells.Add((id, "Consistency", RaceFormat.Spread(LapMath.Stats(v.Race.Laps.Laps, 5) is { Count: >= 3 } cs ? cs.Spread : null)));
                    break;
                case "pitwindow":
                    var (wl, wv) = PitWindow(v);
                    cells.Add((id, wl, wv));
                    break;
                case "trend":
                    cells.Add((id, "Track 10 min", v.Race.Weather.TrackPerWindow is { } tr ? PooledText.Concat(tr < 0 ? "−" : "+", RaceFormat.TempDelta(Math.Abs(tr), v.TempUnits)) : RaceFormat.Missing));
                    break;
            }
            while (_tones.Count < cells.Count) _tones.Add(Tone(p, v, id));
        }
        if (cells.Count >= 2 && Paired(cells[0].Id, cells[1].Id) && cells[0].Value == RaceFormat.Missing && cells[1].Value != RaceFormat.Missing)
        {
            (cells[0], cells[1]) = (cells[1], cells[0]);
            (_tones[0], _tones[1]) = (_tones[1], _tones[0]);
        }
    }

    private static Color Tone(HudPainter p, HudView v, string id) => id switch
    {
        "inc" => IncidentsWidget.StateText(p, IncidentsWidget.StateOf(v), p.P.Heading),
        "pitwindow" => v.Race.Fuel is { Stops: 0 } ? p.P.GoodText : v.Race.Fuel is { Stops: > 0, WindowOpensIn: <= 0 } ? p.P.WarnText : p.P.Heading,
        "irchange" => v.Race.IRatingChangeOf(v.Frame.PlayerCarIdx) is { } ir && Math.Round(ir) != 0 ? ir > 0 ? p.P.GoodText : p.P.DangerText : p.P.Heading,
        _ => p.P.Heading,
    };

    private static (string Text, Color Color, Color Dot) Status(HudPainter p, TelemetryFrame f)
    {
        var flags = f.Flags;
        if (f.Phase == SessionPhase.Checkered || (flags & RaceFlags.Checkered) != 0) return ("Checkered", p.P.Heading, p.P.Heading);
        if ((flags & RaceFlags.Red) != 0) return ("Red flag", p.P.DangerText, p.P.Danger);
        if ((flags & (RaceFlags.Caution | RaceFlags.CautionWaving)) != 0) return ("Caution", p.P.WarnText, p.P.Warn);
        if ((flags & RaceFlags.White) != 0) return ("Final lap", p.P.Heading, p.P.Heading);
        if (f.Phase is SessionPhase.Racing or SessionPhase.Invalid) return ("Racing", p.P.Heading, p.P.Good);
        return (RaceControl.SessionPhaseLabel(f.Phase), p.P.Muted, p.P.Muted);
    }

    internal static string LongestOf(string id, string value) => id switch
    {
        "remain" or "elapsed" => LongClock,
        "lap" when value.Contains('/') => LongLaps,
        "pos" or "cpos" => LongPosition,
        _ => "",
    };

    internal static string Eights(string value)
    {
        Span<char> chars = value.Length <= 64 ? stackalloc char[value.Length] : new char[value.Length];
        bool changed = false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsAsciiDigit(c) && c != '8') { c = '8'; changed = true; }
            chars[i] = c;
        }
        return changed ? new string(chars) : value;
    }

    private string Widest(string value)
    {
        if (_eights.TryGetValue(value, out var known)) return known;
        if (_eights.Count >= 256) _eights.Clear();
        return _eights[value] = Eights(value);
    }

    private float ValueWidth(HudPainter p, string id, string value, Font font)
    {
        float w = p.Measure(Widest(value), font);
        string longest = LongestOf(id, value);
        return longest.Length > 0 ? Math.Max(w, p.Measure(longest, font)) : w;
    }

    private float DisplayWidth(HudPainter p, string id, string value, float px)
    {
        float w = p.DisplaySize(Widest(value), px).Width;
        string longest = LongestOf(id, value);
        return longest.Length > 0 ? Math.Max(w, p.DisplaySize(longest, px).Width) : w;
    }

    private static float LabelWidth(HudPainter p, string label) => p.Measure(p.LabelText(label), p.Label);

    private static float Cap(Font font) => font.Size * CapRatio;

    private static float DisplayCap(HudPainter p, float px) => p.DisplaySize("8", px).Height;

    private static void Ink(HudPainter p, string text, Font font, Color color, float x, float capTop, float width, HAlign align = HAlign.Left, bool ellipsis = true) =>
        p.Text(text, font, color, new RectangleF(x, capTop + Cap(font) - p.Ascent(font), width, p.LineHeight(font)), align, VAlign.Top, ellipsis);

    private static void Label(HudPainter p, string label, float x, float capTop, float width, HAlign align = HAlign.Left) =>
        Ink(p, p.LabelText(label), p.Label, p.LabelColor, x, capTop, width, align);

    private static void Progress(HudPainter p, RectangleF r, double? done)
    {
        p.Region("progress", r);
        p.Bar(r, done ?? 0, p.P.Accent, HudPalette.Alpha(p.P.LineStrong, 90));
    }

    private float PhaseWidth(HudPainter p, string lead) =>
        _status.Length == 0 ? 0 : 8 * p.Density + 6 * p.Density + p.Measure(PhaseText(lead), p.SmallBold);

    private string PhaseText(string lead) => lead.Length > 0 ? PooledText.Concat(lead, " · ", _status) : _status;

    private void Phase(HudPainter p, float x, float centerY, string lead, float width)
    {
        if (_status.Length == 0) return;
        float k = p.Density, r = 4 * k;
        if (p.P.Dark) p.Dot(x + r, centerY, r + 2.5f * k, HudPalette.Alpha(_statusDot, 60));
        p.Dot(x + r, centerY, r, _statusDot);
        float lh = p.LineHeight(p.SmallBold);
        p.Text(PhaseText(lead), p.SmallBold, _statusColor, new RectangleF(x + r * 2 + 6 * k, centerY - lh / 2, Math.Max(0, width - r * 2 - 6 * k), lh), HAlign.Left, VAlign.Center);
    }

    private (string Lead, string Bold, string Tail) Inline(int i)
    {
        var (id, label, value) = _cells[i];
        if (id == "cpos") return ("", value, PooledText.Concat(" in ", _className));
        return (PooledText.Concat(label, " "), value, "");
    }

    private float InlineWidth(HudPainter p, int i)
    {
        var (lead, bold, tail) = Inline(i);
        return p.Measure(lead, p.Small) + p.Measure(bold, p.SmallBold) + p.Measure(tail, p.Small);
    }

    private void DrawInline(HudPainter p, int i, float x, RectangleF row)
    {
        var (lead, bold, tail) = Inline(i);
        float lw = p.Measure(lead, p.Small), bw = p.Measure(bold, p.SmallBold), tw = p.Measure(tail, p.Small);
        p.Text(lead, p.Small, p.LabelColor, new RectangleF(x, row.Y, lw + 1, row.Height), HAlign.Left, VAlign.Center, false);
        p.Text(bold, p.SmallBold, _tones[i], new RectangleF(x + lw, row.Y, bw + 1, row.Height), HAlign.Left, VAlign.Center, false);
        p.Text(tail, p.Small, p.LabelColor, new RectangleF(x + lw + bw, row.Y, tw + 1, row.Height), HAlign.Left, VAlign.Center, false);
        p.Item("fields", _cells[i].Id, new RectangleF(x - 2, row.Y, lw + bw + tw + 4, row.Height));
    }

    private int InlineRows(HudPainter p, float width, bool phaseFirst, float gap)
    {
        _inline.Clear();
        if (phaseFirst && _status.Length > 0) _inline.Add(PhaseWidth(p, ""));
        foreach (int i in _rest) _inline.Add(InlineWidth(p, i));
        if (_inline.Count == 0) return 0;
        int rows = 1;
        float x = 0;
        foreach (float w in _inline)
        {
            if (x > 0 && x + gap + w > width) { rows++; x = 0; }
            x += (x > 0 ? gap : 0) + w;
        }
        return rows;
    }

    private void DrawInlineRows(HudPainter p, RectangleF area, bool phaseFirst, bool phaseLast, float gap, string lead)
    {
        float lh = p.LineHeight(p.SmallBold) + 4 * p.Density;
        float x = area.X, y = area.Y;
        int n = _rest.Count + (_status.Length > 0 && (phaseFirst || phaseLast) ? 1 : 0);
        float spread = 0;
        if (n > 1)
        {
            float total = 0;
            if (_status.Length > 0 && (phaseFirst || phaseLast)) total += PhaseWidth(p, lead);
            foreach (int i in _rest) total += InlineWidth(p, i);
            float room = area.Width - total;
            if (room >= gap * (n - 1)) spread = phaseFirst ? room / (n - 1) : gap;
        }
        float step = spread > 0 ? spread : gap;
        if (phaseFirst && _status.Length > 0)
        {
            float w = PhaseWidth(p, lead);
            Phase(p, x, y + lh / 2, lead, w + 2);
            x += w + step;
        }
        foreach (int i in _rest)
        {
            float w = InlineWidth(p, i);
            if (x > area.X && x + w > area.Right + 0.5f) { x = area.X; y += lh; }
            DrawInline(p, i, x, new RectangleF(x, y, w, lh));
            x += w + step;
        }
        if (phaseLast && _status.Length > 0)
        {
            float w = PhaseWidth(p, lead);
            if (x > area.X && x + w > area.Right + 0.5f) { x = area.X; y += lh; }
            Phase(p, x, y + lh / 2, lead, w + 2);
        }
    }

    private static readonly string[] TallParts = { "hero", "progress", "rows" };
    private static readonly string[] StripParts = { "fields", "title" };
    private static readonly string[] StripStackParts = { "body", "progress" };
    private static readonly string[] GridParts = { "hero", "fields" };
    private static readonly string[] PositionRightParts = { "main", "progress", "more" };
    private static readonly string[] PositionParts = { "position", "details" };

    internal static bool Paired(string hero, string side) => hero is "remain" && side is "lapsleft" || hero is "lapsleft" && side is "remain";

    private void DrawTall(HudPainter p, HudView v, string title, string track, bool bar, double? done)
    {
        const float HeroPx = 46, SidePx = 28;
        float d = p.Density, gap = 10 * d, barH = 5 * d, pairGap = 16 * d, inlineGap = 18 * d;
        var cells = _cells;
        bool pair = cells.Count >= 2 && Paired(cells[0].Id, cells[1].Id);
        int first = pair ? 2 : 1;
        _rest.Clear();
        for (int i = first; i < cells.Count; i++) _rest.Add(i);
        float lcap = Cap(p.Label), hcap = DisplayCap(p, HeroPx);
        float heroW = 0, sideW = 0;
        if (cells.Count > 0)
        {
            heroW = Math.Max(DisplayWidth(p, cells[0].Id, cells[0].Value, HeroPx), LabelWidth(p, cells[0].Label));
            if (pair) sideW = Math.Max(DisplayWidth(p, cells[1].Id, cells[1].Value, SidePx), LabelWidth(p, cells[1].Label));
        }
        float w = MathF.Ceiling(Math.Max(340 * d, heroW + (pair ? pairGap + sideW : 0) + 24 * d));
        float bodyW = w - 16 * d;
        int lines = InlineRows(p, bodyW, true, inlineGap);
        float lineH = p.LineHeight(p.SmallBold) + 4 * d;
        float heroH = cells.Count > 0 ? lcap + 8 * d + hcap : -1;
        float rowsH = lines > 0 ? lines * lineH : -1;
        float bodyH = 4 * d + Math.Max(0, heroH) + (bar ? gap + barH : 0) + (lines > 0 ? gap + rowsH : 0) + 2 * d;
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        p.Need(w, top + bodyH + 12 * d);
        var body = p.Header(title, track, null, bodyH);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "session.tall", RectangleF.FromLTRB(body.X, body.Y + 4 * d, body.Right, body.Bottom - 2 * d), false, gap, TallParts,
            stackalloc float[] { heroH, bar ? barH : -1, rowsH }, parts);
        float x = body.X, cw = body.Width;
        if (cells.Count > 0)
        {
            float y = parts[0].Y;
            var (id, label, value) = cells[0];
            float heroBox = pair ? cw - pairGap - sideW : cw;
            Label(p, label, x, y, heroBox);
            p.Display(value, HeroPx, _tones[0], new RectangleF(x, y + lcap + 8 * d, heroBox, hcap), HAlign.Left, VAlign.Bottom);
            p.Item("fields", id, new RectangleF(x, y, heroBox, heroH));
            if (pair)
            {
                var (sid, slabel, svalue) = cells[1];
                float sx = x + cw - sideW;
                Label(p, slabel, sx, y, sideW, HAlign.Right);
                p.Display(svalue, SidePx, _tones[1], new RectangleF(sx, y + lcap + 8 * d, sideW, hcap), HAlign.Right, VAlign.Bottom);
                p.Item("fields", sid, new RectangleF(sx, y, sideW, heroH));
            }
        }
        if (bar) Progress(p, parts[1], done);
        if (lines > 0) DrawInlineRows(p, parts[2], true, false, inlineGap, "");
    }

    private void DrawStrip(HudPainter p, HudView v, string title, string track, bool bar, double? done)
    {
        const float HeroPx = 28;
        float d = p.Density, side = 14 * d, top = 9 * d, labelGap = 6 * d, barH = 3 * d;
        var lf = p.Label;
        var vf = p.Font(22, true);
        bool titled = p.TitleRowShown;
        var cells = _cells;
        float lcap = Cap(lf), vcap = Math.Max(DisplayCap(p, HeroPx), Cap(vf));
        float fieldsW = 0;
        for (int i = 0; i < cells.Count; i++) fieldsW += Column(p, i, vf, HeroPx) + side * 2;
        float place = titled ? Math.Max(PhaseWidth(p, title), Math.Min(p.Measure(track, p.Small), 200 * d)) + side * 2 : 0;
        float w = MathF.Ceiling(Math.Max(fieldsW + place, 120 * d));
        float body = top + vcap + labelGap + lcap + top;
        float h = body + (bar ? barH : 0);
        p.Need(w, h);
        p.Panel();
        Span<RectangleF> stack = stackalloc RectangleF[2];
        p.Arrange(v, "session.stripStack", new RectangleF(0, 0, p.Bounds.Width, h), false, 0, StripStackParts, stackalloc float[] { body, bar ? barH : -1 }, stack);
        float y0 = stack[0].Y;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "session.strip", new RectangleF(0, y0, p.Bounds.Width, body), true, 0, StripParts,
            stackalloc float[] { cells.Count > 0 ? fieldsW : -1, titled ? 0 : -1 }, parts);
        bool fieldsFirst = !titled || cells.Count == 0 || parts[0].X <= parts[1].X;
        float x = parts[0].X, baseline = y0 + top + vcap;
        var clip = p.ClipEnds(p.Bounds, p.Look.Corner, true, true);
        for (int i = 0; i < cells.Count; i++)
        {
            var (id, label, value) = cells[i];
            float cw = Column(p, i, vf, HeroPx) + side * 2;
            var cell = new RectangleF(x, y0, cw, body);
            if (i == 0) p.Gradient(cell, HudPalette.Alpha(p.P.Accent, p.P.Dark ? 95 : 70), HudPalette.Alpha(p.P.Accent, p.P.Dark ? 22 : 16));
            else p.Divider(x, y0, y0 + body);
            if (i == 0) p.Display(value, HeroPx, _tones[i], new RectangleF(x + side, y0 + top, cw - side * 2, vcap), HAlign.Left, VAlign.Bottom);
            else Ink(p, value, vf, _tones[i], x + side, baseline - Cap(vf), cw - side * 2, HAlign.Left, false);
            Ink(p, p.LabelText(label), lf, i == 0 ? p.P.Heading : p.LabelColor, x + side, baseline + labelGap, cw - side * 2);
            p.Item("fields", id, cell);
            x += cw;
        }
        if (cells.Count > 0 && titled) p.Divider(fieldsFirst ? parts[0].Right : parts[1].Right, y0, y0 + body);
        p.Unclip(clip);
        if (titled)
        {
            var box = parts[1];
            var align = fieldsFirst ? HAlign.Right : HAlign.Left;
            float inner = box.Width - side * 2;
            float pw = PhaseWidth(p, title);
            float px = align == HAlign.Right ? box.Right - side - Math.Min(inner, pw) : box.X + side;
            if (_status.Length > 0) Phase(p, px, baseline - vcap / 2, title, Math.Min(inner, pw) + 2);
            else Ink(p, p.LabelText(title), lf, p.TitleColor, box.X + side, baseline - vcap / 2 - lcap / 2, inner, align);
            Ink(p, track, p.Small, p.P.Muted, box.X + side, baseline + labelGap, inner, align);
        }
        if (bar)
        {
            bool barTop = stack[1].Y < stack[0].Y;
            var c = p.ClipEnds(p.Bounds, p.Look.Corner, barTop, !barTop);
            Progress(p, stack[1], done);
            p.Unclip(c);
        }
    }

    private float Column(HudPainter p, int i, Font vf, float heroPx)
    {
        var (id, label, value) = _cells[i];
        return Math.Max(LabelWidth(p, label), i == 0 ? DisplayWidth(p, id, value, heroPx) : ValueWidth(p, id, value, vf));
    }

    private void DrawGrid(HudPainter p, HudView v, string title, string track, bool bar, double? done)
    {
        const float HeroPx = 42;
        float d = p.Density, cellGapX = 14 * d, cellGapY = 10 * d, labelGap = 6 * d, barH = 5 * d, split = 18 * d;
        var lf = p.Label;
        var vf = p.Font(18, true);
        var cells = _cells;
        float lcap = Cap(lf), vcap = Cap(vf), hcap = DisplayCap(p, HeroPx);
        int others = Math.Max(0, cells.Count - 1);
        int cols = Math.Min(3, others), rows = cols == 0 ? 0 : (others + cols - 1) / cols;
        float cellH = lcap + labelGap + vcap;
        float heroH = lcap + labelGap + hcap + (bar ? 8 * d + barH : 0);
        float gridH = rows == 0 ? 0 : rows * cellH + (rows - 1) * cellGapY;
        float bodyH = Math.Max(cells.Count > 0 ? heroH : 0, gridH) + 8 * d;
        float hw = cells.Count > 0 ? Math.Max(LabelWidth(p, cells[0].Label), DisplayWidth(p, cells[0].Id, cells[0].Value, HeroPx)) : 0;
        float cw = 0;
        for (int i = 1; i < cells.Count; i++) cw = Math.Max(cw, Math.Max(LabelWidth(p, cells[i].Label), ValueWidth(p, cells[i].Id, cells[i].Value, vf)));
        cw += cellGapX;
        float w = MathF.Ceiling(Math.Max(460 * d, 16 * d + hw + split + cols * cw));
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        p.Need(w, top + bodyH + 12 * d);
        var body = p.Header(title, _status.Length > 0 && _status != "Racing" ? _status : track, _status.Length > 0 && _status != "Racing" ? _statusColor : null, bodyH);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "session.grid", body, true, split, GridParts, stackalloc float[] { cells.Count > 0 ? hw : -1, others > 0 ? 0 : -1 }, parts);
        if (cells.Count > 0)
        {
            var hb = parts[0];
            float hy = hb.Y + Math.Max(0, (hb.Height - heroH) / 2);
            var (id, label, value) = cells[0];
            Label(p, label, hb.X, hy, hb.Width);
            p.Display(value, HeroPx, _tones[0], new RectangleF(hb.X, hy + lcap + labelGap, hb.Width, hcap), HAlign.Left, VAlign.Bottom);
            p.Item("fields", id, new RectangleF(hb.X, hy, hb.Width, lcap + labelGap + hcap));
            if (bar) Progress(p, new RectangleF(hb.X, hy + lcap + labelGap + hcap + 8 * d, hb.Width, barH), done);
        }
        if (others > 0)
        {
            var gb = parts[1];
            float colW = gb.Width / cols, gy = gb.Y + Math.Max(0, (gb.Height - gridH) / 2);
            for (int k = 0; k < others; k++)
            {
                var (id, label, value) = cells[k + 1];
                int r = k / cols, c = k % cols;
                float x0 = gb.X + c * colW, y0 = gy + r * (cellH + cellGapY);
                Label(p, label, x0, y0, colW - 6 * d);
                Ink(p, value, vf, _tones[k + 1], x0, y0 + lcap + labelGap, colW - 6 * d, HAlign.Left, false);
                p.Item("fields", id, new RectangleF(x0, y0, colW, cellH));
            }
        }
    }

    private void DrawPosition(HudPainter p, HudView v, string title, string track, bool bar, double? done)
    {
        const float PosPx = 48;
        float d = p.Density, gap = 9 * d, split = 16 * d, barH = 5 * d, inlineGap = 16 * d;
        var lf = p.Label;
        var clock = p.Font(26, true);
        var mf = p.Font(20, true);
        float lcap = Cap(lf), ccap = Cap(clock), mcap = Cap(mf), pcap = DisplayCap(p, PosPx);

        var f = v.Frame;
        int me = f.PlayerCarIdx;
        string overall = (uint)me < TelemetryFrame.MaxCars && f.CarPosition[me] > 0 ? RaceFormat.Pos(f.CarPosition[me]) : RaceFormat.Missing;
        bool multiclass = f.Session.NumCarClasses > 1;
        string big = multiclass && v.Race.StandingOf(me)?.ClassPosition is > 0 and var cp ? RaceFormat.Pos(cp) : overall;
        string sub = multiclass ? PooledText.Concat("in ", _className) : v.Race.LastStandingsCount > 0 ? PooledText.Number("of ", v.Race.LastStandingsCount, "") : "";

        _rest.Clear();
        int hero = -1, second = -1;
        for (int i = 0; i < _cells.Count; i++)
        {
            if (_cells[i].Id is "cpos" || _cells[i].Id is "pos" && !multiclass) continue;
            if (_cells[i].Id is not "pos" && hero < 0) hero = i;
            else if (_cells[i].Id is not "pos" && second < 0) second = i;
            else _rest.Add(i);
        }

        float blockPad = 14 * d;
        float leftW = Math.Max(p.DisplaySize(Widest(big), PosPx).Width, p.Measure(sub, p.Small)) + blockPad * 2;
        float heroValW = hero >= 0 ? ValueWidth(p, _cells[hero].Id, _cells[hero].Value, clock) : 0;
        float line1 = hero >= 0 ? heroValW + 6 * d + LabelWidth(p, LeftWord(_cells[hero])) : 0;
        if (second >= 0) line1 += (line1 > 0 ? 18 * d : 0) + ValueWidth(p, _cells[second].Id, _cells[second].Value, mf) + 6 * d + LabelWidth(p, _cells[second].Label);
        float rightW = Math.Max(line1, 200 * d);
        float w = MathF.Ceiling(Math.Max(420 * d, 16 * d + leftW + split + rightW));
        rightW = w - 16 * d - leftW - split;
        int lines = InlineRows(p, rightW, true, inlineGap);
        float lineH = p.LineHeight(p.SmallBold) + 4 * d;
        float rightH = (line1 > 0 ? ccap : 0);
        if (bar) rightH += (rightH > 0 ? gap : 0) + barH;
        if (lines > 0) rightH += (rightH > 0 ? gap : 0) + lines * lineH;
        float leftH = pcap + 8 * d + p.LineHeight(p.Small) + blockPad;
        float bodyH = Math.Max(leftH, rightH) + 4 * d;
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        p.Need(w, top + bodyH + 12 * d);
        var body = p.Header(title, track, null, bodyH);

        Span<RectangleF> boxes = stackalloc RectangleF[2];
        p.Arrange(v, "session.position", body, true, split, PositionParts, stackalloc float[] { leftW, 0 }, boxes);
        var block = new RectangleF(boxes[0].X, body.Y + (body.Height - leftH) / 2, leftW, leftH);
        if (p.Terminal) p.Fill(block, p.Solid(HudPalette.Mix(p.PanelColor, p.P.Accent, 0.16), 230));
        else p.Gradient(block, HudPalette.Alpha(p.P.Accent, p.P.Dark ? 150 : 120), HudPalette.Alpha(p.P.Accent, p.P.Dark ? 45 : 35), p.CornerRadius(8));
        p.Outline(block.Inflated(-0.5f, -0.5f), HudPalette.Alpha(p.P.AccentText, p.Terminal ? 255 : 130), 1, p.CornerRadius(8));
        var onAccent = p.Terminal ? p.P.Heading : HudPalette.On(p.P.Accent);
        p.Display(big, PosPx, onAccent, new RectangleF(block.X + blockPad, block.Y + blockPad / 2, block.Width - blockPad * 2, pcap), HAlign.Left, VAlign.Bottom);
        if (sub.Length > 0) p.Text(sub, p.Small, HudPalette.Alpha(onAccent, 220), new RectangleF(block.X + blockPad, block.Y + blockPad / 2 + pcap + 6 * d, block.Width - blockPad * 2, p.LineHeight(p.Small)), HAlign.Left, VAlign.Top);
        p.Region("position", block);

        var right = boxes[1];
        float rx = right.X, ry = body.Y + (body.Height - rightH) / 2;
        Span<RectangleF> rightParts = stackalloc RectangleF[3];
        p.Arrange(v, "session.positionRight", new RectangleF(rx, ry, right.Width, rightH), false, gap, PositionRightParts,
            stackalloc float[] { line1 > 0 ? ccap : -1, bar ? barH : -1, lines > 0 ? lines * lineH : -1 }, rightParts);
        if (line1 > 0)
        {
            float y = rightParts[0].Y, x = rx;
            if (hero >= 0)
            {
                var (id, _, value) = _cells[hero];
                string word = LeftWord(_cells[hero]);
                float shown = p.Measure(value, clock), lw = LabelWidth(p, word);
                Ink(p, value, clock, _tones[hero], x, y, shown + 2, HAlign.Left, false);
                Label(p, word, x + shown + 6 * d, y + ccap - lcap, lw + 1);
                p.Item("fields", id, new RectangleF(x, y, shown + 6 * d + lw, ccap));
                x += shown + 6 * d + lw + 18 * d;
            }
            if (second >= 0)
            {
                var (id, label, value) = _cells[second];
                float lw = LabelWidth(p, label), vw = p.Measure(value, mf);
                Ink(p, value, mf, _tones[second], x, y + ccap - mcap, vw + 1, HAlign.Left, false);
                Label(p, label, x + vw + 6 * d, y + ccap - lcap, lw + 1);
                p.Item("fields", id, new RectangleF(x, y, lw + 6 * d + vw, ccap));
            }
        }
        if (bar) Progress(p, rightParts[1], done);
        if (lines > 0) DrawInlineRows(p, rightParts[2], false, true, inlineGap, "");
    }

    private static string LeftWord((string Id, string Label, string Value) cell) => cell.Id switch
    {
        "remain" => "left",
        "lapsleft" => "laps left",
        _ => cell.Label,
    };
}
