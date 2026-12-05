using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Core.Config;
using Core.SessionStats;
using Core.SimRacing.Coach;
using Core.SimRacing.Hud.Editors;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal static class CreatorKeys
{
    private static int _startStops, _resets;

    public static int StartStops => Volatile.Read(ref _startStops);
    public static int Resets => Volatile.Read(ref _resets);

    public static void StartStop() => Interlocked.Increment(ref _startStops);

    public static void Reset() => Interlocked.Increment(ref _resets);
}

internal sealed record CreatorField(string Key, string Label, string Default, int MaxLength, string? Help = null);

internal static class CreatorFields
{
    public const string FormulaKey = "expr", FileKey = "file", MessageKey = "text";
    public const string FormulaDefault = "fuelLaps - lapsLeft";

    private static readonly CreatorField Formula = new(FormulaKey, "Formula", FormulaDefault, 160,
        Help: "Value names like fuelLaps, lapsLeft, speed or avg3 (your last 3 laps) with + − × ÷, brackets, min, max, abs, round and avg");
    private static readonly CreatorField Message = new(MessageKey, "Message", "", 160, Help: "Scrolls when the ticker shows your own message");

    public static CreatorField? Of(string? kind) => kind switch
    {
        "el.formula" => Formula,
        "el.ticker" => Message,
        _ => null,
    };

    public static string Value(HudWidgetConfig part, CreatorField field) => part.Options.TryGetValue(field.Key, out var v) && v is not null ? v : field.Default;
}

internal static class CreatorValues
{
    private static readonly (string Id, Func<HudView, double?> Get)[] Extra =
    {
        ("avg3", v => v.Race.PaceOf(v.Frame.PlayerCarIdx, 3)),
        ("avg5", v => v.Race.PaceOf(v.Frame.PlayerCarIdx, 5)),
        ("lap1", v => v.Race.RecentLap(v.Frame.PlayerCarIdx, 0)),
        ("lap2", v => v.Race.RecentLap(v.Frame.PlayerCarIdx, 1)),
        ("lap3", v => v.Race.RecentLap(v.Frame.PlayerCarIdx, 2)),
        ("pitWindow", v => v.Race.Fuel?.WindowOpensIn),
    };

    public static Func<HudView, double?>? Getter(string name)
    {
        foreach (var s in HudElements.Sources)
            if (string.Equals(s.Id, name, StringComparison.OrdinalIgnoreCase)) return s.Get;
        foreach (var (id, get) in Extra)
            if (string.Equals(id, name, StringComparison.OrdinalIgnoreCase)) return get;
        return null;
    }

    public static bool Known(string name) => Getter(name) is not null;
}

internal sealed class CreatorFormula
{
    private enum Op : byte { Num, Var, Add, Sub, Mul, Div, Neg, Min, Max, Abs, Round, Avg }

    private readonly record struct Step(Op Op, double Value, int Arg);

    private readonly Step[] _steps;
    private readonly double[] _stack;

    public IReadOnlyList<string> Names { get; }

    private CreatorFormula(Step[] steps, List<string> names, int depth)
    {
        _steps = steps;
        Names = names;
        _stack = new double[Math.Max(1, depth)];
    }

    public static CreatorFormula? Parse(string text, Func<string, bool> known, out string? error)
    {
        var parser = new Parser(text ?? "", known);
        try
        {
            parser.Skip();
            if (parser.AtEnd) throw new FormatException("Empty formula");
            parser.Expression();
            parser.Skip();
            if (!parser.AtEnd) throw new FormatException(parser.Peek == ')' ? "One “)” too many" : $"Can't read “{parser.Rest}”");
            int depth = 0, most = 0;
            foreach (var s in parser.Steps)
            {
                depth += s.Op switch { Op.Num or Op.Var => 1, Op.Add or Op.Sub or Op.Mul or Op.Div => -1, Op.Min or Op.Max or Op.Avg => 1 - s.Arg, _ => 0 };
                most = Math.Max(most, depth);
            }
            error = null;
            return new CreatorFormula(parser.Steps.ToArray(), parser.Names, most);
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    public double? Evaluate(ReadOnlySpan<double> values)
    {
        var s = _stack;
        int sp = 0;
        foreach (var step in _steps)
        {
            switch (step.Op)
            {
                case Op.Num: s[sp++] = step.Value; break;
                case Op.Var:
                    double x = (uint)step.Arg < (uint)values.Length ? values[step.Arg] : double.NaN;
                    if (!double.IsFinite(x)) return null;
                    s[sp++] = x;
                    break;
                case Op.Add: sp--; s[sp - 1] += s[sp]; break;
                case Op.Sub: sp--; s[sp - 1] -= s[sp]; break;
                case Op.Mul: sp--; s[sp - 1] *= s[sp]; break;
                case Op.Div:
                    sp--;
                    if (s[sp] == 0) return null;
                    s[sp - 1] /= s[sp];
                    break;
                case Op.Neg: s[sp - 1] = -s[sp - 1]; break;
                case Op.Abs: s[sp - 1] = Math.Abs(s[sp - 1]); break;
                case Op.Round: s[sp - 1] = Math.Round(s[sp - 1], MidpointRounding.AwayFromZero); break;
                default:
                {
                    int n = step.Arg, from = sp - n;
                    double r = s[from];
                    for (int i = from + 1; i < sp; i++)
                        r = step.Op switch { Op.Min => Math.Min(r, s[i]), Op.Max => Math.Max(r, s[i]), _ => r + s[i] };
                    if (step.Op == Op.Avg) r /= n;
                    sp = from + 1;
                    s[from] = r;
                    break;
                }
            }
        }
        return sp == 1 && double.IsFinite(s[0]) ? s[0] : null;
    }

    private sealed class Parser(string text, Func<string, bool> known)
    {
        private int _at;
        public readonly List<Step> Steps = new();
        public readonly List<string> Names = new();

        public bool AtEnd => _at >= text.Length;
        public char Peek => AtEnd ? '\0' : text[_at];
        public string Rest => text[_at..].Trim();

        public void Skip()
        {
            while (!AtEnd && char.IsWhiteSpace(text[_at])) _at++;
        }

        private bool Take(char c)
        {
            Skip();
            if (Peek != c) return false;
            _at++;
            return true;
        }

        private static char Plain(char c) => c switch { '−' or '–' => '-', '×' => '*', '÷' => '/', _ => c };

        public void Expression()
        {
            Term();
            while (true)
            {
                Skip();
                char c = Plain(Peek);
                if (c is not ('+' or '-')) return;
                _at++;
                Term(c);
                Steps.Add(new Step(c == '+' ? Op.Add : Op.Sub, 0, 0));
            }
        }

        private void Term(char after = '\0')
        {
            Unary(after);
            while (true)
            {
                Skip();
                char plain = Plain(Peek);
                if (plain is not ('*' or '/')) return;
                _at++;
                Unary(plain);
                Steps.Add(new Step(plain == '*' ? Op.Mul : Op.Div, 0, 0));
            }
        }

        private void Unary(char after)
        {
            Skip();
            char c = Plain(Peek);
            if (c == '-')
            {
                _at++;
                Unary(c);
                Steps.Add(new Step(Op.Neg, 0, 0));
                return;
            }
            if (c == '+')
            {
                _at++;
                Unary(c);
                return;
            }
            Primary(after);
        }

        private void Primary(char after)
        {
            Skip();
            if (AtEnd) throw new FormatException(after == '\0' ? "Something is missing" : $"Something is missing after “{after}”");
            char c = Peek;
            if (c == '(')
            {
                _at++;
                Expression();
                if (!Take(')')) throw new FormatException("A “)” is missing");
                return;
            }
            if (char.IsDigit(c) || c == '.')
            {
                int start = _at;
                while (!AtEnd && (char.IsDigit(text[_at]) || text[_at] == '.')) _at++;
                if (!double.TryParse(text.AsSpan(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) throw new FormatException($"“{text[start.._at]}” isn't a number");
                Steps.Add(new Step(Op.Num, n, 0));
                return;
            }
            if (char.IsLetter(c) || c == '_')
            {
                int start = _at;
                while (!AtEnd && (char.IsLetterOrDigit(text[_at]) || text[_at] == '_')) _at++;
                string name = text[start.._at];
                Skip();
                if (Peek == '(')
                {
                    _at++;
                    Function(name);
                    return;
                }
                if (!known(name)) throw new FormatException($"Unknown name “{name}”");
                int index = Names.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    index = Names.Count;
                    Names.Add(name);
                }
                Steps.Add(new Step(Op.Var, 0, index));
                return;
            }
            if (c == ')') throw new FormatException("Unexpected “)”");
            throw new FormatException($"Can't read “{c}”");
        }

        private void Function(string name)
        {
            var op = name.ToLowerInvariant() switch
            {
                "min" => Op.Min,
                "max" => Op.Max,
                "avg" or "average" => Op.Avg,
                "abs" => Op.Abs,
                "round" => Op.Round,
                _ => throw new FormatException($"Unknown function “{name}”"),
            };
            int count = 0;
            if (!Take(')'))
            {
                do
                {
                    Expression();
                    count++;
                }
                while (Take(','));
                if (!Take(')')) throw new FormatException($"A “)” is missing after {name}");
            }
            if (count == 0) throw new FormatException($"{name} needs a value");
            if (op is Op.Abs or Op.Round)
            {
                if (count != 1) throw new FormatException($"{name} takes one value");
                Steps.Add(new Step(op, 0, 0));
            }
            else if (count > 1 || op == Op.Avg) Steps.Add(new Step(op, 0, count));
        }
    }
}

internal static class CreatorRange
{
    public static HudOption[] Options(string key = "range", double lo = 0, double hi = 100, string auto = "From the value") => new[]
    {
        HudOption.Choice(key, "Scale", "auto", new HudChoice("auto", auto), new HudChoice("custom", "My own")),
        HudOption.Number("lo", "Scale from", lo, -100000, 100000, 0.1),
        HudOption.Number("hi", "Scale to", hi, -100000, 100000, 0.1),
    };

    public static bool Custom(HudOptions o, string key = "range") => o.Choice(key) == "custom";

    public static (double Lo, double Hi) Of(HudOptions o, ValueSource s, HudView v)
    {
        double lo, hi;
        if (Custom(o)) { lo = o.Number("lo"); hi = o.Number("hi"); }
        else if (s.Id == "rpm" && v.Frame.Session.RedlineRpm is > 0 and var red) { lo = 0; hi = red; }
        else { lo = s.Lo; hi = s.Hi; }
        if (hi <= lo) hi = lo + 1;
        return (lo, hi);
    }

    public static double Fraction(double x, double lo, double hi) => hi > lo ? Math.Clamp((x - lo) / (hi - lo), 0, 1) : 0;
}

internal static class CreatorText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static bool HasTokens(string text) => text.Contains('{');

    public static readonly (string Id, string Label)[] Words =
    {
        ("driver", "Driver name"), ("team", "Team"), ("car", "Car"), ("number", "Car number"), ("class", "Class"),
        ("track", "Track"), ("session", "Session"), ("position", "Position"), ("classPosition", "Class position"),
        ("field", "Cars in the race"), ("classField", "Cars in my class"), ("lap", "Lap"), ("laps", "Laps in the race"),
        ("lapsLeft", "Laps left"), ("best", "Best lap"), ("last", "Last lap"), ("time", "Time left"),
    };

    public static (string Name, int? Decimals) Split(string token)
    {
        int colon = token.IndexOf(':');
        if (colon <= 0) return (token.Trim(), null);
        string name = token[..colon].Trim();
        return int.TryParse(token.AsSpan(colon + 1).Trim(), NumberStyles.Integer, Inv, out var d) && d is >= 0 and <= 3 ? (name, d) : (name, null);
    }

    public static string Expand(string template, HudView v, bool units = true)
    {
        var sb = new StringBuilder(template.Length + 16);
        int i = 0;
        while (i < template.Length)
        {
            char c = template[i];
            int close = c == '{' ? template.IndexOf('}', i + 1) : -1;
            if (close > i + 1 && Token(template.AsSpan(i + 1, close - i - 1).ToString(), v, units) is { } value)
            {
                sb.Append(value);
                i = close + 1;
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static string Num(int? n) => n is { } x && x > 0 ? x.ToString(Inv) : RaceFormat.Missing;

    public static string? Token(string token, HudView v, bool units = true)
    {
        var (name, decimals) = Split(token);
        var f = v.Frame;
        var me = f.Session.Player;
        switch (name.ToLowerInvariant())
        {
            case "driver": return me is { Name.Length: > 0 } ? me.Name : RaceFormat.Missing;
            case "team": return me is { TeamName.Length: > 0 } ? me.TeamName : RaceFormat.Missing;
            case "car": return me is { CarName.Length: > 0 } ? me.CarName : RaceFormat.Missing;
            case "number": return me is { CarNumber.Length: > 0 } ? "#" + me.CarNumber : RaceFormat.Missing;
            case "class": return me is not null && me.ClassLabel.Length > 0 ? me.ClassLabel : RaceFormat.Missing;
            case "track": return f.Session.TrackDisplayName.Length > 0 ? f.Session.TrackDisplayName : RaceFormat.Missing;
            case "session": return f.CurrentSession?.Name is { Length: > 0 } s ? s : RaceFormat.Missing;
            case "position":
            {
                int? pos = f.PlayerPosition is > 0 ? f.PlayerPosition : v.Race.StandingOf(f.PlayerCarIdx)?.Position;
                return Num(pos);
            }
            case "classposition":
            {
                int? pos = f.PlayerClassPosition is > 0 ? f.PlayerClassPosition : v.Race.StandingOf(f.PlayerCarIdx)?.ClassPosition;
                return Num(pos);
            }
            case "field": return Num(f.Session.Drivers.Count(d => d.Races));
            case "classfield":
            {
                int mine = FieldOrder.ClassOf(f, f.PlayerCarIdx);
                return Num(f.Session.Drivers.Count(d => d.Races && d.ClassId == mine));
            }
            case "lap": return Num(f.Lap);
            case "laps":
            {
                int? laps = f.CurrentSession?.Laps;
                return Num(laps is > 0 and < 32767 ? laps : f.SessionLapsTotal is > 0 and < 32767 ? f.SessionLapsTotal : null);
            }
            case "lapsleft": return v.Race.LapsToGo(f) is { } left ? Math.Ceiling(left).ToString(Inv) : RaceFormat.Missing;
            case "best": return RaceFormat.LapTime(f.LapBest);
            case "last": return RaceFormat.LapTime(f.LapLast);
            case "time": return RaceFormat.Clock(f.SessionTimeRemain is { } t && t < 1e6 ? t : null);
        }
        foreach (var s in HudElements.Sources)
            if (string.Equals(s.Id, name, StringComparison.OrdinalIgnoreCase))
            {
                var value = s.Get(v);
                string unit = value is null || !units ? "" : s.Unit?.Invoke(v) ?? "";
                return HudElements.Text(s, v, value, decimals) + (unit.Length > 0 && s.Format == ValueFormat.Number ? " " + unit : "");
            }
        return null;
    }
}

internal static class CreatorClock
{
    public static string TimeOfDay(double seconds, bool twelve, bool withSeconds)
    {
        long total = (long)Math.Floor(seconds) % 86400;
        if (total < 0) total += 86400;
        int h = (int)(total / 3600), m = (int)(total / 60 % 60), s = (int)(total % 60);
        var inv = CultureInfo.InvariantCulture;
        string tail = withSeconds ? ":" + s.ToString("00", inv) : "";
        if (!twelve) return h.ToString("00", inv) + ":" + m.ToString("00", inv) + tail;
        int h12 = h % 12 == 0 ? 12 : h % 12;
        return h12.ToString(inv) + ":" + m.ToString("00", inv) + tail + (h < 12 ? " AM" : " PM");
    }

    public static string Elapsed(double seconds, int decimals)
    {
        if (!double.IsFinite(seconds) || seconds < 0) seconds = 0;
        var inv = CultureInfo.InvariantCulture;
        double scale = Math.Pow(10, decimals);
        long ticks = (long)Math.Floor(seconds * scale);
        long whole = ticks / (long)scale;
        long h = whole / 3600, m = whole / 60 % 60, s = whole % 60;
        string main = h > 0 ? h.ToString(inv) + ":" + m.ToString("00", inv) + ":" + s.ToString("00", inv) : m.ToString(inv) + ":" + s.ToString("00", inv);
        if (decimals <= 0) return main;
        long frac = ticks % (long)scale;
        return main + "." + frac.ToString(new string('0', decimals), inv);
    }
}

internal sealed class DialPainter
{
    private readonly PointF[] _needle = new PointF[3];
    private string[] _labels = Array.Empty<string>();
    private (double Lo, double Hi, int N) _labelKey = (double.NaN, double.NaN, -1);

    public struct Spec
    {
        public float Start, Sweep;
        public int Ticks;
        public bool Numbers, Fill, Readout;
        public string Needle;
        public double Red, Frac, Lo, Hi;
        public bool HasValue;
        public string Text, Unit;
        public string? Label;
        public Color Tone, NeedleTone, TextTone;
    }

    private static readonly double[] Steps = { 1, 2, 2.5, 5 };

    public static (double Lo, double Hi) Nice(double lo, double hi, int ticks)
    {
        if (ticks < 2 || !(hi > lo) || !double.IsFinite(lo) || !double.IsFinite(hi)) return (lo, hi);
        double raw = (hi - lo) / (ticks - 1);
        double scale = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        for (int k = 0; k < 40; k++)
        {
            double step = Steps[k % Steps.Length] * scale * Math.Pow(10, k / Steps.Length);
            if (step < raw - 1e-9) continue;
            double start = Math.Floor(lo / step + 1e-9) * step;
            if (start + step * (ticks - 1) >= hi - 1e-9) return (start, start + step * (ticks - 1));
        }
        return (lo, hi);
    }

    public static (float Start, float Sweep) Angles(int start, int end)
    {
        float sweep = end - start;
        while (sweep <= 0) sweep += 360;
        return (start, Math.Clamp(sweep, 10, 360));
    }

    private static bool Covers(float start, float sweep, float angle)
    {
        float d = ((angle - start) % 360 + 360) % 360;
        return d <= sweep + 0.01f;
    }

    private static void Grow(ref float minX, ref float maxX, ref float minY, ref float maxY, float x, float y)
    {
        minX = MathF.Min(minX, x); maxX = MathF.Max(maxX, x);
        minY = MathF.Min(minY, y); maxY = MathF.Max(maxY, y);
    }

    private static PointF At(float cx, float cy, float angle, float r)
    {
        float a = angle * MathF.PI / 180;
        return new PointF(cx + MathF.Sin(a) * r, cy - MathF.Cos(a) * r);
    }

    public void Draw(HudPainter p, RectangleF box, in Spec d)
    {
        float minX = 0, maxX = 0, minY = 0, maxY = 0;
        var s0 = At(0, 0, d.Start, 1);
        var s1 = At(0, 0, d.Start + d.Sweep, 1);
        Grow(ref minX, ref maxX, ref minY, ref maxY, s0.X, s0.Y);
        Grow(ref minX, ref maxX, ref minY, ref maxY, s1.X, s1.Y);
        for (int k = 0; k < 4; k++)
            if (Covers(d.Start, d.Sweep, k * 90))
            {
                var c = At(0, 0, k * 90, 1);
                Grow(ref minX, ref maxX, ref minY, ref maxY, c.X, c.Y);
            }
        bool middle = Covers(d.Start, d.Sweep, 180);
        if (d.Readout && !middle)
        {
            Grow(ref minX, ref maxX, ref minY, ref maxY, -0.4f, d.Label is null ? 0.46f : 0.7f);
            Grow(ref minX, ref maxX, ref minY, ref maxY, 0.4f, 0.12f);
        }
        else Grow(ref minX, ref maxX, ref minY, ref maxY, 0.12f, 0.12f);
        Grow(ref minX, ref maxX, ref minY, ref maxY, -0.12f, -0.12f);
        float r = MathF.Min(box.Width / (maxX - minX), box.Height / (maxY - minY));
        if (r < 6) return;
        float cx = box.X + (box.Width - (maxX - minX) * r) / 2 - minX * r;
        float cy = box.Y + (box.Height - (maxY - minY) * r) / 2 - minY * r;
        float w = MathF.Max(2, r * 0.09f);
        float g0 = d.Start - 90;
        var arc = new RectangleF(cx - r + w / 2, cy - r + w / 2, (r - w / 2) * 2, (r - w / 2) * 2);
        double red = Math.Clamp(d.Red, 0, 1);
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        p.G.DrawArc(p.FlatPen(p.Raised(0.12), w), arc, g0, d.Sweep);
        if (red < 1) p.G.DrawArc(p.FlatPen(HudPalette.Alpha(p.P.Danger, 120), w), arc, g0 + (float)(d.Sweep * red), (float)(d.Sweep * (1 - red)));
        if (d.Fill && d.HasValue && d.Frac > 0.002)
        {
            double calm = Math.Min(d.Frac, red);
            if (calm > 0.002) p.G.DrawArc(p.FlatPen(d.Tone, w), arc, g0, (float)(d.Sweep * calm));
            if (d.Frac > red) p.G.DrawArc(p.FlatPen(p.P.Danger, w), arc, g0 + (float)(d.Sweep * red), (float)(d.Sweep * (d.Frac - red)));
        }
        int n = d.Ticks;
        if (n >= 2)
        {
            bool full = d.Sweep >= 359.5f;
            float outer = r - w - r * 0.03f, major = r * 0.11f, minor = r * 0.055f;
            float tw = MathF.Max(1, r * 0.022f);
            int steps = full ? n : n - 1;
            for (int i = 0; i < n; i++)
            {
                double at = (double)i / steps;
                float a = d.Start + (float)(d.Sweep * at);
                var c = red < 1 && at >= red - 0.0001 ? p.P.Danger : p.P.Muted;
                var o = At(cx, cy, a, outer);
                var q = At(cx, cy, a, outer - major);
                p.G.DrawLine(p.FlatPen(c, tw), o, q);
                if (r >= 46 && (i < n - 1 || full))
                {
                    double mid = (i + 0.5) / steps;
                    float b = d.Start + (float)(d.Sweep * mid);
                    p.G.DrawLine(p.FlatPen(red < 1 && mid >= red ? p.P.Danger : p.Raised(0.3), MathF.Max(1, tw * 0.7f)), At(cx, cy, b, outer), At(cx, cy, b, outer - minor));
                }
            }
            if (d.Numbers && r * 0.13f >= 6)
            {
                var labels = Labels(d.Lo, d.Hi, n, full);
                var font = p.Font(MathF.Round(r * 0.13f * 2) / 2, true);
                float lr = outer - major - r * 0.12f;
                for (int i = 0; i < n; i++)
                {
                    float a = d.Start + (float)(d.Sweep * i / steps);
                    var at = At(cx, cy, a, lr);
                    float lw = r * 0.42f, lh = font.Size * 1.6f;
                    p.Text(labels[i], font, red < 1 && (double)i / steps >= red - 0.0001 ? p.P.Danger : p.LabelColor, new RectangleF(at.X - lw / 2, at.Y - lh / 2, lw, lh), HAlign.Center, VAlign.Center, false);
                }
            }
        }
        if (d.HasValue && d.Needle != "none")
        {
            float a = d.Start + (float)(d.Sweep * d.Frac);
            var tip = At(cx, cy, a, r * 0.86f);
            switch (d.Needle)
            {
                case "dot":
                {
                    var dot = At(cx, cy, a, r - w / 2);
                    p.G.FillEllipse(p.Brush(d.NeedleTone), dot.X - w * 0.85f, dot.Y - w * 0.85f, w * 1.7f, w * 1.7f);
                    break;
                }
                case "arrow":
                {
                    float hw = MathF.Max(2, r * 0.055f);
                    var back = At(cx, cy, a + 180, r * 0.1f);
                    var side = At(0, 0, a + 90, hw);
                    _needle[0] = tip;
                    _needle[1] = new PointF(back.X + side.X, back.Y + side.Y);
                    _needle[2] = new PointF(back.X - side.X, back.Y - side.Y);
                    p.G.FillPolygon(p.Brush(d.NeedleTone), _needle);
                    p.G.FillEllipse(p.Brush(d.NeedleTone), cx - r * 0.075f, cy - r * 0.075f, r * 0.15f, r * 0.15f);
                    break;
                }
                default:
                {
                    var back = At(cx, cy, a + 180, r * 0.12f);
                    p.G.DrawLine(p.Pen(d.NeedleTone, MathF.Max(1.5f, r * 0.035f)), back, tip);
                    p.G.FillEllipse(p.Brush(d.NeedleTone), cx - r * 0.07f, cy - r * 0.07f, r * 0.14f, r * 0.14f);
                    break;
                }
            }
        }
        p.G.Restore(state);
        if (!d.Readout) return;
        float numberTop = middle ? -0.03f : 0.13f, labelTop = middle ? 0.27f : 0.45f;
        if (middle && d.Label is null) numberTop = 0.08f;
        var number = new RectangleF(cx - r * 0.4f, cy + r * numberTop, r * 0.8f, r * 0.3f);
        ValueElement.Number(p, d.Text, d.Unit, d.TextTone, number, HAlign.Center, 0.9f);
        if (d.Label is { } label)
        {
            var lb = new RectangleF(cx - r * 0.3f, cy + r * labelTop, r * 0.6f, r * 0.18f);
            p.Text(label, HudElements.Fit(p, lb, 0.72f, true, 14), p.LabelColor, lb, HAlign.Center);
        }
    }

    private string[] Labels(double lo, double hi, int n, bool full)
    {
        if (_labelKey == (lo, hi, n)) return _labels;
        _labelKey = (lo, hi, n);
        _labels = new string[n];
        int steps = full ? n : n - 1;
        bool thousands = Math.Max(Math.Abs(lo), Math.Abs(hi)) >= 1000;
        double span = hi - lo;
        for (int i = 0; i < n; i++)
        {
            double x = lo + span * i / steps;
            if (thousands) x /= 1000;
            string format = thousands ? "0.#" : span / steps < 1 ? "0.#" : "0";
            _labels[i] = (x < 0 ? "−" : "") + Math.Abs(x).ToString(format, CultureInfo.InvariantCulture);
        }
        return _labels;
    }
}

internal sealed class BarPainter
{
    private readonly PointF[] _quad = new PointF[4];

    public Color? Empty { get; set; }

    public static Color Zone(HudPainter p, double at, double yellow, double red) => at >= red ? p.P.Danger : at >= yellow ? p.P.Warn : p.P.Good;

    public void Draw(HudPainter p, RectangleF r, string dir, double frac, bool has, int segments, string caps, string colors, double yellow, double red, Color tone)
    {
        bool vertical = dir is "up" or "down";
        float len = vertical ? r.Height : r.Width, thick = vertical ? r.Width : r.Height;
        if (len < 2 || thick < 1) return;
        double from = 0, to = has ? Math.Clamp(frac, 0, 1) : 0;
        if (dir == "center")
        {
            from = Math.Min(0.5, to);
            to = has ? Math.Max(0.5, Math.Clamp(frac, 0, 1)) : 0.5;
        }
        var level = colors == "level" ? Zone(p, dir == "center" ? Math.Abs(frac - 0.5) * 2 : frac, yellow, red) : tone;
        var state = p.G.Save();
        if (caps != "square") p.G.SmoothingMode = SmoothingMode.AntiAlias;
        if (segments <= 0)
        {
            Piece(p, r, dir, 0, 1, Empty ?? p.Sunken(0.3), caps, thick);
            if (to > from)
            {
                if (colors == "stops")
                {
                    Lit(p, r, dir, from, Math.Min(to, yellow), p.P.Good, caps, thick);
                    Lit(p, r, dir, Math.Max(from, yellow), Math.Min(to, red), p.P.Warn, caps, thick);
                    Lit(p, r, dir, Math.Max(from, red), to, p.P.Danger, caps, thick);
                }
                else Piece(p, r, dir, from, to, level, caps, thick);
            }
            if (dir == "center")
            {
                float mid = vertical ? r.Y + r.Height / 2 : r.X + r.Width / 2;
                if (vertical) p.Line(r.Left - 1, mid, r.Right + 1, mid, p.P.Heading, 1);
                else p.Line(mid, r.Top - 1, mid, r.Bottom + 1, p.P.Heading, 1);
            }
        }
        else
        {
            int n = segments;
            float gap = MathF.Max(1, len / n * 0.18f);
            double share = 1.0 / n, gapShare = gap / len;
            for (int i = 0; i < n; i++)
            {
                double a = i * share + (i > 0 ? gapShare / 2 : 0), b = (i + 1) * share - (i < n - 1 ? gapShare / 2 : 0);
                double mid = (i + 0.5) * share;
                bool lit = has && mid >= from && mid <= to;
                var c = !lit ? Empty ?? p.Raised(0.1) : colors == "stops" ? Zone(p, mid, yellow, red) : level;
                Piece(p, r, dir, a, b, c, caps, thick);
            }
        }
        p.G.Restore(state);
    }

    private void Lit(HudPainter p, RectangleF r, string dir, double a, double b, Color c, string caps, float thick)
    {
        if (b > a) Piece(p, r, dir, a, b, c, caps, thick);
    }

    private void Piece(HudPainter p, RectangleF r, string dir, double a, double b, Color c, string caps, float thick)
    {
        float t0 = (float)a, t1 = (float)b;
        RectangleF piece = dir switch
        {
            "left" => RectangleF.FromLTRB(r.Right - t1 * r.Width, r.Top, r.Right - t0 * r.Width, r.Bottom),
            "up" => RectangleF.FromLTRB(r.Left, r.Bottom - t1 * r.Height, r.Right, r.Bottom - t0 * r.Height),
            "down" => RectangleF.FromLTRB(r.Left, r.Top + t0 * r.Height, r.Right, r.Top + t1 * r.Height),
            _ => RectangleF.FromLTRB(r.Left + t0 * r.Width, r.Top, r.Left + t1 * r.Width, r.Bottom),
        };
        if (piece.Width <= 0.2f || piece.Height <= 0.2f) return;
        switch (caps)
        {
            case "round":
                p.Fill(piece, c, MathF.Min(thick, MathF.Min(piece.Width, piece.Height)) / 2);
                break;
            case "slant":
            {
                bool vertical = dir is "up" or "down";
                float sh = MathF.Min(thick * 0.45f, (vertical ? piece.Height : piece.Width) * 0.9f);
                if (vertical)
                {
                    _quad[0] = new PointF(piece.Left, piece.Top + sh);
                    _quad[1] = new PointF(piece.Right, piece.Top);
                    _quad[2] = new PointF(piece.Right, piece.Bottom - sh);
                    _quad[3] = new PointF(piece.Left, piece.Bottom);
                }
                else
                {
                    _quad[0] = new PointF(piece.Left + sh, piece.Top);
                    _quad[1] = new PointF(piece.Right, piece.Top);
                    _quad[2] = new PointF(piece.Right - sh, piece.Bottom);
                    _quad[3] = new PointF(piece.Left, piece.Bottom);
                }
                p.G.FillPolygon(p.Brush(c), _quad);
                break;
            }
            default:
                p.Fill(piece, c);
                break;
        }
    }
}

internal sealed class IconPainter
{
    private readonly PointF[] _p3 = new PointF[3], _p4 = new PointF[4], _p7 = new PointF[7];

    public static readonly HudChoice[] Icons =
    {
        new("fuel", "Fuel can"), new("snow", "Snowflake"), new("wrench", "Wrench"), new("warning", "Warning"), new("flag", "Flag"),
        new("drop", "Rain drop"), new("temp", "Thermometer"), new("tire", "Tire"), new("battery", "Battery"), new("clock", "Clock"), new("bolt", "Lightning"),
    };

    private static PointF P(RectangleF s, float x, float y) => new(s.X + x * s.Width, s.Y + y * s.Height);


    public void Draw(HudPainter p, RectangleF box, string icon, Color c)
    {
        float size = MathF.Min(box.Width, box.Height);
        if (size < 4) return;
        var s = new RectangleF(box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size);
        float u = size;
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        var on = HudPalette.On(c);
        switch (icon)
        {
            case "snow":
            {
                var pen = p.Pen(c, MathF.Max(1.5f, u * 0.08f));
                var branch = p.Pen(c, MathF.Max(1.2f, u * 0.06f));
                var mid = P(s, 0.5f, 0.5f);
                for (int k = 0; k < 6; k++)
                {
                    float a = k * 60 * MathF.PI / 180;
                    float dx = MathF.Sin(a), dy = -MathF.Cos(a);
                    var end = new PointF(mid.X + dx * u * 0.42f, mid.Y + dy * u * 0.42f);
                    p.G.DrawLine(pen, mid, end);
                    var at = new PointF(mid.X + dx * u * 0.28f, mid.Y + dy * u * 0.28f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float b = a + side * 0.75f;
                        p.G.DrawLine(branch, at, new PointF(at.X + MathF.Sin(b) * u * 0.13f, at.Y - MathF.Cos(b) * u * 0.13f));
                    }
                }
                break;
            }
            case "wrench":
            {
                p.G.DrawLine(p.Pen(c, u * 0.15f), P(s, 0.2f, 0.82f), P(s, 0.58f, 0.44f));
                var head = new RectangleF(s.X + u * 0.5f, s.Y + u * 0.12f, u * 0.34f, u * 0.34f);
                p.G.DrawArc(p.FlatPen(c, u * 0.12f), head, 75, 290);
                break;
            }
            case "warning":
            {
                _p3[0] = P(s, 0.5f, 0.08f); _p3[1] = P(s, 0.95f, 0.9f); _p3[2] = P(s, 0.05f, 0.9f);
                p.G.FillPolygon(p.Brush(c), _p3);
                p.G.DrawLine(p.Pen(on, MathF.Max(1.5f, u * 0.09f)), P(s, 0.5f, 0.36f), P(s, 0.5f, 0.6f));
                p.G.FillEllipse(p.Brush(on), s.X + u * 0.45f, s.Y + u * 0.7f, u * 0.1f, u * 0.1f);
                break;
            }
            case "flag":
            {
                p.G.DrawLine(p.Pen(c, MathF.Max(1.5f, u * 0.07f)), P(s, 0.22f, 0.1f), P(s, 0.22f, 0.92f));
                _p4[0] = P(s, 0.24f, 0.12f); _p4[1] = P(s, 0.85f, 0.18f); _p4[2] = P(s, 0.8f, 0.5f); _p4[3] = P(s, 0.24f, 0.54f);
                p.G.FillPolygon(p.Brush(c), _p4);
                break;
            }
            case "drop":
            {
                p.G.FillEllipse(p.Brush(c), s.X + u * 0.24f, s.Y + u * 0.4f, u * 0.52f, u * 0.52f);
                _p3[0] = P(s, 0.5f, 0.06f); _p3[1] = P(s, 0.74f, 0.58f); _p3[2] = P(s, 0.26f, 0.58f);
                p.G.FillPolygon(p.Brush(c), _p3);
                break;
            }
            case "temp":
            {
                var stem = new RectangleF(s.X + u * 0.41f, s.Y + u * 0.08f, u * 0.18f, u * 0.62f);
                p.Outline(stem, c, MathF.Max(1, u * 0.05f), u * 0.09f);
                p.Fill(new RectangleF(stem.X + u * 0.05f, s.Y + u * 0.36f, u * 0.08f, u * 0.4f), c, u * 0.04f);
                p.G.FillEllipse(p.Brush(c), s.X + u * 0.33f, s.Y + u * 0.64f, u * 0.34f, u * 0.34f);
                break;
            }
            case "tire":
            {
                float w = u * 0.17f;
                p.G.DrawEllipse(p.FlatPen(c, w), s.X + u * 0.08f + w / 2, s.Y + u * 0.08f + w / 2, u * 0.84f - w, u * 0.84f - w);
                p.G.FillEllipse(p.Brush(c), s.X + u * 0.42f, s.Y + u * 0.42f, u * 0.16f, u * 0.16f);
                break;
            }
            case "battery":
            {
                var body = new RectangleF(s.X + u * 0.08f, s.Y + u * 0.3f, u * 0.74f, u * 0.4f);
                p.Outline(body, c, MathF.Max(1.2f, u * 0.06f), u * 0.05f);
                p.Fill(new RectangleF(body.Right, s.Y + u * 0.42f, u * 0.08f, u * 0.16f), c, 1);
                p.Fill(new RectangleF(body.X + u * 0.08f, body.Y + u * 0.08f, body.Width * 0.55f, body.Height - u * 0.16f), c, 1);
                break;
            }
            case "clock":
            {
                float w = MathF.Max(1.5f, u * 0.08f);
                p.G.DrawEllipse(p.FlatPen(c, w), s.X + u * 0.1f, s.Y + u * 0.1f, u * 0.8f, u * 0.8f);
                p.G.DrawLine(p.Pen(c, w), P(s, 0.5f, 0.5f), P(s, 0.5f, 0.24f));
                p.G.DrawLine(p.Pen(c, w), P(s, 0.5f, 0.5f), P(s, 0.68f, 0.6f));
                break;
            }
            case "bolt":
            {
                _p7[0] = P(s, 0.6f, 0.04f); _p7[1] = P(s, 0.2f, 0.56f); _p7[2] = P(s, 0.46f, 0.56f); _p7[3] = P(s, 0.36f, 0.96f);
                _p7[4] = P(s, 0.8f, 0.42f); _p7[5] = P(s, 0.54f, 0.42f); _p7[6] = P(s, 0.66f, 0.04f);
                p.G.FillPolygon(p.Brush(c), _p7);
                break;
            }
            default:
            {
                var body = new RectangleF(s.X + u * 0.16f, s.Y + u * 0.26f, u * 0.54f, u * 0.68f);
                p.Fill(body, c, u * 0.08f);
                p.Outline(new RectangleF(s.X + u * 0.24f, s.Y + u * 0.08f, u * 0.3f, u * 0.16f), c, MathF.Max(1.2f, u * 0.06f), u * 0.04f);
                p.G.DrawLine(p.Pen(c, MathF.Max(1.5f, u * 0.09f)), P(s, 0.7f, 0.44f), P(s, 0.86f, 0.2f));
                p.Fill(new RectangleF(body.X + u * 0.12f, body.Y + u * 0.14f, u * 0.3f, u * 0.08f), on, 1);
                break;
            }
        }
        p.G.Restore(state);
    }
}

internal static class CreatorImages
{
    private const long MostBytes = 20 * 1024 * 1024;
    private const int MostSide = 2048;
    private static readonly object Gate = new();
    private static readonly Dictionary<string, (DateTime Stamp, long CheckedAt, Image? Image)> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Image? Get(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        long now = Environment.TickCount64;
        lock (Gate)
        {
            if (Cache.TryGetValue(path, out var known) && now - known.CheckedAt < 2000) return known.Image;
            DateTime stamp = DateTime.MinValue;
            try { if (File.Exists(path)) stamp = File.GetLastWriteTimeUtc(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            if (known.Image is not null && known.Stamp == stamp)
            {
                Cache[path] = (stamp, now, known.Image);
                return known.Image;
            }
            known.Image?.Dispose();
            var image = stamp == DateTime.MinValue ? null : Load(path);
            if (Cache.Count > 16 && !Cache.ContainsKey(path))
            {
                foreach (var entry in Cache.Values) entry.Image?.Dispose();
                Cache.Clear();
            }
            Cache[path] = (stamp, now, image);
            return image;
        }
    }

    private static Image? Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MostBytes) return null;
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            using var loaded = Image.FromStream(stream);
            float scale = Math.Min(1f, (float)MostSide / Math.Max(loaded.Width, loaded.Height));
            int w = Math.Max(1, (int)Math.Round(loaded.Width * scale)), h = Math.Max(1, (int)Math.Round(loaded.Height * scale));
            var copy = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(copy);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(loaded, new Rectangle(0, 0, w, h));
            return copy;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or ExternalException or UnauthorizedAccessException or OutOfMemoryException or NotSupportedException)
        {
            App.LogError(ex);
            return null;
        }
    }
}

internal static class CreatorParts
{
    private static OptionSetting O(string key, Func<HudOptions, bool>? when = null) => new(key) { ShowIf = when };

    private static HudEditorDef Editor(params HudSetting[] settings) =>
        new() { Groups = new[] { new HudGroup("main", null, HudTab.Layout, true, settings) } };

    private static HudOption[] Join(params object[] parts)
    {
        var list = new List<HudOption>();
        foreach (var part in parts)
            if (part is HudOption o) list.Add(o);
            else if (part is IEnumerable<HudOption> many) list.AddRange(many);
        return list.ToArray();
    }

    private static HudWidgetDef Def(string kind, string name, string description, double w, double h, double minW, double minH, Func<HudWidget> create, HudEditorDef? editor, params object[] options) =>
        HudElements.Def(kind, name, description, w, h, minW, minH, create, Join(options)) with { Editor = editor };

    private static HudOption Rule(string value = "below") => HudOption.Choice("op", "Turns on when", value, new HudChoice("below", "Below the limit"), new HudChoice("above", "Above the limit"));

    private static readonly Func<HudOptions, bool> CustomScale = o => CreatorRange.Custom(o);

    public static HudChoice[] FillChoices => new[] { new HudChoice("panel", "Panel shade") }.Concat(HudElements.Tones.Skip(1)).ToArray();

    public static HudWidgetDef Panel => Def("panel", "Panel", "A box or shape behind other parts", 140, 80, 10, 10, () => new PanelElement(),
        Editor(O("shape"), O("fill"), O("shade", o => o.Choice("fill") == "panel"), O("opacity"), O("round", o => o.Choice("shape") == "box"), O("mirror", o => o.Choice("shape") is "slant" or "chevron"), O("edge"), O("edgeTone", o => o.Bool("edge"))),
        HudOption.Int("shade", "Shade", 8, 0, 40, "%"),
        HudOption.Int("round", "Corners", 6, 0, 30, "PX"),
        HudOption.Bool("edge", "Border", false),
        HudOption.Choice("shape", "Shape", "box", new HudChoice("box", "Rectangle"), new HudChoice("circle", "Circle"), new HudChoice("hexagon", "Hexagon"), new HudChoice("slant", "Slanted"), new HudChoice("chevron", "Chevron")),
        HudOption.Choice("fill", "Fill", "panel", FillChoices),
        HudOption.Int("opacity", "Opacity", 100, 0, 100, "%"),
        HudOption.Bool("mirror", "Mirror", false),
        HudElements.ToneOption("edgeTone", "Border color"));

    public static HudWidgetDef Line => Def("line", "Line", "A thin divider, straight or slanted, solid or dashed", 140, 8, 6, 2, () => new LineElement(),
        null,
        HudElements.ToneOption(),
        HudOption.Choice("dash", "Line", "solid", new HudChoice("solid", "Solid"), new HudChoice("dashed", "Dashed"), new HudChoice("dotted", "Dotted")),
        HudOption.Choice("slant", "Direction", "straight", new HudChoice("straight", "Straight"), new HudChoice("up", "Slanted up"), new HudChoice("down", "Slanted down")),
        HudOption.Int("width", "Thickness", 1, 1, 8, "PX"));

    private const string PictureFilter = "Pictures (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif";

    private static readonly Func<HudOptions, bool> Swaps = o => o.Choice("swap") == "value";

    private static IEnumerable<HudSetting> SwapSettings()
    {
        for (int i = 0; i < CreatorPictures.Most; i++)
        {
            int n = i + 1;
            yield return O(CreatorPictures.FromKeys[i], o => Swaps(o) && o.Int("swaps") >= n);
            yield return O(CreatorPictures.FileKeys[i], o => Swaps(o) && o.Int("swaps") >= n);
        }
    }

    private static IEnumerable<HudOption> SwapOptions()
    {
        for (int i = 0; i < CreatorPictures.Most; i++)
        {
            string n = (i + 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
            yield return HudOption.Number(CreatorPictures.FromKeys[i], "Picture " + n + " from", i + 1, -100000, 100000, 0.1, help: i == 0 ? "Gears: 1 is first gear, 0 neutral, -1 reverse" : null);
            yield return HudOption.File(CreatorPictures.FileKeys[i], "Picture " + n, PictureFilter);
        }
    }

    public static HudWidgetDef Image => Def("image", "Picture", "Your own picture: a team logo, sponsor or number plate, or one picture per gear. It stays on this PC", 120, 80, 16, 16, () => new ImageElement(),
        new HudEditorDef
        {
            Groups = new[]
            {
                new HudGroup("main", null, HudTab.Layout, true, new HudSetting[] { O(CreatorFields.FileKey), O("fit"), O("opacity") }),
                new HudGroup("swap", "Change with a value", HudTab.Layout, true,
                    new HudSetting[] { O("swap"), O("swapSrc", Swaps), O("swaps", Swaps) }.Concat(SwapSettings()).ToArray()),
            },
        },
        HudOption.File(CreatorFields.FileKey, "Picture", PictureFilter, "Stays on this PC; the widget reads it from where it is"),
        HudOption.Choice("fit", "Fit", "fit", new HudChoice("fit", "Fit inside"), new HudChoice("fill", "Fill and crop"), new HudChoice("stretch", "Stretch")),
        HudOption.Int("opacity", "Opacity", 100, 10, 100, "%"),
        HudOption.Choice("swap", "Pictures", "one", new HudChoice("one", "Always this one"), new HudChoice("value", "Switch by a value")),
        HudElements.SourceOption("gear", "swapSrc", "Value"),
        HudOption.Int("swaps", "More pictures", 2, 1, CreatorPictures.Most, help: "The first picture shows below the first switch point"),
        SwapOptions());

    public static HudWidgetDef Clock => Def("clock", "Clock", "Session time left, the time of day or the time in the sim", 110, 40, 70, 26, () => new ClockElement(),
        Editor(O("show"), O("hours", o => o.Choice("show") != "left"), O("seconds", o => o.Choice("show") != "left")),
        HudOption.Choice("show", "Shows", "left", new HudChoice("left", "Time left"), new HudChoice("real", "Time of day"), new HudChoice("sim", "Time in the sim"), new HudChoice("both", "Time of day and in the sim")),
        HudOption.Choice("hours", "Hours", "auto", new HudChoice("auto", "Like Windows"), new HudChoice("12", "12 hour"), new HudChoice("24", "24 hour")),
        HudOption.Bool("seconds", "Seconds", false));

    public static HudWidgetDef Stopwatch => Def("stopwatch", "Stopwatch", "A timer you start, stop and reset with keybinds (set them under Keybinds) or a click", 130, 50, 80, 26, () => new StopwatchElement(),
        null,
        HudOption.Choice("auto", "Runs", "keys", new HudChoice("keys", "When I start it"), new HudChoice("pits", "While out of the pits")),
        HudOption.Int("dec", "Decimals", 1, 0, 2),
        HudOption.Bool("label", "Label", true),
        HudElements.ToneOption());

    public static HudWidgetDef Countdown => Def("countdown", "Countdown", "Counts down to the end, the pit window, the start, a lap or a race time", 140, 50, 80, 26, () => new CountdownElement(),
        Editor(O("to"), O("lap", o => o.Choice("to") == "lap"), O("minutes", o => o.Choice("to") == "time"), O("label"), O("tone")),
        HudOption.Choice("to", "Counts down to", "end", new HudChoice("end", "End of the session"), new HudChoice("window", "Pit window opens"), new HudChoice("start", "Race start"), new HudChoice("lap", "A lap"), new HudChoice("time", "A race time")),
        HudOption.Int("lap", "Lap", 10, 1, 999),
        HudOption.Int("minutes", "Race time", 30, 1, 1440, "MIN"),
        HudOption.Bool("label", "Label", true),
        HudElements.ToneOption());

    public static HudWidgetDef Target => Def("target", "Target", "How far a value is from your goal, green on target and red off it", 180, 50, 100, 26, () => new TargetElement(),
        Editor(O("src"), O("goal"), O("better"), O("close"), O("look"), O("range", o => o.Choice("look") == "bar"), O("label")),
        HudElements.SourceOption("lapLast"),
        HudOption.Number("goal", "Goal", 90, -100000, 100000, 0.01, help: "Lap times in seconds"),
        HudOption.Choice("better", "Better is", "lower", new HudChoice("lower", "Lower"), new HudChoice("higher", "Higher")),
        HudOption.Number("close", "Close enough", 0.2, 0, 10000, 0.01, help: "Yellow while this close on the wrong side"),
        HudOption.Choice("look", "Look", "number", new HudChoice("number", "Numbers"), new HudChoice("bar", "Bar from the goal")),
        HudOption.Number("range", "Full bar", 1, 0.01, 100000, 0.01),
        HudOption.Bool("label", "Label", true));

    public static readonly HudChoice[] GhostChoices =
    {
        new("speed", "Speed"), new("gear", "Gear"), new("throttle", "Throttle"), new("brake", "Brake"), new("rpm", "RPM"), new("steering", "Steering"),
        new("latG", "Lateral G"), new("longG", "Braking / accel G"),
    };

    public static HudWidgetDef Ghost => Def("ghost", "Ghost value", "A value next to what it was at this spot on your best lap", 180, 50, 110, 30, () => new GhostElement(),
        null,
        HudOption.Choice("src", "Shows", "speed", GhostChoices),
        HudOption.Choice("look", "Look", "side", new HudChoice("side", "Side by side"), new HudChoice("stack", "Stacked")),
        HudOption.Bool("diff", "Difference", true),
        HudOption.Bool("label", "Label", true));

    public static HudWidgetDef Badge => Def("badge", "Car badge", "Car number, class, maker logo and license in one row", 220, 34, 60, 18, () => new BadgeElement(),
        null,
        HudOption.Choice("car", "Car", "me", new HudChoice("me", "My car"), new HudChoice("ahead", "Car ahead"), new HudChoice("behind", "Car behind"), new HudChoice("leader", "Class leader")),
        HudOption.Bool("number", "Number plate", true),
        HudOption.Bool("cls", "Class", true),
        HudOption.Bool("logo", "Car logo", true),
        HudOption.Bool("license", "License", true));

    public static HudWidgetDef Ticker => Def("ticker", "Ticker", "A scrolling line of standings, nearby cars, alerts or your own message", 320, 28, 80, 16, () => new TickerElement(),
        null,
        HudOption.Choice("show", "Shows", "standings", new HudChoice("standings", "Standings in my class"), new HudChoice("around", "Cars around me"), new HudChoice("alerts", "Race alerts"), new HudChoice("text", "My message")),
        HudOption.Int("speed", "Speed", 40, 10, 200, "PX/S"),
        HudElements.ToneOption());

    public static HudWidgetDef[] Builders => new[]
    {
        Def("gauge", "Gauge", "A round gauge for any value: your own angles, ticks, needle, red zone and readout", 140, 140, 50, 50, () => new GaugeElement(),
            Editor(O("src"), O("start"), O("end"), O("ticks"), O("numbers", o => o.Int("ticks") >= 2), O("needle"), O("fill"), O("red"), O("readout"), O("tone"), O("arcColor", o => o.Bool("fill")), O("needleTone", o => o.Choice("needle") != "none"),
                O("range"), O("lo", CustomScale), O("hi", CustomScale)),
            HudElements.SourceOption("rpm"),
            HudOption.Int("start", "Start angle", -135, -360, 360, "°", "0 is straight up, counted clockwise"),
            HudOption.Int("end", "End angle", 135, -360, 360, "°"),
            HudOption.Int("ticks", "Ticks", 10, 0, 24),
            HudOption.Bool("numbers", "Tick numbers", true),
            HudOption.Choice("needle", "Needle", "line", new HudChoice("line", "Line"), new HudChoice("arrow", "Arrow"), new HudChoice("dot", "Dot on the ring"), new HudChoice("none", "No needle")),
            HudOption.Bool("fill", "Fill the ring", true),
            HudOption.Int("red", "Red zone from", 85, 0, 100, "%", "Part of the scale drawn red; 100 for none"),
            HudOption.Choice("readout", "Middle", "both", new HudChoice("both", "Value and name"), new HudChoice("value", "Value"), new HudChoice("none", "Nothing")),
            HudElements.ToneOption(),
            HudElements.ToneOption("needleTone", "Needle color"),
            HudOption.Color("arcColor", "Own ring color", "Used instead of the color above; night mode keeps its one color"),
            CreatorRange.Options(hi: 9000)),
        Def("bar", "Bar", "Any value as a bar: its direction, segments, ends and colors along it", 200, 44, 24, 12, () => new BarElement(),
            Editor(O("src"), O("dir"), O("segments"), O("caps"), O("colors"), O("stop1", o => o.Choice("colors") != "one"), O("stop2", o => o.Choice("colors") != "one"), O("tone", o => o.Choice("colors") == "one"),
                O("fillColor", o => o.Choice("colors") == "one"), O("emptyColor"),
                O("number"), O("label"), O("range"), O("lo", CustomScale), O("hi", CustomScale)),
            HudElements.SourceOption("throttle"),
            HudOption.Choice("dir", "Fills", "right", new HudChoice("right", "To the right"), new HudChoice("left", "To the left"), new HudChoice("up", "Up"), new HudChoice("down", "Down"), new HudChoice("center", "From the center")),
            HudOption.Int("segments", "Segments", 0, 0, 40, help: "0 for a smooth bar"),
            HudOption.Choice("caps", "Ends", "square", new HudChoice("square", "Square"), new HudChoice("round", "Round"), new HudChoice("slant", "Slanted")),
            HudOption.Choice("colors", "Colors", "one", new HudChoice("one", "One color"), new HudChoice("stops", "Green, yellow, red along the bar"), new HudChoice("level", "Whole bar by its level")),
            HudOption.Int("stop1", "Yellow from", 60, 0, 100, "%"),
            HudOption.Int("stop2", "Red from", 85, 0, 100, "%"),
            HudElements.ToneOption(),
            HudOption.Bool("number", "Number", true),
            HudOption.Bool("label", "Label", true),
            HudOption.Color("fillColor", "Own fill color", "Used instead of the color above; night mode keeps its one color"),
            HudOption.Color("emptyColor", "Own empty color", "The part of the bar that isn't filled"),
            CreatorRange.Options()),
        Def("formula", "Formula", "Your own value worked out from others, like fuelLaps - lapsLeft", 160, 56, 60, 26, () => new FormulaElement(),
            Editor(O("look"), O("format"), O("dec", o => o.Choice("format") != "laptime"), O("label"), O("tone"), O("lo", o => o.Choice("look") != "number"), O("hi", o => o.Choice("look") != "number")),
            HudOption.Choice("look", "Look", "number", new HudChoice("number", "Number"), new HudChoice("bar", "Bar"), new HudChoice("gauge", "Gauge")),
            HudOption.Choice("format", "Shown as", "number", new HudChoice("number", "Number"), new HudChoice("laptime", "Lap time"), new HudChoice("delta", "Plus or minus")),
            HudOption.Int("dec", "Decimals", 1, 0, 3),
            HudOption.Bool("label", "Show the formula", true),
            HudElements.ToneOption(),
            HudOption.Number("lo", "Scale from", 0, -100000, 100000, 0.1),
            HudOption.Number("hi", "Scale to", 10, -100000, 100000, 0.1)),
        Def("record", "Min / max / average", "The lowest, highest and average of a value over the stint or session", 220, 50, 70, 26, () => new RecordElement(),
            null,
            HudElements.SourceOption("speed"),
            HudOption.Choice("show", "Shows", "all", new HudChoice("all", "Lowest, average, highest"), new HudChoice("max", "Highest"), new HudChoice("min", "Lowest"), new HudChoice("avg", "Average")),
            HudOption.Choice("over", "Over", "stint", new HudChoice("stint", "This stint"), new HudChoice("session", "This session"), new HudChoice("reset", "Until I reset it")),
            HudOption.Bool("label", "Label", true)),
        Def("plot", "Graph", "One or two values over time as lines, with your own time and scale", 240, 80, 100, 40, () => new PlotElement(),
            Editor(O("src"), O("src2"), O("seconds"), O("range"), O("lo", CustomScale), O("hi", CustomScale), O("labels"), O("grid"), O("tone"), O("tone2", o => o.Choice("src2") != "none")),
            HudElements.SourceOption("speed"),
            HudOption.Choice("src2", "Second line", "none", new[] { new HudChoice("none", "Nothing") }.Concat(HudElements.Sources.Select(s => new HudChoice(s.Id, s.Label, null, s.Group))).ToArray()),
            HudOption.Int("seconds", "Time shown", 30, 5, 600, Units.S),
            HudOption.Choice("range", "Scale", "auto", new HudChoice("auto", "Each value's own range"), new HudChoice("fit", "Fit the lines"), new HudChoice("custom", "My own")),
            HudOption.Number("lo", "Scale from", 0, -100000, 100000, 0.1),
            HudOption.Number("hi", "Scale to", 100, -100000, 100000, 0.1),
            HudOption.Bool("labels", "Values", true),
            HudOption.Bool("grid", "Grid", true),
            HudElements.ToneOption(),
            HudElements.ToneOption("tone2", "Second line color")),
        Def("lapchart", "Lap chart", "A value along the lap, over your best or last lap", 260, 90, 120, 44, () => new LapChartElement(),
            Editor(O("src"), O("against"), O("range"), O("lo", CustomScale), O("hi", CustomScale), O("labels"), O("grid")),
            HudElements.SourceOption("speed"),
            HudOption.Choice("against", "Against", "best", new HudChoice("best", "My best lap"), new HudChoice("last", "My last lap")),
            HudOption.Choice("range", "Scale", "fit", new HudChoice("fit", "Fit the lines"), new HudChoice("auto", "The value's range"), new HudChoice("custom", "My own")),
            HudOption.Number("lo", "Scale from", 0, -100000, 100000, 0.1),
            HudOption.Number("hi", "Scale to", 100, -100000, 100000, 0.1),
            HudOption.Bool("labels", "Key", true),
            HudOption.Bool("grid", "Grid", true)),
        Def("histogram", "Histogram", "How often a value sits in each range: RPM at the shift, brake peaks, lap times", 220, 90, 100, 44, () => new HistogramElement(),
            Editor(O("src"), O("when"), O("bins"), O("range"), O("lo", CustomScale), O("hi", CustomScale), O("counts"), O("label"), O("tone")),
            HudElements.SourceOption("rpm"),
            HudOption.Choice("when", "Counts", "shift", new HudChoice("always", "All the time"), new HudChoice("shift", "At each upshift"), new HudChoice("brake", "Peak of each braking"), new HudChoice("lap", "At each lap end")),
            HudOption.Int("bins", "Bars", 12, 4, 30),
            HudOption.Choice("range", "Scale", "fit", new HudChoice("fit", "Fit what's counted"), new HudChoice("auto", "The value's range"), new HudChoice("custom", "My own")),
            HudOption.Number("lo", "Scale from", 0, -100000, 100000, 0.1),
            HudOption.Number("hi", "Scale to", 100, -100000, 100000, 0.1),
            HudOption.Bool("counts", "Counts on the bars", false),
            HudOption.Bool("label", "Label", true),
            HudElements.ToneOption()),
        Def("icon", "Warning icon", "An icon that shows when a rule is true: low fuel, a cold track, damage", 40, 40, 14, 14, () => new IconElement(),
            Editor(O("icon"), O("when"), O("src", o => o.Choice("when") == "value"), O("op", o => o.Choice("when") == "value"), O("limit", o => o.Choice("when") == "value"), O("tone"), O("blink"), O("dim")),
            HudOption.Choice("icon", "Icon", "fuel", IconPainter.Icons),
            HudOption.Choice("when", "Shows when", "value", new HudChoice("value", "A value…"), new HudChoice("repair", "Damaged (meatball flag)"), new HudChoice("engine", "Engine warning"), new HudChoice("limiter", "Pit limiter on"),
                new HudChoice("yellow", "Yellow flag"), new HudChoice("wet", "Track is wet"), new HudChoice("pits", "In the pits")),
            HudElements.SourceOption("fuelLaps", label: "Value"),
            Rule(),
            HudOption.Number("limit", "Limit", 2, -100000, 100000, 0.1),
            HudElements.ToneOption(),
            HudOption.Bool("blink", "Blink", false),
            HudOption.Bool("dim", "Faded while off", false)),
        Def("lights", "Light row", "A row of lights for any value, a rule or the flag", 220, 22, 60, 10, () => new LightsElement(),
            Editor(O("mode"), O("src", o => o.Choice("mode") != "flag"), O("op", o => o.Choice("mode") == "alert"), O("limit", o => o.Choice("mode") == "alert"), O("count"), O("look"),
                O("colors", o => o.Choice("mode") is "level" or "center"), O("tone", o => o.Choice("mode") != "flag" && (o.Choice("mode") == "alert" || o.Choice("colors") == "one")), O("blink", o => o.Choice("mode") is "alert" or "flag"),
                O("range", o => o.Choice("mode") is "level" or "center"), O("lo", o => o.Choice("mode") is "level" or "center" && CreatorRange.Custom(o)), O("hi", o => o.Choice("mode") is "level" or "center" && CreatorRange.Custom(o))),
            HudOption.Choice("mode", "Lights", "level", new HudChoice("level", "Fill with a value"), new HudChoice("center", "From the middle"), new HudChoice("alert", "All on when a value…"), new HudChoice("flag", "The flag's color")),
            HudElements.SourceOption("throttle"),
            Rule(),
            HudOption.Number("limit", "Limit", 2, -100000, 100000, 0.1),
            HudOption.Int("count", "Lights", 10, 3, 30),
            HudOption.Choice("look", "Look", "blocks", new HudChoice("blocks", "Blocks"), new HudChoice("dots", "Dots")),
            HudOption.Choice("colors", "Colors", "ramp", new HudChoice("ramp", "Green, yellow, red"), new HudChoice("one", "One color")),
            HudElements.ToneOption(),
            HudOption.Bool("blink", "Blink", true),
            CreatorRange.Options()),
    };
}

internal sealed class GaugeElement : ElementWidget
{
    private readonly DialPainter _dial = new();

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var src = HudElements.Source(o.Choice("src"));
        var value = src.Get(v);
        var (lo, hi) = CreatorRange.Of(o, src, v);
        var (start, sweep) = DialPainter.Angles(o.Int("start"), o.Int("end"));
        int ticks = o.Int("ticks");
        if (!CreatorRange.Custom(o) && src.Format != ValueFormat.Gear) (lo, hi) = DialPainter.Nice(lo, hi, sweep >= 359.5f ? ticks + 1 : ticks);
        string readout = o.Choice("readout");
        double red = o.Int("red") / 100.0;
        double frac = value is { } x ? CreatorRange.Fraction(x, lo, hi) : 0;
        var tone = HudElements.Tone(p, o.Choice("tone"), p.P.Accent);
        if (!p.P.Night && o.ColorOf("arcColor") is { } arc) tone = arc;
        var spec = new DialPainter.Spec
        {
            Start = start, Sweep = sweep, Ticks = ticks, Numbers = o.Bool("numbers"), Fill = o.Bool("fill"), Readout = readout != "none",
            Needle = o.Choice("needle"), Red = red, Frac = frac, Lo = lo, Hi = hi, HasValue = value is not null,
            Text = HudElements.Text(src, v, value), Unit = value is null || src.Format != ValueFormat.Number ? "" : src.Unit?.Invoke(v) ?? "",
            Label = readout == "both" ? Caps(src.Label) : null,
            Tone = tone, NeedleTone = HudElements.Tone(p, o.Choice("needleTone"), p.P.Danger),
            TextTone = red < 1 && value is not null && frac >= red ? p.P.Danger : p.P.Heading,
        };
        _dial.Draw(p, RectangleF.Inflate(p.Bounds, -2, -2), spec);
    }
}

internal sealed class BarElement : ElementWidget
{
    private readonly BarPainter _bar = new();

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var src = HudElements.Source(o.Choice("src"));
        var value = src.Get(v);
        var (lo, hi) = CreatorRange.Of(o, src, v);
        double frac = value is { } x ? CreatorRange.Fraction(x, lo, hi) : 0;
        string dir = o.Choice("dir");
        bool vertical = dir is "up" or "down";
        bool number = o.Bool("number"), label = o.Bool("label");
        var inner = RectangleF.Inflate(p.Bounds, -3, -2);
        string text = HudElements.Text(src, v, value);
        string unit = value is null ? "" : src.Unit?.Invoke(v) ?? "";
        double yellow = o.Int("stop1") / 100.0, red = Math.Max(yellow, o.Int("stop2") / 100.0);
        string colors = o.Choice("colors");
        var tone = HudElements.Tone(p, o.Choice("tone"), src.Format == ValueFormat.Delta && value is { } dv ? dv < 0 ? p.P.Good : p.P.Danger : p.P.Accent);
        if (!p.P.Night && o.ColorOf("fillColor") is { } own) tone = own;
        _bar.Empty = p.P.Night ? null : o.ColorOf("emptyColor");
        var textTone = colors == "one" || value is null ? p.P.Heading : BarPainter.Zone(p, dir == "center" ? Math.Abs(frac - 0.5) * 2 : frac, yellow, red);
        RectangleF bar = inner;
        if (vertical)
        {
            float top = number && inner.Height >= 48 ? MathF.Min(24, inner.Height * 0.22f) : 0;
            float foot = label && inner.Height >= 60 ? MathF.Min(16, inner.Height * 0.14f) : 0;
            bar = RectangleF.FromLTRB(inner.Left, inner.Top + top + (top > 0 ? 3 : 0), inner.Right, inner.Bottom - foot - (foot > 0 ? 3 : 0));
            if (top > 0) ValueElement.Number(p, text, "", textTone, new RectangleF(inner.X - 4, inner.Y, inner.Width + 8, top), HAlign.Center, 0.85f);
            if (foot > 0) p.Text(Caps(src.Label), HudElements.Fit(p, new RectangleF(inner.X, inner.Bottom - foot, inner.Width, foot), 0.8f, true, 12), p.LabelColor, new RectangleF(inner.X - 4, inner.Bottom - foot, inner.Width + 8, foot), HAlign.Center);
        }
        else if ((number || label) && inner.Height >= 26)
        {
            float head = inner.Height * 0.48f;
            var top = new RectangleF(inner.X, inner.Y, inner.Width, head);
            if (label) p.Text(Caps(src.Label), HudElements.Fit(p, top, 0.62f, true, 14), p.LabelColor, top, HAlign.Left);
            if (number) ValueElement.Number(p, text, unit, textTone, top, label ? HAlign.Right : HAlign.Center, 0.85f);
            bar = RectangleF.FromLTRB(inner.Left, inner.Top + head + 3, inner.Right, inner.Bottom);
        }
        _bar.Draw(p, bar, dir, frac, value is not null, o.Int("segments"), o.Choice("caps"), colors, yellow, red, tone);
    }
}

internal sealed class ImageElement : ElementWidget
{
    private readonly PointF[] _corners = new PointF[3];
    private readonly ImageAttributes _faded = new();
    private int _opacity = 100;

    public override void Dispose() => _faded.Dispose();

    private readonly double[] _from = new double[CreatorPictures.Most];
    private readonly bool[] _has = new bool[CreatorPictures.Most];

    private static string PathOf(HudView v, string key) => v.Config.Options.TryGetValue(key, out var f) && f is not null ? f : "";

    private string PathOf(HudView v)
    {
        string first = PathOf(v, CreatorFields.FileKey);
        var o = v.Options;
        if (o.Choice("swap") != "value") return first;
        int count = o.Int("swaps");
        for (int i = 0; i < CreatorPictures.Most; i++)
        {
            _has[i] = i < count && PathOf(v, CreatorPictures.FileKeys[i]).Length > 0;
            _from[i] = o.Number(CreatorPictures.FromKeys[i]);
        }
        var src = HudElements.Source(o.Choice("swapSrc"));
        int pick = CreatorPictures.Pick(src.Get(v), _from, _has);
        return pick == 0 ? first : PathOf(v, CreatorPictures.FileKeys[pick - 1]);
    }

    public override bool HasContent(HudView v)
    {
        if (CreatorImages.Get(PathOf(v, CreatorFields.FileKey)) is not null) return true;
        if (v.Options.Choice("swap") != "value") return false;
        foreach (var key in CreatorPictures.FileKeys)
            if (CreatorImages.Get(PathOf(v, key)) is not null) return true;
        return false;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var box = p.Bounds;
        if (CreatorImages.Get(PathOf(v)) is not { } image || image.Width <= 0 || image.Height <= 0)
        {
            if (!p.IsPreview) return;
            using (var dashed = new Pen(p.P.LineStrong, 1) { DashStyle = DashStyle.Dash })
                p.G.DrawRectangle(dashed, box.X + 1, box.Y + 1, box.Width - 3, box.Height - 3);
            ElementDraw.Waiting(p, "Pick a picture");
            return;
        }
        var src = new RectangleF(0, 0, image.Width, image.Height);
        RectangleF at = box;
        switch (v.Options.Choice("fit"))
        {
            case "fill":
            {
                float scale = Math.Max(box.Width / image.Width, box.Height / image.Height);
                float w = box.Width / scale, h = box.Height / scale;
                src = new RectangleF((image.Width - w) / 2, (image.Height - h) / 2, w, h);
                break;
            }
            case "stretch":
                break;
            default:
            {
                float scale = Math.Min(box.Width / image.Width, box.Height / image.Height);
                at = new RectangleF(box.X + (box.Width - image.Width * scale) / 2, box.Y + (box.Height - image.Height * scale) / 2, image.Width * scale, image.Height * scale);
                break;
            }
        }
        int opacity = v.Options.Int("opacity");
        if (opacity != _opacity)
        {
            _opacity = opacity;
            _faded.SetColorMatrix(new ColorMatrix { Matrix33 = opacity / 100f });
        }
        _corners[0] = new PointF(at.Left, at.Top);
        _corners[1] = new PointF(at.Right, at.Top);
        _corners[2] = new PointF(at.Left, at.Bottom);
        var quality = p.G.InterpolationMode;
        p.G.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (opacity >= 100) p.G.DrawImage(image, _corners, src, GraphicsUnit.Pixel);
        else p.G.DrawImage(image, _corners, src, GraphicsUnit.Pixel, _faded);
        p.G.InterpolationMode = quality;
    }
}

internal sealed class StopwatchElement : ElementWidget
{
    private const int Unseen = int.MinValue;
    private int _seenStart = Unseen, _seenReset = Unseen;
    private bool _running, _wasOut;
    private long _startedAt;
    private double _banked;
    private string _text = "";
    private long _textKey = -1;

    public override bool Animating => _running;

    private static double Seconds(long ticks) => ticks / (double)System.Diagnostics.Stopwatch.Frequency;

    private double Elapsed => _banked + (_running ? Seconds(System.Diagnostics.Stopwatch.GetTimestamp() - _startedAt) : 0);

    private void Toggle()
    {
        if (_running) _banked = Elapsed;
        else _startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        _running = !_running;
    }

    private void Zero()
    {
        _banked = 0;
        _startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    public override bool Click(PointF at, HudView v)
    {
        Toggle();
        return true;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        int starts = CreatorKeys.StartStops, resets = CreatorKeys.Resets;
        if (_seenStart != Unseen && ((starts - _seenStart) & 1) == 1) Toggle();
        if (_seenReset != Unseen && resets != _seenReset) Zero();
        _seenStart = starts;
        _seenReset = resets;
        var f = v.Frame;
        if (v.Options.Choice("auto") == "pits" && !f.Simulated && f.Status == SimStatus.Connected)
        {
            bool outside = f.IsOnTrack && !f.OnPitRoad;
            if (outside && !_wasOut)
            {
                Zero();
                if (!_running) Toggle();
            }
            else if (!outside && _wasOut && _running) Toggle();
            _wasOut = outside;
        }
        int dec = v.Options.Int("dec");
        double elapsed = Elapsed;
        long key = (long)Math.Floor(elapsed * Math.Pow(10, dec)) * 4 + dec;
        if (key != _textKey)
        {
            _textKey = key;
            _text = CreatorClock.Elapsed(elapsed, dec);
        }
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        var tone = _running ? HudElements.Tone(p, v.Options.Choice("tone"), p.P.Heading) : p.P.Muted;
        if (v.Options.Bool("label") && box.Height >= 30)
        {
            float lh = box.Height * 0.3f;
            var top = new RectangleF(box.X, box.Y, box.Width, lh);
            p.Text(_running ? "STOPWATCH" : elapsed > 0 ? "STOPPED" : "STOPWATCH", HudElements.Fit(p, top, 0.75f, true, 13), _running ? p.LabelColor : p.P.Muted, top, HAlign.Center);
            box = RectangleF.FromLTRB(box.Left, box.Top + lh, box.Right, box.Bottom);
        }
        ValueElement.Number(p, _text, "", tone, box, HAlign.Center, 0.85f);
    }
}

internal sealed class CountdownElement : ElementWidget
{
    private string _label = "";
    private (string To, int Lap, int Minutes) _labelKey;

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var f = v.Frame;
        string to = o.Choice("to");
        string text;
        bool soon = false, done = false;
        switch (to)
        {
            case "window":
            {
                var plan = v.Race.Fuel;
                if (plan is { Stops: 0 }) { text = "NO STOP"; done = true; }
                else if (plan?.WindowOpensIn is { } o2) { done = o2 <= 0; soon = !done && o2 <= 1; text = done ? "OPEN" : Laps(o2); }
                else text = RaceFormat.Missing;
                break;
            }
            case "start":
                if (f.Phase is SessionPhase.Racing or SessionPhase.Checkered or SessionPhase.CoolDown) { text = "STARTED"; done = true; }
                else if (f.Phase == SessionPhase.ParadeLaps) { text = "PACE LAPS"; soon = true; }
                else if (f.Phase is SessionPhase.GetInCar or SessionPhase.Warmup) text = f.Phase == SessionPhase.Warmup ? "WARMUP" : "GRIDDING";
                else text = RaceFormat.Missing;
                break;
            case "lap":
            {
                int target = o.Int("lap");
                if (f.Lap is { } lap)
                {
                    int left = target - lap;
                    done = left <= 0;
                    soon = left == 1;
                    text = done ? "REACHED" : Laps(left);
                }
                else text = RaceFormat.Missing;
                break;
            }
            case "time":
            {
                if (f.SessionTime is { } now)
                {
                    double left = o.Int("minutes") * 60 - now;
                    done = left <= 0;
                    soon = !done && left <= 60;
                    text = done ? "REACHED" : RaceFormat.Clock(left);
                }
                else text = RaceFormat.Missing;
                break;
            }
            default:
                if (f.SessionTimeRemain is { } t && t < 1e6) { text = RaceFormat.Clock(t); soon = t <= 60; }
                else if (v.Race.LapsToGo(f) is { } laps) { text = Laps(laps); soon = laps <= 1; }
                else text = RaceFormat.Missing;
                break;
        }
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        var tone = done ? p.P.Good : soon ? p.P.Warn : HudElements.Tone(p, o.Choice("tone"), p.P.Heading);
        if (o.Bool("label") && box.Height >= 30)
        {
            var key = (to, o.Int("lap"), o.Int("minutes"));
            if (key != _labelKey || _label.Length == 0)
            {
                _labelKey = key;
                _label = to switch
                {
                    "window" => "PIT WINDOW",
                    "start" => "RACE START",
                    "lap" => "TO LAP " + key.Item2.ToString(CultureInfo.InvariantCulture),
                    "time" => "TO " + RaceFormat.Clock(key.Item3 * 60.0),
                    _ => "TO THE END",
                };
            }
            float lh = box.Height * 0.3f;
            var top = new RectangleF(box.X, box.Y, box.Width, lh);
            p.Text(_label, HudElements.Fit(p, top, 0.75f, true, 13), p.LabelColor, top, HAlign.Center);
            box = RectangleF.FromLTRB(box.Left, box.Top + lh, box.Right, box.Bottom);
        }
        ValueElement.Number(p, text, "", tone, box, HAlign.Center, 0.85f);
    }

    private static string Laps(double laps)
    {
        double up = Math.Max(0, Math.Ceiling(laps - 0.0001));
        return up.ToString("0", CultureInfo.InvariantCulture) + (up == 1 ? " LAP" : " LAPS");
    }
}

internal sealed class TargetElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var src = HudElements.Source(o.Choice("src"));
        var value = src.Get(v);
        double goal = o.Number("goal"), close = o.Number("close");
        bool lower = o.Choice("better") == "lower";
        double? diff = value is { } x ? x - goal : null;
        Color tone = p.P.Muted;
        if (diff is { } d)
        {
            double worse = lower ? d : -d;
            tone = worse <= 0 ? p.P.Good : worse <= close ? p.P.Warn : p.P.Danger;
        }
        string diffText = Diff(src, v, diff);
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        if (o.Choice("look") == "bar")
        {
            float textH = box.Height >= 30 ? box.Height * 0.55f : 0;
            var bar = RectangleF.FromLTRB(box.Left, box.Top + textH + 2, box.Right, box.Bottom);
            p.Fill(bar, p.Sunken(0.3), 3);
            float mid = bar.X + bar.Width / 2;
            if (diff is { } d2)
            {
                double frac = Math.Clamp(d2 / Math.Max(0.0001, o.Number("range")), -1, 1);
                float w = (float)(Math.Abs(frac) * bar.Width / 2);
                p.Fill(frac < 0 ? new RectangleF(mid - w, bar.Y, w, bar.Height) : new RectangleF(mid, bar.Y, w, bar.Height), tone, 2);
            }
            p.Line(mid, bar.Top - 1, mid, bar.Bottom + 1, p.P.Heading, 1);
            if (textH > 0)
            {
                var top = new RectangleF(box.X, box.Y, box.Width, textH);
                if (o.Bool("label")) p.Text("GOAL " + HudElements.Text(src, v, goal), HudElements.Fit(p, top, 0.5f, true, 13), p.LabelColor, new RectangleF(top.X, top.Y, top.Width * 0.48f, top.Height), HAlign.Left);
                ValueElement.Number(p, diffText, "", tone, top, o.Bool("label") ? HAlign.Right : HAlign.Center, 0.85f);
            }
            return;
        }
        float split = box.Width * 0.5f;
        var left = new RectangleF(box.X, box.Y, split, box.Height);
        var right = RectangleF.FromLTRB(box.Left + split + 6, box.Top, box.Right, box.Bottom);
        ValueElement.Number(p, diffText, "", tone, left, HAlign.Left, 0.75f);
        float rh = right.Height / 2;
        var r1 = new RectangleF(right.X, right.Y, right.Width, rh);
        var r2 = new RectangleF(right.X, right.Y + rh, right.Width, rh);
        ElementDraw.Row(p, r1, o.Bool("label") ? "NOW" : "", HudElements.Text(src, v, value), p.LabelColor, p.P.Heading, 0.62f);
        ElementDraw.Row(p, r2, o.Bool("label") ? "GOAL" : "", HudElements.Text(src, v, goal), p.LabelColor, p.P.Text, 0.62f);
    }

    private static string Diff(ValueSource s, HudView v, double? diff)
    {
        if (diff is not { } d || !double.IsFinite(d)) return RaceFormat.Missing;
        string sign = d > 0 ? "+" : d < 0 ? "−" : "";
        int dec = s.Format is ValueFormat.LapTime or ValueFormat.Delta or ValueFormat.Clock ? 2 : Math.Max(0, s.Decimals);
        if (s.Format == ValueFormat.Percent) dec = 0;
        return sign + Math.Abs(d).ToString(dec <= 0 ? "0" : "0." + new string('0', dec), CultureInfo.InvariantCulture);
    }
}

internal static class GhostChannels
{
    public static (TraceChannel Channel, Func<double, HudView, double> Convert)? Of(string id) => id switch
    {
        "speed" => (TraceChannel.Speed, (x, v) => RaceFormat.SpeedValue(x, v.SpeedUnits)),
        "gear" => (TraceChannel.Gear, (x, _) => Math.Round(x)),
        "throttle" => (TraceChannel.Throttle, (x, _) => x * 100),
        "brake" => (TraceChannel.Brake, (x, _) => x * 100),
        "rpm" => (TraceChannel.Rpm, (x, _) => x),
        "steering" => (TraceChannel.Steering, (x, _) => -x * 180 / Math.PI),
        "latG" => (TraceChannel.LatAccel, (x, _) => x / 9.81),
        "longG" => (TraceChannel.LongAccel, (x, _) => x / 9.81),
        _ => null,
    };

    private static CoachPlan? _samplePlan;
    private static bool _sampleTried;

    public static CoachPlan? SamplePlan
    {
        get
        {
            if (!_sampleTried)
            {
                _sampleTried = true;
                try { _samplePlan = CoachPlan.Build(CoachSample.Laps); }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IndexOutOfRangeException) { _samplePlan = null; }
            }
            return _samplePlan;
        }
    }

    public static bool Sample(HudPainter p, HudView v) => p.IsPreview || v.Frame.Simulated;

    public static (CoachPlan? Plan, double Distance, LapTrace? You) Now(HudPainter p, HudView v)
    {
        if (Sample(p, v))
        {
            var plan = SamplePlan;
            if (plan is null) return (null, 0, null);
            var you = CoachSample.You;
            double t = (((v.Now + you.LapTime * 0.62) % you.LapTime) + you.LapTime) % you.LapTime;
            return (plan, Math.Min(plan.Length, you.DistanceAtTime(t)), you);
        }
        var live = CoachLive.Shared;
        live.Update(v.Frame);
        return (live.Plan, v.Frame.LapDist ?? -1, null);
    }

    public static readonly string NotReady = "Needs " + Core.SimRacing.Race.RaceFormat.Count(CoachPlan.LeastLaps, "clean lap") + " in this car and track";
}

internal sealed class GhostElement : ElementWidget
{
    public override bool Animating => true;

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        string id = o.Choice("src");
        var src = HudElements.Source(id);
        var map = GhostChannels.Of(id);
        var (plan, d, you) = GhostChannels.Now(p, v);
        double? now = you is not null && map is { } m0 ? you.At(m0.Channel, d) is { } raw0 ? m0.Convert(raw0, v) : null : src.Get(v);
        double? best = plan is not null && map is { } m && d >= 0 && d <= plan.Length && plan.Best.At(m.Channel, d) is { } raw ? m.Convert(raw, v) : null;
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        bool label = o.Bool("label") && box.Height >= 30;
        if (label)
        {
            float lh = MathF.Min(16, box.Height * 0.3f);
            var top = new RectangleF(box.X, box.Y, box.Width, lh);
            p.Text(Caps(src.Label), HudElements.Fit(p, top, 0.75f, true, 13), p.LabelColor, top, HAlign.Left);
            if (o.Bool("diff") && now is { } a && best is { } b)
            {
                double diff = a - b;
                int dec = src.Format == ValueFormat.Number ? Math.Max(0, src.Decimals) : 0;
                double shown = Math.Round(Math.Abs(diff), dec);
                string text = (shown == 0 ? "" : diff > 0 ? "+" : "−") + shown.ToString(dec <= 0 ? "0" : "0." + new string('0', dec), CultureInfo.InvariantCulture);
                var c = shown == 0 || id != "speed" ? p.P.Text : diff > 0 ? p.P.Good : p.P.Danger;
                p.Text(text, HudElements.Fit(p, top, 0.75f, true, 13), c, top, HAlign.Right, ellipsis: false);
            }
            box = RectangleF.FromLTRB(box.Left, box.Top + lh + 1, box.Right, box.Bottom);
        }
        string bestText = best is null && plan is null && !GhostChannels.Sample(p, v) ? RaceFormat.Missing : HudElements.Text(src, v, best);
        string unit = now is null || src.Format != ValueFormat.Number ? "" : src.Unit?.Invoke(v) ?? "";
        if (o.Choice("look") == "stack")
        {
            float h = box.Height / 2;
            ElementDraw.Row(p, new RectangleF(box.X, box.Y, box.Width, h), "NOW", HudElements.Text(src, v, now) + (unit.Length > 0 ? " " + unit : ""), p.LabelColor, p.P.Heading, 0.6f);
            ElementDraw.Row(p, new RectangleF(box.X, box.Y + h, box.Width, h), "BEST", bestText, p.LabelColor, p.P.Fastest, 0.6f);
            return;
        }
        float half = box.Width / 2;
        var l = new RectangleF(box.X, box.Y, half - 3, box.Height);
        var r = new RectangleF(box.X + half + 3, box.Y, half - 3, box.Height);
        float tag = MathF.Min(14, box.Height * 0.3f);
        if (box.Height >= 26)
        {
            var font = p.Font(MathF.Max(6, tag * 0.75f), true);
            p.Text("NOW", font, p.LabelColor, new RectangleF(l.X, l.Bottom - tag, l.Width, tag), HAlign.Center);
            p.Text("BEST", font, p.P.Fastest, new RectangleF(r.X, r.Bottom - tag, r.Width, tag), HAlign.Center);
            l.Height -= tag;
            r.Height -= tag;
        }
        ValueElement.Number(p, HudElements.Text(src, v, now), unit, p.P.Heading, l, HAlign.Center, 0.8f);
        ValueElement.Number(p, bestText, "", plan is null && !GhostChannels.Sample(p, v) ? p.P.Muted : p.P.Fastest, r, HAlign.Center, 0.8f);
        if (plan is null && p.IsPreview && !GhostChannels.Sample(p, v)) ElementDraw.Waiting(p, GhostChannels.NotReady);
    }
}

internal sealed class BadgeElement : ElementWidget
{
    private static int? Car(HudView v, string which)
    {
        var f = v.Frame;
        switch (which)
        {
            case "ahead": return ElementDraw.Near(v, true)?.Car;
            case "behind": return ElementDraw.Near(v, false)?.Car;
            case "leader":
            {
                int mine = FieldOrder.ClassOf(f, f.PlayerCarIdx);
                foreach (var row in v.Race.Standings)
                    if (row.ClassPosition == 1 && FieldOrder.ClassOf(f, row.CarIdx) == mine) return row.CarIdx;
                return null;
            }
            default: return f.PlayerCarIdx >= 0 ? f.PlayerCarIdx : null;
        }
    }

    public override bool HasContent(HudView v) => Car(v, v.Options.Choice("car")) is { } car && v.Frame.Session.ByCar.ContainsKey(car);

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var f = v.Frame;
        if (Car(v, o.Choice("car")) is not { } car || !f.Session.ByCar.TryGetValue(car, out var d))
        {
            ElementDraw.Waiting(p, "No car there yet");
            return;
        }
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        float h = box.Height, x = box.Left, gap = MathF.Max(3, h * 0.18f);
        var font = p.Font(MathF.Max(6, MathF.Round(h * 0.5f * 2) / 2), true);
        float y = box.Y;
        if (o.Bool("number") && d.CarNumber.Length > 0)
        {
            string text = "#" + d.CarNumber;
            float w = p.Measure(text, font) + h * 0.5f;
            if (x + w <= box.Right)
            {
                var plate = new RectangleF(x, y, w, h);
                var face = p.Solid(p.P.Heading);
                p.Fill(plate, face, MathF.Min(4, h / 4));
                p.Fill(new RectangleF(plate.X, plate.Y, MathF.Max(2, h * 0.1f), h), ElementDraw.ClassColor(p, f, car), MathF.Min(2, h / 6));
                p.Text(text, font, HudPalette.On(face), RectangleF.FromLTRB(plate.Left + h * 0.1f, plate.Top, plate.Right, plate.Bottom), HAlign.Center, ellipsis: false);
                x += w + gap;
            }
        }
        if (o.Bool("cls") && d.ClassLabel.Length > 0)
        {
            var c = ElementDraw.ClassColor(p, f, car);
            string text = Caps(d.ClassLabel);
            var small = p.Font(MathF.Max(6, font.Size * 0.8f), true);
            float w = p.Measure(text, small) + h * 0.5f;
            if (x + w <= box.Right)
            {
                p.Fill(new RectangleF(x, y + h * 0.1f, w, h * 0.8f), c, h * 0.4f);
                p.Text(text, small, HudPalette.On(c), new RectangleF(x, y, w, h), HAlign.Center, ellipsis: false);
                x += w + gap;
            }
        }
        if (o.Bool("logo") && HudArt.Logo(CarBrands.Of(d.CarPath, d.CarName)) is { } logo && logo.Height > 0)
        {
            float w = MathF.Min(h * 1.6f, h * logo.Width / (float)logo.Height);
            if (x + w <= box.Right)
            {
                p.Picture(logo, new RectangleF(x, y + h * 0.08f, w, h * 0.84f));
                x += w + gap;
            }
        }
        if (o.Bool("license") && d.License.Length > 0)
        {
            string text = RaceFormat.License(d.License);
            var small = p.Font(MathF.Max(6, font.Size * 0.8f), true);
            float w = p.Measure(text, small) + h * 0.5f;
            if (x + w <= box.Right)
            {
                var c = HudTable.LicenseColor(p.P, d.License) is { } lc && !p.P.Night ? HudPalette.Mix(lc, Color.Black, 0.22) : p.Raised(0.14);
                p.Fill(new RectangleF(x, y + h * 0.1f, w, h * 0.8f), c, 3);
                p.Text(text, small, HudPalette.On(c), new RectangleF(x, y, w, h), HAlign.Center, ellipsis: false);
            }
        }
    }
}

internal sealed class TickerElement : ElementWidget
{
    private static readonly StringFormat Plain = MakeFormat();
    private string _text = "";
    private float _width;
    private Font? _font;
    private double _builtAt = double.NegativeInfinity;
    private string? _builtFor;

    public override bool Animating => true;

    private static StringFormat MakeFormat()
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        f.LineAlignment = StringAlignment.Center;
        return f;
    }

    private static string Build(HudView v, string show, bool preview)
    {
        var f = v.Frame;
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        switch (show)
        {
            case "text":
            {
                string text = v.Config.Options.TryGetValue(CreatorFields.MessageKey, out var t) && !string.IsNullOrWhiteSpace(t) ? t.Trim() : preview ? "Your message here" : "";
                return text;
            }
            case "alerts":
            {
                var alerts = v.Race.Alerts.Visible(v.Now);
                foreach (var a in alerts)
                {
                    if (sb.Length > 0) sb.Append("   ·   ");
                    sb.Append(a.Title);
                    if (a.Detail is { Length: > 0 } detail) sb.Append(": ").Append(detail);
                }
                return sb.Length > 0 ? sb.ToString() : preview ? "No race alerts right now" : "";
            }
            case "around":
            {
                if (f.PlayerCarIdx < 0) return "";
                var rows = FieldOrder.Relative(f, 3, 3, true, profile: v.Race.Profile);
                foreach (var row in rows)
                {
                    if (sb.Length > 0) sb.Append("   ·   ");
                    sb.Append(RaceState.Name(f, row.CarIdx));
                    if (!row.IsPlayer && row.Gap is { } g) sb.Append(g < 0 ? " −" : " +").Append(Math.Abs(g).ToString("0.0", inv));
                }
                return sb.ToString();
            }
            default:
            {
                int mine = FieldOrder.ClassOf(f, f.PlayerCarIdx);
                int count = 0;
                foreach (var row in v.Race.Standings)
                {
                    if (FieldOrder.ClassOf(f, row.CarIdx) != mine) continue;
                    if (sb.Length > 0) sb.Append("   ·   ");
                    sb.Append('P').Append(row.ClassPosition.ToString(inv)).Append(' ').Append(RaceState.Name(f, row.CarIdx));
                    if (row.ClassPosition > 1 && row.GapToClassLeader is { } g) sb.Append(" +").Append(g.ToString("0.0", inv));
                    if (++count >= 20) break;
                }
                return sb.ToString();
            }
        }
    }

    public override bool HasContent(HudView v) => _text.Length > 0 || v.Options.Choice("show") != "alerts";

    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -2, 0);
        string show = v.Options.Choice("show");
        var font = HudElements.Fit(p, box, 0.55f, true, 18);
        if (v.Now - _builtAt >= 2 || _builtAt > v.Now || show != _builtFor || !ReferenceEquals(font, _font))
        {
            _builtAt = v.Now;
            _builtFor = show;
            _font = font;
            _text = Build(v, show, p.IsPreview);
            _width = _text.Length == 0 ? 0 : p.Measure(_text, font);
        }
        if (_text.Length == 0) return;
        var color = HudElements.Tone(p, v.Options.Choice("tone"), p.P.Heading);
        float gap = MathF.Max(40, box.Height * 2);
        float period = _width + gap;
        double speed = v.Options.Int("speed");
        float offset = (float)((v.Now * speed) % period);
        if (offset < 0) offset += period;
        var hint = p.G.TextRenderingHint;
        p.G.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        var brush = p.Brush(color);
        for (float x = box.Left + box.Width - offset; x < box.Right; x += period)
            if (x + _width > box.Left) p.G.DrawString(_text, font, brush, new RectangleF(x, box.Y, _width + 4, box.Height), Plain);
        float back = box.Left + box.Width - offset - period;
        if (back + _width > box.Left) p.G.DrawString(_text, font, brush, new RectangleF(back, box.Y, _width + 4, box.Height), Plain);
        p.G.TextRenderingHint = hint;
    }
}

internal sealed class LightsElement : ElementWidget
{
    public override bool Animating => true;

    private static Color? Flag(RaceFlags f)
    {
        if ((f & (RaceFlags.Black | RaceFlags.Disqualify)) != 0) return HudPalette.FlagBlack;
        if ((f & RaceFlags.Red) != 0) return HudPalette.FlagRed;
        if ((f & RaceFlags.Checkered) != 0) return HudPalette.FlagWhite;
        if ((f & (RaceFlags.Yellow | RaceFlags.YellowWaving | RaceFlags.Caution | RaceFlags.CautionWaving)) != 0) return HudPalette.FlagYellow;
        if ((f & RaceFlags.Blue) != 0) return HudPalette.FlagBlue;
        if ((f & RaceFlags.Repair) != 0) return HudPalette.FlagOrange;
        if ((f & RaceFlags.White) != 0) return HudPalette.FlagWhite;
        if ((f & RaceFlags.Green) != 0) return HudPalette.FlagGreen;
        return null;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        string mode = o.Choice("mode");
        int n = o.Int("count");
        var box = p.Bounds;
        float gap = MathF.Max(1.5f, box.Width / n * 0.14f);
        float w = (box.Width - gap * (n - 1)) / n;
        if (w < 1) return;
        bool dots = o.Choice("look") == "dots";
        bool blinkOff = o.Bool("blink") && !p.NoFlash && ((int)(v.Now * 4) & 1) == 1;
        var src = HudElements.Source(o.Choice("src"));
        var value = src.Get(v);
        var tone = HudElements.Tone(p, o.Choice("tone"), src.Format == ValueFormat.Delta ? p.P.Good : p.P.Accent);
        var off = p.Raised(0.1);
        double from = 0, to = 0;
        Color? all = null;
        switch (mode)
        {
            case "flag":
                all = Flag(v.Frame.Flags) ?? (p.IsPreview && !v.Frame.Simulated ? HudPalette.Alpha(HudPalette.FlagYellow, 120) : null);
                if (blinkOff && all is not null && !p.IsPreview) all = null;
                break;
            case "alert":
            {
                double limit = o.Number("limit");
                bool met = value is { } x && (o.Choice("op") == "above" ? x > limit : x < limit);
                if (met && !(blinkOff && !p.IsPreview)) all = HudElements.Tone(p, o.Choice("tone"), p.P.Danger);
                break;
            }
            default:
            {
                var (lo, hi) = CreatorRange.Of(o, src, v);
                double f = value is { } x ? CreatorRange.Fraction(x, lo, hi) : 0;
                if (mode == "center") { from = Math.Min(0.5, f); to = Math.Max(0.5, f); }
                else to = value is null ? 0 : f;
                break;
            }
        }
        bool ramp = o.Choice("colors") == "ramp";
        for (int i = 0; i < n; i++)
        {
            double mid = (i + 0.5) / n;
            Color c;
            if (mode is "flag" or "alert") c = all ?? off;
            else
            {
                bool lit = mid >= from && mid <= to && to > from;
                if (mode == "center")
                {
                    double away = Math.Abs(mid - 0.5) * 2;
                    c = !lit ? off : ramp ? BarPainter.Zone(p, away, 0.4, 0.75) : src.Format == ValueFormat.Delta ? mid < 0.5 ? p.P.Good : p.P.Danger : tone;
                }
                else c = !lit ? off : ramp ? BarPainter.Zone(p, mid, 0.4, 0.75) : tone;
            }
            var r = new RectangleF(box.X + i * (w + gap), box.Y, w, box.Height);
            if (dots) p.Dot(r.X + w / 2, r.Y + box.Height / 2, MathF.Min(w, box.Height) / 2, c);
            else p.Fill(r, c, MathF.Min(3, box.Height / 4));
        }
    }
}

internal sealed class IconElement : ElementWidget
{
    private readonly IconPainter _icon = new();

    public override bool Animating => true;

    private static bool Met(HudView v)
    {
        var f = v.Frame;
        var o = v.Options;
        return o.Choice("when") switch
        {
            "repair" => (f.Flags & RaceFlags.Repair) != 0,
            "engine" => (f.Warnings & (EngineWarnings.WaterTemp | EngineWarnings.FuelPressure | EngineWarnings.OilPressure | EngineWarnings.Stalled | EngineWarnings.OilTemp)) != 0,
            "limiter" => (f.Warnings & EngineWarnings.PitLimiter) != 0,
            "yellow" => (f.Flags & (RaceFlags.Yellow | RaceFlags.YellowWaving | RaceFlags.Caution | RaceFlags.CautionWaving)) != 0,
            "wet" => f.TrackWetness is > 2,
            "pits" => f.OnPitRoad || f.PlayerSurface is TrackSurface.InPitStall,
            _ => HudElements.Source(o.Choice("src")).Get(v) is { } x && (o.Choice("op") == "above" ? x > o.Number("limit") : x < o.Number("limit")),
        };
    }

    public override bool HasContent(HudView v) => Met(v) || v.Options.Bool("dim");

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        bool met = Met(v);
        if (!met && !o.Bool("dim") && !p.IsPreview) return;
        if (met && o.Bool("blink") && !p.NoFlash && ((int)(v.Now * 2) & 1) == 1 && !p.IsPreview) return;
        var c = met ? HudElements.Tone(p, o.Choice("tone"), p.P.Warn) : p.IsPreview && !o.Bool("dim") ? HudPalette.Alpha(HudElements.Tone(p, o.Choice("tone"), p.P.Warn), 110) : p.Raised(0.22);
        _icon.Draw(p, RectangleF.Inflate(p.Bounds, -2, -2), o.Choice("icon"), c);
    }
}

internal sealed class RecordElement : ElementWidget
{
    private double _min = double.PositiveInfinity, _max = double.NegativeInfinity, _sum;
    private long _count;
    private int _seenReset = int.MinValue, _session = int.MinValue;
    private bool _wasOut;
    private string? _source;

    private void Clear()
    {
        _min = double.PositiveInfinity;
        _max = double.NegativeInfinity;
        _sum = 0;
        _count = 0;
    }

    private void Add(double x)
    {
        _min = Math.Min(_min, x);
        _max = Math.Max(_max, x);
        _sum += x;
        _count++;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var f = v.Frame;
        var src = HudElements.Source(o.Choice("src"));
        int resets = CreatorKeys.Resets;
        if (_seenReset != int.MinValue && resets != _seenReset) Clear();
        _seenReset = resets;
        if (!ReferenceEquals(_source, src.Id)) { _source = src.Id; Clear(); }
        string over = o.Choice("over");
        if (over == "session" && f.SessionNum != _session) Clear();
        _session = f.SessionNum;
        bool outside = f.IsOnTrack && !f.OnPitRoad;
        if (over == "stint" && outside && !_wasOut) Clear();
        _wasOut = outside;
        var value = src.Get(v);
        if (value is { } x && double.IsFinite(x) && f.Driving && !f.Simulated && !p.IsPreview) Add(x);
        double? low = _count > 0 ? _min : null, high = _count > 0 ? _max : null, avg = _count > 0 ? _sum / _count : null;
        if (_count == 0 && (p.IsPreview || f.Simulated) && value is { } y) { low = y * 0.62; high = y * 1.18; avg = y * 0.93; }
        var box = RectangleF.Inflate(p.Bounds, -3, -2);
        string unit = src.Format == ValueFormat.Number ? src.Unit?.Invoke(v) ?? "" : "";
        string show = o.Choice("show");
        if (show == "all")
        {
            float gap = 4, w = (box.Width - gap * 2) / 3;
            (string, double?, Color)[] cells = { ("LOW", low, p.P.Slate), ("AVG", avg, p.P.Heading), ("HIGH", high, p.P.Warn) };
            for (int i = 0; i < 3; i++)
            {
                var r = new RectangleF(box.X + i * (w + gap), box.Y, w, box.Height);
                if (o.Bool("label") && r.Height >= 28) ElementDraw.Chip(p, r, cells[i].Item1, HudElements.Text(src, v, cells[i].Item2), cells[i].Item3);
                else
                {
                    p.Fill(r, p.Raised(0.08), 4);
                    ValueElement.Number(p, HudElements.Text(src, v, cells[i].Item2), "", cells[i].Item3, RectangleF.Inflate(r, -3, -1), HAlign.Center, 0.75f);
                }
            }
            return;
        }
        double? one = show switch { "max" => high, "min" => low, _ => avg };
        string word = show switch { "max" => "HIGHEST ", "min" => "LOWEST ", _ => "AVERAGE " };
        if (o.Bool("label") && box.Height >= 30)
        {
            float lh = box.Height * 0.3f;
            var top = new RectangleF(box.X, box.Y, box.Width, lh);
            p.Text(word + Caps(src.Label), HudElements.Fit(p, top, 0.75f, true, 13), p.LabelColor, top, HAlign.Center);
            box = RectangleF.FromLTRB(box.Left, box.Top + lh, box.Right, box.Bottom);
        }
        ValueElement.Number(p, HudElements.Text(src, v, one), one is null ? "" : unit, p.P.Heading, box, HAlign.Center, 0.85f);
    }
}

internal sealed class FormulaElement : ElementWidget
{
    private readonly DialPainter _dial = new();
    private readonly BarPainter _bar = new();
    private string? _expr;
    private CreatorFormula? _formula;
    private string? _error;
    private Func<HudView, double?>[] _getters = Array.Empty<Func<HudView, double?>>();
    private double[] _values = Array.Empty<double>();

    private void Compile(string expr)
    {
        _expr = expr;
        _formula = CreatorFormula.Parse(expr, CreatorValues.Known, out _error);
        if (_formula is null) return;
        _getters = new Func<HudView, double?>[_formula.Names.Count];
        _values = new double[_formula.Names.Count];
        for (int i = 0; i < _getters.Length; i++) _getters[i] = CreatorValues.Getter(_formula.Names[i])!;
    }

    public double? Value(HudView v)
    {
        string expr = v.Config.Options.TryGetValue(CreatorFields.FormulaKey, out var e) && e is not null ? e : CreatorFields.FormulaDefault;
        if (!ReferenceEquals(expr, _expr)) Compile(expr);
        if (_formula is null) return null;
        for (int i = 0; i < _getters.Length; i++) _values[i] = _getters[i](v) ?? double.NaN;
        return _formula.Evaluate(_values);
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var value = Value(v);
        if (_formula is null)
        {
            if (p.IsPreview) ElementDraw.Waiting(p, _error ?? "Formula");
            else ValueElement.Number(p, RaceFormat.Missing, "", p.P.Muted, RectangleF.Inflate(p.Bounds, -4, -2), HAlign.Center, 0.8f);
            return;
        }
        int dec = o.Int("dec");
        string format = o.Choice("format");
        string text = value is not { } x ? RaceFormat.Missing : format switch
        {
            "laptime" => RaceFormat.LapTime(x),
            "delta" => (x > 0 ? "+" : x < 0 ? "−" : "") + Math.Abs(x).ToString(dec <= 0 ? "0" : "0." + new string('0', dec), CultureInfo.InvariantCulture),
            _ => (x < 0 ? "−" : "") + Math.Abs(x).ToString(dec <= 0 ? "0" : "0." + new string('0', dec), CultureInfo.InvariantCulture),
        };
        Color auto = format == "delta" && value is { } dd ? dd < 0 ? p.P.Good : p.P.Danger : p.P.Heading;
        var tone = HudElements.Tone(p, o.Choice("tone"), auto);
        double lo = o.Number("lo"), hi = Math.Max(o.Number("lo") + 0.001, o.Number("hi"));
        double frac = value is { } y ? CreatorRange.Fraction(y, lo, hi) : 0;
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        string label = o.Bool("label") ? _expr ?? "" : "";
        switch (o.Choice("look"))
        {
            case "gauge":
            {
                var spec = new DialPainter.Spec
                {
                    Start = -135, Sweep = 270, Ticks = 6, Numbers = false, Fill = true, Readout = true, Needle = "line", Red = 1, Frac = frac, Lo = lo, Hi = hi,
                    HasValue = value is not null, Text = text, Unit = "", Label = label.Length > 0 ? label : null,
                    Tone = HudElements.Tone(p, o.Choice("tone"), p.P.Accent), NeedleTone = p.P.Danger, TextTone = tone,
                };
                _dial.Draw(p, box, spec);
                break;
            }
            case "bar":
            {
                RectangleF bar = box;
                if (box.Height >= 26)
                {
                    float head = box.Height * 0.5f;
                    var top = new RectangleF(box.X, box.Y, box.Width, head);
                    if (label.Length > 0) p.Text(label, HudElements.Fit(p, top, 0.5f, true, 12), p.LabelColor, RectangleF.FromLTRB(top.Left, top.Top, top.Right - top.Width * 0.4f, top.Bottom), HAlign.Left);
                    ValueElement.Number(p, text, "", tone, top, label.Length > 0 ? HAlign.Right : HAlign.Center, 0.85f);
                    bar = RectangleF.FromLTRB(box.Left, box.Top + head + 3, box.Right, box.Bottom);
                }
                _bar.Draw(p, bar, "right", frac, value is not null, 0, "round", "one", 0.6, 0.85, HudElements.Tone(p, o.Choice("tone"), p.P.Accent));
                break;
            }
            default:
                if (label.Length > 0 && box.Height >= 30)
                {
                    float lh = box.Height * 0.3f;
                    var top = new RectangleF(box.X, box.Y, box.Width, lh);
                    p.Text(label, HudElements.Fit(p, top, 0.72f, true, 13), p.LabelColor, top, HAlign.Center);
                    box = RectangleF.FromLTRB(box.Left, box.Top + lh, box.Right, box.Bottom);
                }
                ValueElement.Number(p, text, "", tone, box, HAlign.Center, 0.85f);
                break;
        }
    }
}

internal sealed class PlotElement : ElementWidget
{
    private const int Size = 240;
    private readonly float[] _a = new float[Size], _b = new float[Size];
    private readonly PointF[] _pts = new PointF[Size];
    private int _count;
    private double _sampled = double.NegativeInfinity;
    private string? _for, _for2;

    public override bool Animating => true;

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var s1 = HudElements.Source(o.Choice("src"));
        string id2 = o.Choice("src2");
        var s2 = id2 == "none" ? null : HudElements.Source(id2);
        if (!ReferenceEquals(_for, s1.Id) || _for2 != id2)
        {
            _for = s1.Id;
            _for2 = id2;
            _count = 0;
        }
        double step = o.Int("seconds") / (double)Size;
        if (v.Now - _sampled >= step || v.Now < _sampled)
        {
            _sampled = v.Now;
            Array.Copy(_a, 1, _a, 0, Size - 1);
            Array.Copy(_b, 1, _b, 0, Size - 1);
            _a[^1] = s1.Get(v) is { } x ? (float)x : float.NaN;
            _b[^1] = s2?.Get(v) is { } y ? (float)y : float.NaN;
            _count = Math.Min(_count + 1, Size);
        }
        var box = RectangleF.Inflate(p.Bounds, -3, -3);
        bool labels = o.Bool("labels") && box.Height >= 40;
        float head = labels ? MathF.Min(16, box.Height * 0.24f) : 0;
        var plot = RectangleF.FromLTRB(box.Left, box.Top + head + (head > 0 ? 2 : 0), box.Right, box.Bottom);
        p.Fill(plot, p.Sunken(0.25), 3);
        if (o.Bool("grid"))
            for (int i = 1; i < 4; i++)
            {
                float gy = plot.Top + plot.Height * i / 4;
                p.Line(plot.Left + 2, gy, plot.Right - 2, gy, p.Raised(0.07), 1);
            }
        var c1 = HudElements.Tone(p, o.Choice("tone"), p.P.Accent);
        var c2 = HudElements.Tone(p, o.Choice("tone2"), p.P.Warn);
        bool sample = _count < 2 && p.IsPreview;
        string range = o.Choice("range");
        (double Lo, double Hi) r1 = Scale(o, s1, v, range, _a, s2 is null ? null : _b), r2 = s2 is null ? r1 : range == "auto" ? Scale(o, s2, v, range, _b, null) : r1;
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        if (sample)
        {
            Sample(p, plot, c1, 0);
            if (s2 is not null) Sample(p, plot, c2, 1);
        }
        else
        {
            if (s2 is not null) Lines(p, plot, _b, r2, c2);
            Lines(p, plot, _a, r1, c1);
        }
        p.G.Restore(state);
        if (!labels) return;
        var font = p.Font(MathF.Max(6, head * 0.72f), true);
        var top = new RectangleF(box.X, box.Y, box.Width, head);
        string t1 = Caps(s1.Label) + " " + HudElements.Text(s1, v, s1.Get(v));
        if (s2 is null)
        {
            p.Text(t1, font, c1, top, HAlign.Left);
            return;
        }
        var half = new RectangleF(top.X, top.Y, top.Width / 2 - 3, top.Height);
        p.Text(t1, font, c1, half, HAlign.Left);
        p.Text(Caps(s2.Label) + " " + HudElements.Text(s2, v, s2.Get(v)), font, c2, RectangleF.FromLTRB(top.Left + top.Width / 2 + 3, top.Top, top.Right, top.Bottom), HAlign.Right);
    }

    private (double, double) Scale(HudOptions o, ValueSource s, HudView v, string range, float[] a, float[]? b)
    {
        if (range == "custom") { double lo = o.Number("lo"), hi = o.Number("hi"); return hi > lo ? (lo, hi) : (lo, lo + 1); }
        if (range == "auto") return CreatorRange.Of(o, s, v);
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int i = Size - _count; i < Size; i++)
        {
            if (float.IsFinite(a[i])) { min = Math.Min(min, a[i]); max = Math.Max(max, a[i]); }
            if (b is not null && float.IsFinite(b[i])) { min = Math.Min(min, b[i]); max = Math.Max(max, b[i]); }
        }
        if (!double.IsFinite(min)) return CreatorRange.Of(o, s, v);
        double pad = Math.Max(1e-6, (max - min) * 0.08);
        if (max - min < 1e-6) pad = Math.Max(1, Math.Abs(max) * 0.1);
        return (min - pad, max + pad);
    }

    private void Lines(HudPainter p, RectangleF r, float[] values, (double Lo, double Hi) range, Color c)
    {
        var pen = p.Pen(c, 1.6f);
        bool had = false;
        PointF last = default;
        for (int i = Size - _count; i < Size; i++)
        {
            if (!float.IsFinite(values[i])) { had = false; continue; }
            var pt = new PointF(r.Left + r.Width * i / (Size - 1), r.Bottom - 2 - (r.Height - 4) * (float)CreatorRange.Fraction(values[i], range.Lo, range.Hi));
            if (had) p.G.DrawLine(pen, last, pt);
            last = pt;
            had = true;
        }
    }

    private void Sample(HudPainter p, RectangleF r, Color c, int kind)
    {
        const int n = 48;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / (n - 1);
            double y = kind == 0 ? 0.55 + 0.3 * Math.Sin(t * Math.PI * 2.6) : 0.35 + 0.2 * Math.Cos(t * Math.PI * 3.4);
            _pts[i] = new PointF(r.Left + r.Width * (float)t, r.Bottom - 2 - (r.Height - 4) * (float)y);
        }
        var pen = p.Pen(c, 1.6f);
        for (int i = 1; i < n; i++) p.G.DrawLine(pen, _pts[i - 1], _pts[i]);
    }
}

internal sealed class LapChartElement : ElementWidget
{
    private const int Bins = 200;
    private readonly float[] _now = Fill(new float[Bins]), _last = Fill(new float[Bins]), _best = Fill(new float[Bins]);
    private double _lastPct = -1;
    private int _lastBin = -1;
    private string? _for;
    private object? _bestFrom;
    private string? _bestFor;
    private bool _hasBest;

    public override bool Animating => true;

    private static float[] Fill(float[] a)
    {
        Array.Fill(a, float.NaN);
        return a;
    }

    private void Record(HudView v, ValueSource src)
    {
        var f = v.Frame;
        if (!f.Driving || f.LapDistPct is not { } pct || !double.IsFinite(pct)) return;
        if (_lastPct >= 0 && pct < _lastPct - 0.5)
        {
            Array.Copy(_now, _last, Bins);
            Array.Fill(_now, float.NaN);
            _lastBin = -1;
        }
        _lastPct = pct;
        if (src.Get(v) is not { } x) return;
        int bin = Math.Clamp((int)(pct * Bins), 0, Bins - 1);
        if (_lastBin >= 0 && bin > _lastBin && bin - _lastBin < 8)
            for (int i = _lastBin + 1; i < bin; i++) _now[i] = (float)x;
        _now[bin] = (float)x;
        _lastBin = bin;
    }

    private void Best(CoachPlan? plan, ValueSource src, HudView v)
    {
        var map = GhostChannels.Of(src.Id);
        if (plan is null || map is not { } m)
        {
            if (_hasBest) Array.Fill(_best, float.NaN);
            _hasBest = false;
            _bestFrom = null;
            return;
        }
        if (ReferenceEquals(_bestFrom, plan.Best) && ReferenceEquals(_bestFor, src.Id) && _hasBest) return;
        _bestFrom = plan.Best;
        _bestFor = src.Id;
        _hasBest = false;
        for (int i = 0; i < Bins; i++)
        {
            double d = (i + 0.5) / Bins * plan.Length;
            _best[i] = plan.Best.At(m.Channel, d) is { } raw ? (float)m.Convert(raw, v) : float.NaN;
            _hasBest |= float.IsFinite(_best[i]);
        }
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var src = HudElements.Source(o.Choice("src"));
        if (!ReferenceEquals(_for, src.Id))
        {
            _for = src.Id;
            Array.Fill(_now, float.NaN);
            Array.Fill(_last, float.NaN);
            _lastBin = -1;
        }
        bool sample = GhostChannels.Sample(p, v);
        double at = v.Frame.LapDistPct ?? -1;
        CoachPlan? plan;
        if (sample)
        {
            var (samplePlan, d, you) = GhostChannels.Now(p, v);
            plan = samplePlan;
            if (samplePlan is not null && you is not null && GhostChannels.Of(src.Id) is { } m)
            {
                at = d / samplePlan.Length;
                var earlier = CoachSample.Laps.Count > 1 ? CoachSample.Laps[1] : you;
                for (int i = 0; i < Bins; i++)
                {
                    double bd = (i + 0.5) / Bins * samplePlan.Length;
                    _now[i] = bd <= d && you.At(m.Channel, bd) is { } raw ? (float)m.Convert(raw, v) : float.NaN;
                    _last[i] = earlier.At(m.Channel, bd) is { } prev ? (float)m.Convert(prev, v) : float.NaN;
                }
            }
        }
        else
        {
            Record(v, src);
            plan = GhostChannels.Now(p, v).Plan;
        }
        bool wantBest = o.Choice("against") == "best";
        if (wantBest) Best(plan, src, v);
        bool useBest = wantBest && _hasBest;
        var other = useBest ? _best : _last;
        var box = RectangleF.Inflate(p.Bounds, -3, -3);
        bool labels = o.Bool("labels") && box.Height >= 44;
        float head = labels ? MathF.Min(16, box.Height * 0.22f) : 0;
        var plot = RectangleF.FromLTRB(box.Left, box.Top + head + (head > 0 ? 2 : 0), box.Right, box.Bottom);
        p.Fill(plot, p.Sunken(0.25), 3);
        if (o.Bool("grid"))
            for (int i = 1; i < 4; i++)
            {
                float gx = plot.Left + plot.Width * i / 4;
                p.Line(gx, plot.Top + 2, gx, plot.Bottom - 2, p.Raised(0.07), 1);
            }
        var range = Scale(o, src, v, other);
        var nowColor = p.P.Accent;
        var otherColor = useBest ? p.P.Fastest : p.P.Muted;
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        Line(p, plot, other, range, otherColor, 1.4f);
        Line(p, plot, _now, range, nowColor, 1.8f);
        p.G.Restore(state);
        if (at is >= 0 and <= 1)
        {
            float x = plot.Left + plot.Width * (float)at;
            p.Line(x, plot.Top + 1, x, plot.Bottom - 1, HudPalette.Alpha(p.P.Heading, 140), 1);
        }
        if (!labels)
        {
            if (wantBest && !useBest && p.IsPreview && !sample) ElementDraw.Waiting(p, GhostChannels.NotReady);
            return;
        }
        var font = p.Font(MathF.Max(6, head * 0.72f), true);
        var top = new RectangleF(box.X, box.Y, box.Width, head);
        p.Text(Caps(src.Label), font, p.LabelColor, top, HAlign.Left);
        float sw = head * 0.6f, kx = top.Right;
        string otherWord = useBest ? "BEST" : "LAST";
        float ow = p.Measure(otherWord, font) * 1.2f + 4, nw = p.Measure("NOW", font) * 1.2f + 4;
        kx -= ow;
        p.Text(otherWord, font, otherColor, new RectangleF(kx, top.Y, ow - 3, head), HAlign.Right, ellipsis: false);
        kx -= sw + 3;
        p.Fill(new RectangleF(kx, top.Y + head / 2 - 1, sw, 2), otherColor);
        kx -= nw + 10;
        p.Text("NOW", font, nowColor, new RectangleF(kx, top.Y, nw, head), HAlign.Left, ellipsis: false);
        kx -= sw + 3;
        p.Fill(new RectangleF(kx, top.Y + head / 2 - 1, sw, 2), nowColor);
    }

    private (double Lo, double Hi) Scale(HudOptions o, ValueSource s, HudView v, float[] other)
    {
        string range = o.Choice("range");
        if (range == "custom") { double lo = o.Number("lo"), hi = o.Number("hi"); return hi > lo ? (lo, hi) : (lo, lo + 1); }
        if (range == "auto") return (s.Lo, s.Hi > s.Lo ? s.Hi : s.Lo + 1);
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        for (int i = 0; i < Bins; i++)
        {
            if (float.IsFinite(_now[i])) { min = Math.Min(min, _now[i]); max = Math.Max(max, _now[i]); }
            if (float.IsFinite(other[i])) { min = Math.Min(min, other[i]); max = Math.Max(max, other[i]); }
        }
        if (!double.IsFinite(min)) return (s.Lo, s.Hi > s.Lo ? s.Hi : s.Lo + 1);
        double pad = Math.Max((max - min) * 0.06, 1e-6);
        if (max - min < 1e-6) pad = Math.Max(1, Math.Abs(max) * 0.1);
        return (min - pad, max + pad);
    }

    private static void Line(HudPainter p, RectangleF r, float[] values, (double Lo, double Hi) range, Color c, float width)
    {
        var pen = p.Pen(c, width);
        bool had = false;
        PointF last = default;
        for (int i = 0; i < Bins; i++)
        {
            if (!float.IsFinite(values[i])) { had = false; continue; }
            var pt = new PointF(r.Left + r.Width * (i + 0.5f) / Bins, r.Bottom - 2 - (r.Height - 4) * (float)CreatorRange.Fraction(values[i], range.Lo, range.Hi));
            if (had) p.G.DrawLine(pen, last, pt);
            last = pt;
            had = true;
        }
    }
}

internal sealed class HistogramElement : ElementWidget
{
    private const int Most = 2000;
    private readonly float[] _samples = new float[Most];
    private readonly int[] _counts = new int[30];
    private int _count, _head, _countShown = -1;
    private string _countText = "";
    private int _seenReset = int.MinValue;
    private string? _for;
    private double _sampled = double.NegativeInfinity;
    private int? _gear;
    private double? _before;
    private bool _braking;
    private double _peak = double.NegativeInfinity;
    private int? _lap;
    private double _lapAt = double.NaN;
    private static readonly float[] Preview = { 0.02f, 0.05f, 0.1f, 0.2f, 0.34f, 0.55f, 0.78f, 1f, 0.82f, 0.5f, 0.24f, 0.08f };

    private void Add(double x)
    {
        if (!double.IsFinite(x)) return;
        _samples[_head] = (float)x;
        _head = (_head + 1) % Most;
        _count = Math.Min(_count + 1, Most);
    }

    private void Clear()
    {
        _count = _head = 0;
        _gear = null;
        _before = null;
        _braking = false;
        _peak = double.NegativeInfinity;
        _lap = null;
        _lapAt = double.NaN;
    }

    private void Sample(HudView v, ValueSource src, string when)
    {
        var f = v.Frame;
        if (f.Simulated || !f.Driving) { _gear = null; _braking = false; return; }
        var value = src.Get(v);
        switch (when)
        {
            case "always":
                if (v.Now - _sampled >= 0.1 || v.Now < _sampled)
                {
                    _sampled = v.Now;
                    if (value is { } x) Add(x);
                }
                break;
            case "shift":
                if (f.Gear is { } g)
                {
                    if (_gear is { } was && g > was && was > 0 && _before is { } before) Add(before);
                    _gear = g;
                }
                _before = value;
                break;
            case "brake":
                double brake = f.Brake ?? 0;
                if (brake > 0.1)
                {
                    _braking = true;
                    if (value is { } x2) _peak = Math.Max(_peak, x2);
                }
                else if (brake < 0.05 && _braking)
                {
                    _braking = false;
                    if (double.IsFinite(_peak)) Add(_peak);
                    _peak = double.NegativeInfinity;
                }
                break;
            default:
                if (f.Lap is { } lap)
                {
                    if (_lap is { } prev && lap > prev) _lapAt = v.Now + 2;
                    _lap = lap;
                }
                if (double.IsFinite(_lapAt) && v.Now >= _lapAt)
                {
                    _lapAt = double.NaN;
                    if (value is { } x3) Add(x3);
                }
                break;
        }
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var src = HudElements.Source(o.Choice("src"));
        string when = o.Choice("when");
        string key = src.Id + when;
        if (_for != key) { _for = key; Clear(); }
        int resets = CreatorKeys.Resets;
        if (_seenReset != int.MinValue && resets != _seenReset) Clear();
        _seenReset = resets;
        Sample(v, src, when);
        int bins = o.Int("bins");
        Array.Clear(_counts);
        double lo, hi;
        string range = o.Choice("range");
        if (range == "custom") { lo = o.Number("lo"); hi = o.Number("hi"); }
        else if (range == "auto" || _count == 0) (lo, hi) = CreatorRange.Of(o, src, v);
        else
        {
            lo = double.PositiveInfinity; hi = double.NegativeInfinity;
            for (int i = 0; i < _count; i++) { lo = Math.Min(lo, _samples[i]); hi = Math.Max(hi, _samples[i]); }
            if (hi - lo < 1e-6) { lo -= 0.5; hi += 0.5; }
        }
        if (hi <= lo) hi = lo + 1;
        int most = 0;
        bool preview = _count == 0 && p.IsPreview;
        if (preview)
            for (int i = 0; i < bins; i++) _counts[i] = (int)Math.Round(100 * Preview[(int)((i + 0.5) / bins * Preview.Length)]);
        else
            for (int i = 0; i < _count; i++)
            {
                int bin = (int)Math.Floor((_samples[i] - lo) / (hi - lo) * bins);
                _counts[Math.Clamp(bin, 0, bins - 1)]++;
            }
        for (int i = 0; i < bins; i++) most = Math.Max(most, _counts[i]);
        var box = RectangleF.Inflate(p.Bounds, -3, -3);
        bool label = o.Bool("label") && box.Height >= 44;
        float head = label ? MathF.Min(16, box.Height * 0.2f) : 0, foot = box.Height >= 50 ? MathF.Min(14, box.Height * 0.16f) : 0;
        var plot = RectangleF.FromLTRB(box.Left, box.Top + head + (head > 0 ? 2 : 0), box.Right, box.Bottom - foot - (foot > 0 ? 2 : 0));
        p.Fill(plot, p.Sunken(0.25), 3);
        var tone = HudElements.Tone(p, o.Choice("tone"), p.P.Accent);
        float gap = MathF.Max(1, plot.Width / bins * 0.14f), w = (plot.Width - 4 - gap * (bins - 1)) / bins;
        var countFont = p.Font(MathF.Max(6, MathF.Min(11, w * 0.45f)), true);
        for (int i = 0; i < bins && most > 0; i++)
        {
            if (_counts[i] == 0) continue;
            float h = (plot.Height - 4) * _counts[i] / most;
            var bar = new RectangleF(plot.X + 2 + i * (w + gap), plot.Bottom - 2 - h, w, h);
            p.Fill(bar, preview ? HudPalette.Alpha(tone, 150) : tone, MathF.Min(2, w / 3));
            if (o.Bool("counts") && !preview && h >= countFont.Size * 1.5f && w >= countFont.Size)
                p.Text(_counts[i].ToString(CultureInfo.InvariantCulture), countFont, HudPalette.On(tone), new RectangleF(bar.X - 2, bar.Y, bar.Width + 4, countFont.Size * 1.5f), HAlign.Center, ellipsis: false);
        }
        if (_count == 0 && !p.IsPreview) ValueElement.Number(p, RaceFormat.Missing, "", p.P.Muted, plot, HAlign.Center, 0.4f);
        if (foot > 0)
        {
            var fr = new RectangleF(box.X, box.Bottom - foot, box.Width, foot);
            var font = p.Font(MathF.Max(6, foot * 0.75f), true);
            p.Text(HudElements.Text(src, v, lo), font, p.LabelColor, fr, HAlign.Left);
            p.Text(HudElements.Text(src, v, hi), font, p.LabelColor, fr, HAlign.Right);
        }
        if (head > 0)
        {
            var top = new RectangleF(box.X, box.Y, box.Width, head);
            var font = p.Font(MathF.Max(6, head * 0.72f), true);
            string word = when switch { "shift" => " AT THE SHIFT", "brake" => " BRAKING PEAKS", "lap" => " AT LAP END", _ => "" };
            p.Text(Caps(src.Label) + word, font, p.LabelColor, RectangleF.FromLTRB(top.Left, top.Top, top.Right - 40, top.Bottom), HAlign.Left);
            if (!preview)
            {
                if (_countShown != _count) { _countShown = _count; _countText = RaceFormat.Count(_count, "time"); }
                p.Text(_countText, font, p.P.Muted, top, HAlign.Right, ellipsis: false);
            }
        }
    }
}
