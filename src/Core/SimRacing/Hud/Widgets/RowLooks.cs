using System.Diagnostics;
using System.Drawing;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class RowLooks
{
    public const string Fast = "fast", Normal = "normal", Slow = "slow";
    public const string LapText = "text", LapTint = "tint", LapDim = "dim";
    public const string TintNone = "none", TintLicense = "license", TintRating = "irating";
    public const string TextNormal = "normal", TextBold = "bold", TextBig = "big";
    public const int MaxFriends = 100, FriendLength = 48;
    public const float BigSize = 15f;
    public const double PitFadeSeconds = 0.7, SweepSeconds = 1.3, SweepLinger = 2.5;

    public static readonly HudOption Slide = HudOption.Bool("slide", "Rows slide to their new place", false, "When cars swap places, their rows glide there instead of jumping");
    public static readonly HudOption SlideSpeed = HudOption.Choice("slideSpeed", "Slide speed", Normal, new HudChoice(Fast, "Fast"), new HudChoice(Normal, "Normal"), new HudChoice(Slow, "Slow"));
    public static readonly HudOption PassFlash = HudOption.Bool("passFlash", "Flash after a pass", false, "The row flashes green when that car gains a place, red when it loses one");
    public static readonly HudOption FlashSeconds = HudOption.Int("flashSeconds", "Flash for", 3, 1, 10, Units.S);
    public static readonly HudOption PlaceBadge = HudOption.Bool("placeBadge", "Places gained or lost", false, "A badge beside the name with an arrow and the number of places, for a while after a pass");
    public static readonly HudOption BadgeSeconds = HudOption.Int("badgeSeconds", "Badge shows for", 8, 2, 30, Units.S);
    public static readonly HudOption PitFade = HudOption.Bool("pitFade", "Pit entry fade", false, "As a car enters the pits its row fades and a PIT marker slides in beside the name");
    public static readonly HudOption BestSweep = HudOption.Bool("bestSweep", "Class best sweep", false, "A purple sweep across the row when a car sets a new best lap in its class");

    public static readonly HudOption RowTint = HudOption.Choice("rowTint", "Tint rows by", TintNone,
        new HudChoice(TintNone, "Nothing"),
        new HudChoice(TintLicense, "License class", "Rookie, D, C, B, A and Pro in their license colors"),
        new HudChoice(TintRating, "iRating band", "Under 1500, 1500 to 2499, 2500 to 3999, 4000 and up, each in its own color"));
    public static readonly HudOption PitRows = HudOption.Bool("pitRows", "Tint cars in the pits", false);
    public static readonly HudOption Friends = HudOption.Bool("friends", "Highlight friends", true, "Rows of the cars in your friends list get their own color");
    public static readonly HudOption FriendColor = HudOption.Color("friendColor", "Friends color", "Empty: the theme's green. Night mode always uses its own color");

    public static readonly HudOption LapColors = HudOption.Bool("lapColors", "Lap colors", true, "Red: lapping you. Blue: a lap or more behind you");
    public static readonly HudOption LapLook = HudOption.Choice("lapLook", "Lapped rows", LapText,
        new HudChoice(LapText, "Colored text"), new HudChoice(LapTint, "Tinted row"), new HudChoice(LapDim, "Dimmed row"));
    public static readonly HudOption LapPattern = HudOption.Bool("lapPattern", "Lapped row pattern", false, "Thin stripes on the rows of cars a lap or more ahead or behind, as well as the color");
    public static readonly HudOption LapAheadColor = HudOption.Color("lapAheadColor", "Lapping you color", "Empty: the theme's red. Night mode always uses its own color");
    public static readonly HudOption LapBehindColor = HudOption.Color("lapBehindColor", "Laps down color", "Empty: the theme's blue. Night mode always uses its own color");

    public static readonly HudOption GapFade = HudOption.Bool("gapFade", "Gap colors by distance", false, "Close gaps in red, fading to grey as the gap grows");
    public static readonly HudOption GapNear = HudOption.Number("gapNear", "Full red up to", 0.5, 0, 5, 0.1, Units.S);
    public static readonly HudOption GapFar = HudOption.Number("gapFar", "Grey from", 3, 0.5, 30, 0.5, Units.S);

    public static readonly HudOption MyColor = HudOption.Color("myColor", "Your row color", "Empty: the accent color. Night mode always uses its own color");
    public static readonly HudOption MyGlow = HudOption.Bool("myGlow", "Glowing edge", false, "A glowing outline around your row");
    public static readonly HudOption MyText = HudOption.Choice("myText", "Your row text", TextNormal, new HudChoice(TextNormal, "Normal"), new HudChoice(TextBold, "Bold"), new HudChoice(TextBig, "Bigger"));

    public static readonly HudOption[] Shared =
    {
        Slide, SlideSpeed, PassFlash, FlashSeconds, PlaceBadge, BadgeSeconds, PitFade, BestSweep,
        RowTint, PitRows, Friends, FriendColor, LapLook, LapAheadColor, LapBehindColor, GapFade, GapNear, GapFar, MyColor, MyGlow, MyText,
    };

    public static double SlideTime(string speed) => speed switch { Fast => 0.22, Slow => 0.75, _ => 0.42 };

    public static double Fade(double gap, double near, double far)
    {
        double g = Math.Abs(gap);
        if (far <= near) return g <= near ? 0 : 1;
        return Math.Clamp((g - near) / (far - near), 0, 1);
    }

    public static int Band(int? irating) => irating switch
    {
        null or <= 0 => -1,
        < 1500 => 0,
        < 2500 => 1,
        < 4000 => 2,
        _ => 3,
    };

    public static bool IsFriend(IReadOnlyList<string>? friends, string number, string name)
    {
        if (friends is null) return false;
        for (int i = 0; i < friends.Count; i++)
        {
            var entry = friends[i].AsSpan().Trim();
            if (entry.Length > 0 && entry[0] == '#') entry = entry[1..].Trim();
            if (entry.Length == 0) continue;
            bool digits = true;
            foreach (char c in entry) if (!char.IsDigit(c)) { digits = false; break; }
            if (digits)
            {
                if (number.Length > 0 && entry.SequenceEqual(number.AsSpan())) return true;
                continue;
            }
            if (entry.Length >= 2 && name.AsSpan().Contains(entry, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static List<string> Clean(IEnumerable<string>? friends) =>
        (friends ?? Array.Empty<string>()).Select(f => (f ?? "").Trim()).Where(f => f.Length > 0 && f != "#")
            .Select(f => f.Length > FriendLength ? f[..FriendLength] : f)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxFriends).ToList();

    public static List<string> Parse(string text) => Clean(text.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries));

    public static Color? Picked(HudPainter p, HudView v, HudOption option) =>
        p.P.Night || v.Def.Option(option.Key) is null ? null : v.Options.ColorOf(option.Key);

    public static bool On(HudView v, HudOption option) => v.Def.Option(option.Key) is not null && v.Options.Bool(option.Key);

    public static Color GapInk(HudPainter p, HudView v, double gap, Color normal)
    {
        if (!On(v, GapFade)) return normal;
        double t = Fade(gap, v.Options.Number(GapNear.Key), v.Options.Number(GapFar.Key));
        return p.P.Night ? HudPalette.Mix(p.P.Heading, p.P.Faint, t) : HudPalette.Mix(p.P.DangerText, p.P.Muted, t);
    }

    public static Color LapColor(HudPainter p, HudView v, bool ahead) =>
        Picked(p, v, ahead ? LapAheadColor : LapBehindColor) ?? (ahead ? p.P.Lapping : p.P.Lapped);

    public static Color? RuleColor(HudPainter p, HudView v, int car)
    {
        var f = v.Frame;
        if (!f.Session.ByCar.TryGetValue(car, out var d)) return null;
        if (On(v, Friends) && IsFriend(v.Settings.Friends, d.CarNumber, d.Name))
            return Picked(p, v, FriendColor) ?? (p.P.Night ? p.P.Accent : p.P.Good);
        if (On(v, PitRows) && f.CarOnPitRoad[car]) return p.P.Night ? HudPalette.Mix(p.P.Surface, p.P.Accent, 0.55) : p.P.Warn;
        string rule = v.Def.Option(RowTint.Key) is null ? TintNone : v.Options.Choice(RowTint.Key);
        if (rule == TintLicense && d.License.Length > 0)
        {
            int level = "RDCBAP".IndexOf(char.ToUpperInvariant(d.License[0]));
            if (level < 0) return null;
            return p.P.Night ? HudPalette.Mix(p.P.Surface, p.P.Accent, 0.3 + level * 0.12) : HudTable.LicenseColor(p.P, d.License);
        }
        if (rule == TintRating && Band(d.IRating) is var band && band >= 0)
            return p.P.Night ? HudPalette.Mix(p.P.Surface, p.P.Accent, 0.35 + band * 0.2)
                : band switch { 0 => p.P.Slate, 1 => p.P.Good, 2 => p.P.Attack, _ => p.P.Fastest };
        return null;
    }

    public static void Tint(HudPainter p, RectangleF row, Color c, bool dim) =>
        p.Fill(row, p.Solid(HudPalette.Deep(c, (dim ? 0.11f : 0.15f) * (p.P.Night ? 0.7f : 1f), 0.55f), 235));

    public static void Flash(HudPainter p, RectangleF row, bool gained, float strength)
    {
        if (strength <= 0) return;
        var c = p.P.Night ? gained ? p.P.Heading : p.P.Accent : gained ? p.P.Good : p.P.Danger;
        int peak = p.P.Night ? 34 : 70;
        p.Fill(row, HudPalette.Alpha(c, (int)(peak * strength)));
        float edge = MathF.Max(2, MathF.Round(3 * p.Density));
        p.Fill(new RectangleF(row.Right - edge, row.Y, edge, row.Height), HudPalette.Alpha(c, (int)((p.P.Night ? 120 : 230) * strength)));
    }

    public static void Sweep(HudPainter p, RectangleF row, float progress, float linger)
    {
        var c = p.P.Night ? p.P.Accent : p.P.Fastest;
        if (linger > 0) p.Fill(row, HudPalette.Alpha(c, (int)((p.P.Night ? 18 : 34) * linger)));
        if (progress is < 0 or > 1) return;
        float band = MathF.Max(24, row.Width * 0.28f);
        float mid = row.X - band / 2 + (row.Width + band) * progress;
        int peak = p.P.Night ? 70 : 150;
        var left = RectangleF.FromLTRB(Math.Max(row.X, mid - band / 2), row.Y, Math.Min(row.Right, mid), row.Bottom);
        var right = RectangleF.FromLTRB(Math.Max(row.X, mid), row.Y, Math.Min(row.Right, mid + band / 2), row.Bottom);
        if (left.Width >= 1) p.Gradient(left, HudPalette.Alpha(c, 0), HudPalette.Alpha(c, peak));
        if (right.Width >= 1) p.Gradient(right, HudPalette.Alpha(c, peak), HudPalette.Alpha(c, 0));
    }

    public static void Glow(HudPainter p, RectangleF row, Color c)
    {
        var r = p.Snap(row);
        p.Outline(RectangleF.Inflate(r, -1, -1), c, 1.5f);
        if (p.Terminal) return;
        p.Outline(r, HudPalette.Alpha(c, p.P.Night ? 60 : 110), 1);
        p.Outline(RectangleF.Inflate(r, 1, 1), HudPalette.Alpha(c, p.P.Night ? 25 : 45), 1);
    }

    public static void PitFadeOver(HudPainter p, RectangleF row, float progress) =>
        p.Fill(row, HudPalette.Alpha(p.PanelColor, (int)(110 * Math.Clamp(progress, 0, 1))));

    [ThreadStatic] private static (HudPalette Base, int Color, HudPalette Made)? _mine;

    public static HudPalette MyPalette(HudPalette basis, Color c)
    {
        if (_mine is { } known && ReferenceEquals(known.Base, basis) && known.Color == c.ToArgb()) return known.Made;
        var made = basis.Copy();
        made.Player = basis.Player.GetBrightness() < 0.3f ? HudPalette.Deep(c, 0.15f, 0.8f) : c;
        made.PlayerText = basis.Player.GetBrightness() < 0.3f ? basis.PlayerText : HudPalette.On(c);
        if (basis.HighlightEdge is not null) made.HighlightEdge = c;
        made.Accent = c;
        _mine = (basis, c.ToArgb(), made);
        return made;
    }

    public static bool OwnFont(HudView v) => v.Def.Option(MyText.Key) is not null && v.Options.Choice(MyText.Key) != TextNormal;

    public static Font MyFont(HudPainter p, HudView v, Font font) => (v.Def.Option(MyText.Key) is null ? TextNormal : v.Options.Choice(MyText.Key)) switch
    {
        TextBold => p.BoldOf(font),
        TextBig => ReferenceEquals(font, p.Body) ? p.Font(BigSize, true) : p.BoldOf(font),
        _ => font,
    };

    [ThreadStatic] private static PointF[]? _arrow;

    public static void Arrow(HudPainter p, RectangleF box, bool up, Color c)
    {
        var pts = _arrow ??= new PointF[3];
        float s = Math.Min(box.Width, box.Height), cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2, h = s * 0.42f;
        pts[0] = new PointF(cx, up ? cy - h : cy + h);
        pts[1] = new PointF(cx + s / 2, up ? cy + h : cy - h);
        pts[2] = new PointF(cx - s / 2, up ? cy + h : cy - h);
        p.G.FillPolygon(p.Brush(c), pts);
    }
}

internal sealed class RowMotion
{
    private const int Max = TelemetryFrame.MaxCars, MaxClasses = 16;
    private readonly int[] _pos = new int[Max], _net = new int[Max], _dir = new int[Max];
    private readonly bool[] _pit = new bool[Max];
    private readonly double[] _moveAt = new double[Max], _netAt = new double[Max], _pitAt = new double[Max], _bestAt = new double[Max], _slideAt = new double[Max];
    private readonly float[] _shown = new float[Max], _target = new float[Max], _from = new float[Max];
    private readonly long[] _seen = new long[Max];
    private readonly int[] _bestClass = new int[MaxClasses];
    private readonly double[] _bestTime = new double[MaxClasses];
    private int _bestCount, _session = int.MinValue, _player = int.MinValue;
    private bool _primed;
    private long _draw = 1;
    private float _rowH;
    private double _until;

    public static double Clock => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public bool Busy => Clock < _until;

    private void Hold(double until) => _until = Math.Max(_until, until);

    public void Reset()
    {
        Array.Clear(_pos);
        Array.Clear(_net);
        Array.Clear(_pit);
        Array.Fill(_moveAt, double.NegativeInfinity);
        Array.Fill(_netAt, double.NegativeInfinity);
        Array.Fill(_pitAt, double.NegativeInfinity);
        Array.Fill(_bestAt, double.NegativeInfinity);
        Array.Clear(_seen);
        _bestCount = 0;
        _primed = false;
        _until = 0;
    }

    public RowMotion() => Reset();

    public void NextDraw() => _draw++;

    public void Update(HudView v, bool byClass, double now, bool live)
    {
        var f = v.Frame;
        NextDraw();
        if (!live || f.SessionNum != _session || f.PlayerCarIdx != _player)
        {
            Reset();
            _session = f.SessionNum;
            _player = f.PlayerCarIdx;
            if (!live) return;
        }
        var o = v.Options;
        bool flash = RowLooks.On(v, RowLooks.PassFlash), badge = RowLooks.On(v, RowLooks.PlaceBadge);
        bool pits = RowLooks.On(v, RowLooks.PitFade), best = RowLooks.On(v, RowLooks.BestSweep);
        double badgeFor = badge ? o.Int(RowLooks.BadgeSeconds.Key) : 0, flashFor = flash ? o.Int(RowLooks.FlashSeconds.Key) : 0;
        var list = v.Race.Standings;
        for (int i = 0; i < list.Count; i++)
        {
            var s = list[i];
            int car = s.CarIdx;
            if ((uint)car >= Max) continue;
            int pos = byClass ? s.ClassPosition : s.Position;
            int old = _pos[car];
            if (_primed && old > 0 && pos > 0 && pos != old)
            {
                int gained = old - pos;
                _moveAt[car] = now;
                _dir[car] = Math.Sign(gained);
                _net[car] = now - _netAt[car] < badgeFor ? _net[car] + gained : gained;
                _netAt[car] = now;
                if (flash) Hold(now + flashFor);
            }
            _pos[car] = pos;
            bool onPit = f.CarOnPitRoad[car];
            if (_primed && onPit && !_pit[car])
            {
                _pitAt[car] = now;
                if (pits) Hold(now + RowLooks.PitFadeSeconds);
            }
            _pit[car] = onPit;
            double lap = f.CarBestLap[car];
            if (lap <= 0) continue;
            int cls = FieldOrder.ClassOf(f, car);
            int k = Array.IndexOf(_bestClass, cls, 0, _bestCount);
            if (k < 0)
            {
                if (_bestCount == MaxClasses) continue;
                k = _bestCount++;
                _bestClass[k] = cls;
                _bestTime[k] = 0;
            }
            if (_primed && _bestTime[k] > 0 && lap < _bestTime[k] - 0.0005)
            {
                _bestAt[car] = now;
                if (best) Hold(now + RowLooks.SweepSeconds + RowLooks.SweepLinger);
            }
            if (_bestTime[k] <= 0 || lap < _bestTime[k]) _bestTime[k] = lap;
        }
        _primed = true;
    }

    public float Flash(int car, double now, double seconds, bool still, out bool gained)
    {
        gained = (uint)car < Max && _dir[car] > 0;
        if ((uint)car >= Max) return 0;
        double age = now - _moveAt[car];
        if (age < 0 || age >= seconds) return 0;
        return still ? 1 : (float)(1 - age / seconds);
    }

    public int Moved(int car, double now, double seconds)
    {
        if ((uint)car >= Max) return 0;
        double age = now - _netAt[car];
        return age >= 0 && age < seconds ? _net[car] : 0;
    }

    public float PitIn(int car, double now, bool still)
    {
        if ((uint)car >= Max || still) return 1;
        double age = now - _pitAt[car];
        return age >= 0 && age < RowLooks.PitFadeSeconds ? (float)(age / RowLooks.PitFadeSeconds) : 1;
    }

    public (float Progress, float Linger) Sweep(int car, double now, bool still)
    {
        if ((uint)car >= Max) return (-1, 0);
        double age = now - _bestAt[car];
        double all = RowLooks.SweepSeconds + RowLooks.SweepLinger;
        if (age < 0 || age >= all) return (-1, 0);
        float linger = (float)Math.Min(1, (all - age) / RowLooks.SweepLinger);
        return still ? (-1, 1) : (age < RowLooks.SweepSeconds ? (float)(age / RowLooks.SweepSeconds) : -1, linger);
    }

    public float Slide(int car, float target, float rowH, double now, double seconds, bool still)
    {
        if ((uint)car >= Max) return target;
        bool known = _seen[car] == _draw - 1 && Math.Abs(rowH - _rowH) < 0.01f;
        _rowH = rowH;
        _seen[car] = _draw;
        if (still || !known)
        {
            _target[car] = target;
            _shown[car] = target;
            _slideAt[car] = double.NegativeInfinity;
            return target;
        }
        if (Math.Abs(target - _target[car]) > 0.5f)
        {
            float from = _shown[car] - target;
            _target[car] = target;
            if (Math.Abs(from) > rowH * 8) from = 0;
            _from[car] = from;
            _slideAt[car] = now;
            Hold(now + seconds);
        }
        double age = now - _slideAt[car];
        float y = target;
        if (age >= 0 && age < seconds)
        {
            double t = 1 - age / seconds;
            y = target + _from[car] * (float)(t * t * t);
        }
        _shown[car] = y;
        return y;
    }
}

internal sealed class RowEffects
{
    private readonly RowMotion _motion = new();
    private double _now, _slideFor, _flashFor, _badgeFor;
    private bool _slide, _flash, _badge, _pit, _sweep, _glow, _still, _sample;
    private int _up = -1, _down = -1, _best = -1;
    private Color? _mine;
    private string _lapLook = RowLooks.LapText;
    private bool _lapColors, _lapPattern;

    public bool Busy => _motion.Busy;

    public bool LapPattern => _lapPattern;

    public void Begin(HudPainter p, HudView v, bool byClass, bool table)
    {
        var o = v.Options;
        _now = RowMotion.Clock;
        _sample = p.IsPreview;
        _still = p.ReducedMotion;
        _slide = table && RowLooks.On(v, RowLooks.Slide) && !_still;
        _flash = table && RowLooks.On(v, RowLooks.PassFlash);
        _badge = table && RowLooks.On(v, RowLooks.PlaceBadge);
        _pit = table && RowLooks.On(v, RowLooks.PitFade);
        _sweep = table && RowLooks.On(v, RowLooks.BestSweep);
        _glow = RowLooks.On(v, RowLooks.MyGlow);
        _slideFor = RowLooks.SlideTime(o.Choice(RowLooks.SlideSpeed.Key));
        _flashFor = o.Int(RowLooks.FlashSeconds.Key);
        _badgeFor = o.Int(RowLooks.BadgeSeconds.Key);
        _mine = RowLooks.Picked(p, v, RowLooks.MyColor);
        _lapColors = RowLooks.On(v, RowLooks.LapColors) && v.Frame.SessionKind == SessionKind.Race;
        _lapLook = o.Choice(RowLooks.LapLook.Key);
        _lapPattern = _lapColors && RowLooks.On(v, RowLooks.LapPattern);
        _motion.Update(v, byClass, _now, (v.Frame.Status == SimStatus.Connected || v.Frame.Simulated) && (_slide || _flash || _badge || _pit || _sweep));
        _up = _down = _best = -1;
        if (!_sample) return;
        var f = v.Frame;
        var list = v.Race.Standings;
        int me = f.PlayerCarIdx;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].CarIdx != me) continue;
            if (i > 0) _up = list[i - 1].CarIdx;
            if (i + 1 < list.Count) _down = list[i + 1].CarIdx;
            break;
        }
        if ((uint)me < TelemetryFrame.MaxCars && FieldColumns.Fastest(f, f.Session.NumCarClasses > 1 ? FieldOrder.ClassOf(f, me) : null) is { } fl) _best = fl.Car;
        if (_best == _up || _best == _down || _best == me)
            for (int i = 0; i < list.Count; i++)
                if (list[i].CarIdx == _down && i + 1 < list.Count) { _best = list[i + 1].CarIdx; break; }
    }

    public float RowY(int car, float y, float rowH, RectangleF area, float height)
    {
        if (!_slide) return y;
        float shown = _motion.Slide(car, y, rowH, _now, _slideFor, _still);
        return Math.Clamp(shown, area.Y, Math.Max(area.Y, area.Bottom - height));
    }

    public Color? LapTint(HudPainter p, HudView v, int lapDiff, bool player)
    {
        if (!_lapColors || lapDiff == 0 || player || _lapLook != RowLooks.LapText) return null;
        return RowLooks.LapColor(p, v, lapDiff > 0);
    }

    public bool LapDim(int lapDiff, bool player) => _lapColors && lapDiff != 0 && !player && _lapLook == RowLooks.LapDim;

    public Color? LapHatch(HudPainter p, HudView v, int lapDiff, bool player) =>
        _lapPattern && lapDiff != 0 && !player ? RowLooks.LapColor(p, v, lapDiff > 0) : null;

    public bool Dim(int car, bool dim) => dim && !(_pit && _motion.PitIn(car, _now, _still) < 1);

    public void Under(HudPainter p, HudView v, RectangleF row, int car, int lapDiff, bool player, bool dim)
    {
        if (!player && RowLooks.RuleColor(p, v, car) is { } rule) RowLooks.Tint(p, row, rule, dim);
        if (_lapColors && lapDiff != 0 && !player && _lapLook == RowLooks.LapTint)
            p.Fill(row, HudPalette.Alpha(RowLooks.LapColor(p, v, lapDiff > 0), p.P.Night ? 30 : 48));
    }

    public void Over(HudPainter p, RectangleF row, int car, bool player)
    {
        if (_pit && !player)
        {
            float t = _motion.PitIn(car, _now, _still);
            if (t < 1) RowLooks.PitFadeOver(p, row, t);
        }
        if (_sweep)
        {
            var (progress, linger) = _sample ? (car == _best ? (_still ? 0.45f : (float)(_now % 2.5 / 2.5), 1f) : (-1f, 0f)) : _motion.Sweep(car, _now, _still);
            if (progress >= 0 || linger > 0) RowLooks.Sweep(p, row, progress, linger);
        }
        if (_flash)
        {
            bool gained;
            float strength;
            if (_sample) (strength, gained) = car == _up ? (Wave(), true) : car == _down ? (Wave(), false) : (0f, false);
            else strength = _motion.Flash(car, _now, _flashFor, p.ReducedMotion, out gained);
            RowLooks.Flash(p, row, gained, strength);
        }
        if (player && _glow) RowLooks.Glow(p, row, p.P.Night ? p.P.Accent : _mine ?? p.P.Accent);
    }

    private float Wave() => _still ? 0.7f : (float)(0.35 + 0.35 * Math.Sin(_now * Math.PI));

    public Func<int, int>? Moved => !_badge ? null : _sample ? car => car == _up ? 2 : car == _down ? -1 : 0 : car => _motion.Moved(car, _now, _badgeFor);

    public Func<int, float>? PitShown => !_pit ? null : car => _motion.PitIn(car, _now, _still);

    public bool PitTags => _pit;

    public HudPalette? MyPalette(HudPainter p) => _mine is { } c ? RowLooks.MyPalette(p.P, c) : null;
}
