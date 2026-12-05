using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal static class InputsOptions
{
    public const string ThrottleColorKey = "throttleColor", BrakeColorKey = "brakeColor", ClutchColorKey = "clutchColor", BrakeShadeKey = "brakeShade";
    public const string TraceSecondsKey = "traceSeconds", TraceWidthKey = "traceWidth", SteerTraceKey = "steerTrace";
    public const string WheelColorKey = "wheelColor", GearSizeKey = "gearSize", GearPlaceKey = "gearPlace", CutLightsKey = "cutLights";
    public const string EdgeGlowKey = "edgeGlow", EdgeGlowSizeKey = "edgeGlowSize";
    public const string SteerOver = "over", SteerBeside = "beside", SteerBelow = "below";
    public const string GearHigher = "higher", GearMiddle = "middle", GearLower = "lower";
    public const string RpmNumber = "number";
    public const int DefaultSeconds = 6, MaxSeconds = 20, DefaultWidth = 2;

    public static readonly string[] PedalColorKeys = { ThrottleColorKey, BrakeColorKey, ClutchColorKey };

    public static HudChoice NumberLook => new(RpmNumber, "RPM number", "Just the RPM as a number, with the gear beside it; no gauge");


    public static HudOption[] All() => new[]
    {
        HudOption.Color(ThrottleColorKey, "Throttle"),
        HudOption.Color(BrakeColorKey, "Brake"),
        HudOption.Color(ClutchColorKey, "Clutch"),
        HudOption.Bool(BrakeShadeKey, "Brake deepens with pressure", false, "Pale at a light touch, full color at a hard press"),
        HudOption.Int(TraceSecondsKey, "Seconds shown", DefaultSeconds, 2, MaxSeconds, Core.Services.CapsUnits.S) with { Slider = true },
        HudOption.Int(TraceWidthKey, "Line thickness", DefaultWidth, 1, 6, "PX") with { Slider = true },
        HudOption.Choice(SteerTraceKey, "Steering trace", SteerOver, new HudChoice(SteerOver, "Same trace"), new HudChoice(SteerBeside, "Beside"), new HudChoice(SteerBelow, "Below")),
        HudOption.Color(WheelColorKey, "Wheel color", "Empty uses the theme's color"),
        HudOption.Int(GearSizeKey, "Gear size", 100, 60, 160, "%") with { Slider = true },
        HudOption.Choice(GearPlaceKey, "Gear position", GearMiddle, new HudChoice(GearHigher, "Higher"), new HudChoice(GearMiddle, "Middle"), new HudChoice(GearLower, "Lower")),
        HudOption.Bool(CutLightsKey, "ABS light", false, "A small light in the corner of the trace that lights while ABS works"),
        HudOption.Bool(EdgeGlowKey, "Screen edge glow", false, "A thin glow around the edges of the screen the widget is on, at the shift point"),
        HudOption.Int(EdgeGlowSizeKey, "Glow width", 12, 4, 40, "PX") with { Slider = true },
    };

    public static float GearShift(string place) => place switch { GearHigher => -1, GearLower => 1, _ => 0 };

    public static double ShadeAmount(double brake) => 0.6 * (1 - Math.Clamp(brake, 0, 1));

}

internal readonly record struct EdgeGlow(Color Color, float Width, bool Still, bool Calm);

internal sealed partial class InputsWidget
{
    private Color? _ownThrottle, _ownBrake, _ownClutch, _wheelInk;
    private bool _brakeShade, _cutLights, _edgeOn;
    private double _traceSeconds = InputsOptions.DefaultSeconds;
    private float _traceWidth = InputsOptions.DefaultWidth, _edgeSize = 12;
    private string _steerTrace = InputsOptions.SteerOver;

    public EdgeGlow? Edge { get; private set; }

    private void ReadCustom(HudOptions o, bool night)
    {
        _ownThrottle = night ? null : o.ColorOf(InputsOptions.ThrottleColorKey);
        _ownBrake = night ? null : o.ColorOf(InputsOptions.BrakeColorKey);
        _ownClutch = night ? null : o.ColorOf(InputsOptions.ClutchColorKey);
        _wheelInk = night ? null : o.ColorOf(InputsOptions.WheelColorKey);
        _brakeShade = o.Bool(InputsOptions.BrakeShadeKey);
        _traceSeconds = Math.Clamp(o.Int(InputsOptions.TraceSecondsKey), 2, InputsOptions.MaxSeconds);
        _traceWidth = Math.Clamp(o.Int(InputsOptions.TraceWidthKey), 1, 6);
        _steerTrace = o.Choice(InputsOptions.SteerTraceKey);
        _cutLights = o.Bool(InputsOptions.CutLightsKey);
        _edgeOn = o.Bool(InputsOptions.EdgeGlowKey);
        _edgeSize = Math.Clamp(o.Int(InputsOptions.EdgeGlowSizeKey), 4, 40);
    }

    private static bool HasShow(HudOptions o, string id)
    {
        var on = o.Columns("show");
        for (int i = 0; i < on.Count; i++) if (on[i] == id) return true;
        return false;
    }

    private Color ThrottleInk(HudPainter p) => _ownThrottle ?? p.P.ThrottleInput;

    private Color BrakeInk(HudPainter p) => _ownBrake ?? p.P.BrakeInput;

    private Color ClutchInk(HudPainter p) => _ownClutch ?? p.P.ClutchInput;

    private Color ThrottleBar(HudPainter p, in Live live) => ThrottleInk(p);

    private Color ShadeBrake(HudPainter p, Color c, double? brake) =>
        _brakeShade && brake is { } b ? HudPalette.Mix(c, p.P.Muted, InputsOptions.ShadeAmount(b)) : c;

    private void UpdateEdge(HudPainter p, in Live live, bool bare)
    {
        Edge = _edgeOn && !bare && !p.IsPreview && live.Rpm is { } r && r >= live.Scale.Shift
            ? new EdgeGlow(Tach.ShiftColor(p, _lights, _style), _edgeSize, p.NoFlash, p.P.Night)
            : null;
    }

    private void CutLights(HudPainter p, RectangleF trace, in Live live)
    {
        if (!_cutLights || !_abs) return;
        var font = p.Font(S(7.5f), true);
        float h = p.LineHeight(font) + S(2), x = trace.X + S(4), y = trace.Y + S(3);
        Light(p, "ABS", live.Abs, p.P.AbsInput, x, y, h, font);
    }

    private float Light(HudPainter p, string word, bool on, Color color, float x, float y, float h, Font font)
    {
        float w = p.Measure(word, font) + S(8);
        var box = new RectangleF(x, y, w, h);
        float radius = Round(p, h / 2);
        if (on)
        {
            if (p.P.Dark && !p.ReducedGlow && !p.Terminal) p.Glow(box, color, radius);
            p.Fill(box, color, radius);
            p.Text(word, font, HudPalette.On(color), box, HAlign.Center, VAlign.Center, false);
        }
        else
        {
            p.Fill(box, p.Solid(p.Sunken(0.35), 170), radius);
            p.Text(word, font, p.P.Faint, box, HAlign.Center, VAlign.Center, false);
        }
        return w;
    }
}
