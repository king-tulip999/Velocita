using System.Drawing;
using System.Globalization;
using Core.Config;
using Core.SessionStats;
using Core.SimRacing.Race;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class InputsWidget
{
    private const float DialRow = 96, DialStrip = 26, DialGap = 6, DialTraceW = 270, DialBarW = 14, DialBarGap = 10, DialNumbers = 15, DialLabels = 13, DialRpmH = 8, DialRpmGap = 6, DialRpmMinW = 160, Pad = 8;
    private const float SteerMarkSweep = 26;
    private const int DialLights = 12;

    private readonly List<(string Label, string Value, Color? Color)> _extras = new();
    private readonly List<string> _extraIds = new();
    private static readonly string[] DialParts = { "content", "dial" }, DialRowParts = { "trace", "pedals" }, DialColumnParts = { "rpm", "main", "extras" };

    internal static float DialPedalsW(Shows on, string look = PedalLooks.Bars)
    {
        if (!on.AnyPedal) return 0;
        return look switch
        {
            PedalLooks.Rings => ((on.Brake || on.Clutch ? 1 : 0) + (on.Throttle ? 1 : 0)) * 46 - 6,
            PedalLooks.Mirror => 112,
            PedalLooks.Tubes => on.Pedals * (18 + DialBarGap) - DialBarGap,
            PedalLooks.Gauges => on.Pedals * (PedalLooks.GaugeW + PedalLooks.GaugeGap) - PedalLooks.GaugeGap,
            PedalLooks.Dots => on.Pedals * (PedalLooks.DotW + PedalLooks.DotGap) - PedalLooks.DotGap,
            _ => on.Pedals * (DialBarW + DialBarGap) - DialBarGap,
        };
    }

    internal static float DialW(float h, string tach) => h * (tach == InputsOptions.RpmNumber ? RpmNumberAspect : Tach.Aspect(tach));

    internal static SizeF Padded(SizeF size) => new(size.Width + Pad * 2, size.Height + Pad * 2);

    internal static SizeF DialSize(Shows on, bool extras, string tach = Tach.Dial, string pedalLook = PedalLooks.Bars, string steerTrace = InputsOptions.SteerOver)
    {
        float h = DialRow + (extras ? DialGap + DialStrip : 0);
        float pedals = DialPedalsW(on, pedalLook), trace = on.TraceGraph ? DialTraceW + SteerExtraW(on, steerTrace) : 0;
        float content = pedals + trace + (pedals > 0 && trace > 0 ? 8 : 0);
        if (on.Rpm && tach == Tach.Dial) content = Math.Max(content, DialRpmMinW);
        if (extras) content = Math.Max(content, 240);
        float dial = on.GearDial || tach != Tach.Dial ? DialW(h, tach) + (content > 0 ? 8 : 0) : 0;
        return new SizeF(Math.Max(60, dial + content), h);
    }

    private float _traceW = DialTraceW;

    private void DrawDial(HudPainter p, HudView v, in Live live, bool traceOnly)
    {
        var extras = traceOnly ? Array.Empty<string>() : v.Options.Columns("extras");
        var size = traceOnly ? BareSize(_on, _steerTrace) : DialSize(_on, extras.Count > 0, _tach, _pedalLook, _steerTrace);
        _traceW = DialTraceW + SteerExtraW(_on, _steerTrace);
        var b = p.Bounds;
        if (_on.TraceGraph && b.Height > 0)
        {
            float spare = b.Width * (size.Height + Pad * 2) / b.Height - (size.Width + Pad * 2);
            if (spare > 0)
            {
                _traceW += spare;
                size = new SizeF(size.Width + spare, size.Height);
            }
        }
        Fit(p, size.Width + Pad * 2, size.Height + Pad * 2);
        p.Panel();
        _ox += S(Pad);
        _oy += S(Pad);
        bool dial = (_on.GearDial || _tach != Tach.Dial) && !traceOnly;
        float dialW = DialW(size.Height, _tach);
        float contentW = dial ? Math.Max(0, size.Width - dialW - 8) : size.Width;
        float shift = 0;
        if (dial && contentW > 0)
        {
            var ids = DialParts;
            const string group = "inputs.gear";
            Span<RectangleF> boxes = stackalloc RectangleF[2];
            Span<float> sizes = stackalloc float[2];
            sizes[1] = S(dialW);
            sizes[0] = S(contentW);
            p.Arrange(v, group, At(0, 0, size.Width, size.Height), true, S(8), ids, sizes, boxes);
            var dialBox = boxes[1];
            var contentBox = boxes[0];
            Gauge(p, v, live, dialBox);
            shift = contentBox.X - At(0, 0, 0, 0).X;
        }
        else if (dial) Gauge(p, v, live, At(0, 0, dialW, size.Height));
        _ox += shift;
        try { DrawDialContent(p, v, live, traceOnly, extras, contentW); }
        finally { _ox -= shift; }
    }

    private void DrawDialContent(HudPainter p, HudView v, in Live live, bool traceOnly, IReadOnlyList<string> extras, float contentW)
    {
        bool rpmBar = !traceOnly && _rpm && _tach == Tach.Dial;
        float top = rpmBar ? DialRpmH + DialRpmGap : 0, rowH = DialRow - top;
        var main = At(0, top, contentW, rowH);
        var strip = At(0, DialRow + DialGap, contentW, DialStrip);
        if (!traceOnly)
        {
            Span<RectangleF> parts = stackalloc RectangleF[3];
            Span<float> heights = stackalloc float[3];
            heights[0] = rpmBar ? S(DialRpmH) : -1;
            heights[1] = 0;
            heights[2] = extras.Count > 0 ? S(DialStrip) : -1;
            p.Arrange(v, "inputs.dial.column", At(0, 0, contentW, DialRow + (extras.Count > 0 ? DialGap + DialStrip : 0)), false, S(DialGap), DialColumnParts, heights, parts);
            main = parts[1];
            strip = parts[2];
            if (rpmBar) ShiftLights(p, live, parts[0], DialLights, S(3));
        }
        float pedalsW = traceOnly ? 0 : DialPedalsW(_on, _pedalLook);
        RectangleF trace = new(main.X, main.Y, S(_traceW), main.Height), pedals = new(main.X, main.Y, S(pedalsW), main.Height);
        if (_on.TraceGraph && pedalsW > 0)
        {
            Span<RectangleF> boxes = stackalloc RectangleF[2];
            Span<float> sizes = stackalloc float[2];
            sizes[0] = S(_traceW);
            sizes[1] = S(pedalsW);
            p.Arrange(v, "inputs.dial.row", new RectangleF(main.X, main.Y, S(_traceW + 8 + pedalsW), main.Height), true, S(8), DialRowParts, sizes, boxes);
            trace = boxes[0];
            pedals = boxes[1];
        }
        if (_on.TraceGraph) Traces(p, trace, live);
        if (pedalsW > 0)
        {
            if (_pedalLook == PedalLooks.Bars) DialPedals(p, live, pedals);
            else PedalLooks.Draw(p, _scratch, _slosh, _pedalLook, pedals, new PedalInput(live.Throttle, live.Brake, live.Clutch, _throttle, _brake, _clutch,
                BrakeColor(p, live), _peakOn ? _peak : 0, _pedalLabels, live.Now, S(1), ThrottleBar(p, live), ClutchInk(p)));
        }
        if (extras.Count == 0) return;
        p.Panel(strip);
        _extras.Clear();
        _extraIds.Clear();
        foreach (var id in extras)
        {
            if (HudChannels.Find(id) is not { } channel) continue;
            _extras.Add((ExtraLabel(id, channel.Label), HudChannels.Format(channel, v, withUnit: true), null));
            _extraIds.Add(id);
        }
        p.Strip(strip, _extras, "extras", _extraIds);
    }

    private static string ExtraLabel(string id, string label) => id switch
    {
        "air" => "Air", "track" => "Track", "best" => "Best", "last" => "Last", "bias" => "Bias", "tc" => "TC", "abs" => "ABS",
        "fuelPct" => "Fuel", "incidents" => "Inc", "lapNumber" => "Lap", "lapsLeft" => "Left", "position" => "Pos", "rpm" => "RPM",
        "timeLeft" => "Time", "speed" => "Speed", "steer" => "Steer", "wetness" => "Wet", "battery" => "Batt", "deltaBest" => "Delta",
        _ => label,
    };

    private void DialGraph(HudPainter p, RectangleF r, double now, int what = TraceAll)
    {
        bool glow = p.P.Dark && !p.ReducedGlow && !p.Terminal;
        double window = _traceSeconds;
        bool pedals = what != TraceSteer, steering = _steering && what != TracePedals;
        float line = S(_traceWidth), halo = S(_traceWidth + 3);
        Color throttle = ThrottleInk(p), brake = BrakeInk(p);
        if (pedals && _coast) Shade(p, r, now, window, false, HudPalette.Alpha(p.P.Muted, 38));
        if (pedals && _trail) Shade(p, r, now, window, true, HudPalette.Alpha(p.P.Plum, 70));
        if (pedals && _ghost && _best is { } best)
        {
            if (_brake) Ghost(p, r, now, window, best, TraceChannel.Brake, HudPalette.Alpha(brake, 120));
            if (_throttle) Ghost(p, r, now, window, best, TraceChannel.Throttle, HudPalette.Alpha(throttle, 120));
        }
        if (p.Terminal) TerminalGrid(p, r);
        else if (pedals && _throttle) Area(p, r, now, window, 0, HudPalette.Alpha(throttle, p.P.Night ? 28 : 50));
        if (pedals && _brake && !p.Terminal) Area(p, r, now, window, 1, HudPalette.Alpha(brake, 60));
        if (steering) Lines(p, r, now, window, 3, HudPalette.Alpha(p.P.SteerInput, 210), null, line);
        if (!pedals) return;
        if (_clutch) Lines(p, r, now, window, 2, ClutchInk(p), null, Math.Max(S(1), line * 0.8f));
        if (_brake)
        {
            if (glow) Lines(p, r, now, window, 1, HudPalette.Alpha(brake, 60), _abs ? HudPalette.Alpha(p.P.AbsInput, 60) : null, halo);
            Lines(p, r, now, window, 1, brake, _abs ? p.P.AbsInput : null, line);
        }
        if (_throttle)
        {
            if (glow) Lines(p, r, now, window, 0, HudPalette.Alpha(throttle, 60), null, halo);
            Lines(p, r, now, window, 0, throttle, null, line);
        }
    }

    private static void TerminalGrid(HudPainter p, RectangleF r)
    {
        var dot = HudPalette.Alpha(p.P.LineStrong, 150);
        float step = Math.Max(4, p.Density * 4);
        for (int q = 1; q < 4; q++)
        {
            float y = p.Snap(r.Y + r.Height * q / 4);
            for (float x = r.X; x < r.Right; x += step) p.Line(x, y, Math.Min(r.Right, x + 1), y, dot, 1);
        }
        for (int q = 1; q < 6; q++)
        {
            float x = p.Snap(r.X + r.Width * q / 6);
            for (float y = r.Y; y < r.Bottom; y += step) p.Line(x, y, x, Math.Min(r.Bottom, y + 1), dot, 1);
        }
    }

    private void Gauge(HudPainter p, HudView v, in Live live, RectangleF r)
    {
        if (_tach == InputsOptions.RpmNumber) { RpmNumber(p, v, live, r); return; }
        if (_tach == Tach.Dial || !Tach.IsLook(_tach)) { GearDial(p, v, live, r); return; }
        var sc = live.Scale;
        var f = v.Frame;
        string? speed = _speed ? f.Speed is { } ms ? PooledText.Number("", RaceFormat.SpeedValue(ms, v.PlainSpeedUnits), "0", CultureInfo.InvariantCulture) : RaceFormat.Missing : null;
        string? unit = _speed ? v.PlainSpeedUnits == HudUnits.Imperial ? Units.Mph : Units.Kmh : null;
        double idle = f.Session.IdleRpm ?? sc.Min;
        bool lugging = ShiftLearn.Lugging(live.Rpm, f.Gear, live.Throttle, _gearBand.Land, idle, sc.Shift);
        var t = new TachInput(live.Rpm, sc.Min, sc.Max, sc.First, sc.Shift, sc.Blink, sc.ZoneFrom, live.Limiter, live.Now,
            _gear ? GearText(f.Gear) : null, GearColor(p, live, f.Gear), speed, unit, _lights, _band, lugging, false, _style);
        Tach.Draw(p, _scratch, _tach, r, t);
    }

    private void GearDial(HudPainter p, HudView v, in Live live, RectangleF r)
    {
        float d = r.Height, cx = r.X + d / 2, cy = r.Y + d / 2;
        p.Dot(cx, cy, d / 2, p.Solid(p.Sunken(0.35), 200));
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.LineStrong, 120), 1), r.Inflated(-0.5f, -0.5f));
        float ring = Math.Max(S(4), d * 0.07f);
        var arc = r.Inflated(-S(5) - ring / 2, -S(5) - ring / 2);
        if (_rpm)
        {
            p.G.DrawArc(p.Pen(HudPalette.Alpha(p.P.Muted, 40), ring), arc, 135, 270);
            var sc = live.Scale;
            double f = live.Rpm is { } rpm && sc.Max > sc.Min ? Math.Clamp((rpm - sc.Min) / (sc.Max - sc.Min), 0, 1) : 0;
            if (_band.Known && sc.Max > sc.Min)
            {
                float a = 135 + 270 * (float)Math.Clamp((_band.Lo - sc.Min) / (sc.Max - sc.Min), 0, 1), b = 135 + 270 * (float)Math.Clamp((_band.Hi - sc.Min) / (sc.Max - sc.Min), 0, 1);
                if (b - a < 3) { a = (a + b) / 2 - 1.5f; b = a + 3; }
                p.G.DrawArc(p.FlatPen(Tach.BandInk(p), S(2)), arc.Inflated(-ring / 2 - S(2), -ring / 2 - S(2)), a, b - a);
            }
            if (f > 0.005)
            {
                var col = ArcColor(p, live);
                if (p.P.Dark && !p.ReducedGlow && !p.Terminal) p.G.DrawArc(p.Pen(HudPalette.Alpha(col, 70), ring + S(5)), arc, 135, (float)(270 * f));
                p.G.DrawArc(p.Pen(col, ring), arc, 135, (float)(270 * f));
            }
        }
        bool wheel = _wheel != WheelShape.Mark;
        if (_steering && live.SteerDeg is { } steer && !wheel)
            p.G.DrawArc(p.Pen(_wheelInk ?? p.P.Heading, S(3)), r.Inflated(-S(1.5f), -S(1.5f)), 270 + (float)steer - SteerMarkSweep / 2, SteerMarkSweep);
        var face = r.Inflated(-S(5) - ring, -S(5) - ring);
        if (_steering && wheel)
        {
            float wr = face.Width / 2 - S(2);
            var wc = _wheelInk ?? p.P.SteerInput;
            var ink = new WheelShape.Ink(HudPalette.Alpha(wc, _wheelInk is null ? 85 : 150), HudPalette.Alpha(wc, _wheelInk is null ? 38 : 75), _wheelInk ?? p.P.Heading, HudPalette.Alpha(wc, _wheelInk is null ? 22 : 45), Math.Max(1.5f, S(3)), 0);
            WheelShape.Draw(p, _scratch.Poly, cx, cy, wr, (float)(live.SteerDeg ?? 0), _wheel, ink);
        }
        float fd = face.Height;
        var unit = p.Font(S(7.5f), true);
        float uh = p.LineHeight(unit);
        string speedUnit = v.PlainSpeedUnits == HudUnits.Imperial ? Units.Mph : Units.Kmh;
        string speed = v.Frame.Speed is { } ms ? PooledText.Number("", RaceFormat.SpeedValue(ms, v.PlainSpeedUnits), "0", CultureInfo.InvariantCulture) : RaceFormat.Missing;
        if (_gear)
        {
            float px = S(_speed ? 34 : 42) * _style.GearScale;
            float gh = p.DisplaySize("8", px).Height;
            float gy = (_speed ? face.Y + fd * 0.40f - gh / 2 : face.Y + (fd - gh) / 2) + _style.GearShift * fd * 0.14f;
            p.Display(GearText(v.Frame.Gear), px, GearColor(p, live, v.Frame.Gear), new RectangleF(face.X, gy, face.Width, gh), HAlign.Center, VAlign.Center);
            if (_speed)
            {
                var font = p.Font(S(11), true);
                float lh = p.LineHeight(font), sy = gy + gh + S(3);
                p.Text(speed, font, p.P.Heading, new RectangleF(face.X, sy, face.Width, lh), HAlign.Center, VAlign.Center, false);
                p.Text(speedUnit, unit, p.P.Faint, new RectangleF(face.X, sy + lh - S(2), face.Width, uh), HAlign.Center, VAlign.Center, false);
            }
            return;
        }
        if (!_speed) return;
        float spx = S(26), sh = p.DisplaySize("8", spx).Height, top = face.Y + fd * 0.42f - sh / 2;
        p.Display(speed, spx, p.P.Heading, new RectangleF(face.X, top, face.Width, sh), HAlign.Center, VAlign.Center);
        p.Text(speedUnit, unit, p.P.Faint, new RectangleF(face.X, top + sh + S(2), face.Width, uh), HAlign.Center, VAlign.Center, false);
        if (_rpm && live.Rpm is { } now)
        {
            var small = p.Font(S(8.5f), true);
            p.Text(PooledText.Number("", now / 1000, "0.0", CultureInfo.InvariantCulture, "k rpm"), small, p.P.Muted, new RectangleF(face.X, top + sh + S(2) + uh, face.Width, p.LineHeight(small)), HAlign.Center, VAlign.Center, false);
        }
    }

    private Color ArcColor(HudPainter p, in Live live)
    {
        var sc = live.Scale;
        double rpm = live.Rpm ?? 0;
        if (live.Limiter) return FlashOn(p, live.Now, LimiterHz) ? FlashColor(p) : p.P.Danger;
        if (_lights != Tach.Classic) return rpm >= sc.Shift ? Tach.ShiftColor(p, _lights, _style) : Tach.LightColor(p, _lights, sc.Shift > sc.First ? (rpm - sc.First) / (sc.Shift - sc.First) : 1, _style);
        if (rpm >= sc.Shift) return _style.Blink ?? p.P.Danger;
        return rpm >= sc.First + (sc.Shift - sc.First) * 0.6 ? p.P.Warn : p.P.Good;
    }

    private static readonly string[] PedalWords = { "Clu", "Brk", "Thr" };

    private void DialPedals(HudPainter p, in Live live, RectangleF r)
    {
        var font = p.Font(S(11), true);
        var word = p.Font(S(8), true);
        float numbers = S(DialNumbers), labels = _pedalLabels ? S(DialLabels) : 0;
        float x = r.X;
        if (_clutch) One(live.Clutch, ClutchInk(p), 0);
        if (_brake) One(live.Brake, BrakeColor(p, live), 1);
        if (_throttle) One(live.Throttle, ThrottleBar(p, live), 2);

        void One(double? value, Color color, int which)
        {
            var label = new RectangleF(x - S(6), r.Y, S(DialBarW + 12), numbers);
            var ink = value is > 0.02 ? p.P.Heading : p.P.Muted;
            p.Text(value is { } pv ? PooledText.Number("", (long)Math.Round(pv * 100)) : RaceFormat.Missing, font, ink, label, HAlign.Center, VAlign.Center, false);
            var bar = new RectangleF(x, r.Y + numbers + S(2), S(DialBarW), r.Height - numbers - labels - S(4));
            float radius = p.Terminal ? 0 : Round(p, S(4));
            p.Fill(bar, HudPalette.Alpha(p.P.LineStrong, 90), radius);
            if (value is { } fv && fv > 0.005)
            {
                var lit = RectangleF.FromLTRB(bar.Left, bar.Bottom - (float)fv * bar.Height, bar.Right, bar.Bottom);
                p.Glow(lit, color, radius);
                p.Fill(lit, color, radius);
            }
            if (which == 1 && _peakOn && _peak > 0.03)
            {
                float py = bar.Bottom - (float)Math.Clamp(_peak, 0, 1) * bar.Height;
                p.Line(bar.X - S(2), py, bar.Right + S(2), py, p.P.Heading, S(1.6f));
            }
            if (_pedalLabels) p.Text(p.LabelText(PedalWords[which]), word, p.P.Faint, new RectangleF(x - S(6), bar.Bottom + S(2), S(DialBarW + 12), labels), HAlign.Center, VAlign.Center, false);
            x += S(DialBarW + DialBarGap);
        }
    }

    private LapTrace? _best;

    private void ReadBest(HudView v, HudPainter p) => _best = _ghost ? GhostLap.Of(v, p) : null;

    private void Shade(HudPainter p, RectangleF r, double now, double window, bool trail, Color c)
    {
        int start = (_head - _count + Capacity) % Capacity;
        float from = float.NaN, lastX = 0;
        for (int n = 0; n < _count; n++)
        {
            ref readonly var s = ref _ring[(start + n) % Capacity];
            double age = now - s.At;
            if (age > window || age < -0.5) continue;
            float x = r.Right - (float)(age / window) * r.Width;
            bool on = trail ? s.Trail : s.Coast;
            if (on && float.IsNaN(from)) from = x;
            else if (!on && !float.IsNaN(from))
            {
                p.Fill(RectangleF.FromLTRB(from, r.Y, x, r.Bottom), c);
                from = float.NaN;
            }
            lastX = x;
        }
        if (!float.IsNaN(from) && lastX > from) p.Fill(RectangleF.FromLTRB(from, r.Y, lastX, r.Bottom), c);
    }

    private void Ghost(HudPainter p, RectangleF r, double now, double window, LapTrace best, TraceChannel channel, Color c)
    {
        if (best.LengthM <= 0) return;
        _path.Reset();
        float inset = S(2), from = r.Bottom - inset, span = r.Height - inset * 2;
        int start = (_head - _count + Capacity) % Capacity;
        PointF last = default;
        double lastDist = double.NaN;
        bool have = false, open = false;
        for (int n = 0; n < _count; n++)
        {
            ref readonly var s = ref _ring[(start + n) % Capacity];
            double age = now - s.At;
            if (age > window || age < -0.5 || float.IsNaN(s.Dist)) { have = open = false; continue; }
            double d = s.Dist % best.LengthM;
            if (have && Math.Abs(d - lastDist) > 60) have = open = false;
            var pt = new PointF(r.Right - (float)(age / window) * r.Width, from - (float)Math.Clamp(best.At(channel, d) ?? 0, 0, 1) * span);
            if (have)
            {
                if (!open) { _path.StartFigure(); open = true; }
                _path.AddLine(last, pt);
            }
            last = pt;
            lastDist = d;
            have = true;
        }
        if (_path.PointCount > 1) p.G.DrawPath(p.Pen(c, S(1.4f)), _path);
    }
}
