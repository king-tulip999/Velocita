using System.Drawing;
using Core.Config;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class RpmOptions
{
    public const string Zones = "zones", Fade = "fade", Each = "each";
    public const string LightsKey = "lights", GreenKey = "zoneGreen", AmberKey = "zoneAmber", RedKey = "zoneRed",
        GreenFromKey = "zoneGreenFrom", AmberFromKey = "zoneAmberFrom", RedFromKey = "zoneRedFrom",
        FadeFromKey = "fadeFrom", FadeToKey = "fadeTo", BlinkKey = "rpmBlink", FlashKey = "rpmFlash",
        NeedleKey = "rpmNeedle", TicksKey = "rpmTicks", TickLabelsKey = "rpmTickLabels", TickLengthKey = "rpmTickLength",
        GearInkKey = "gearInk", SweepKey = "rpmSweep", MemoryKey = "rpmMemory";
    public const string FlashGauge = "gauge", FlashBorder = "border", FlashWidget = "widget";
    public const string NeedleStandard = "standard", NeedleThin = "thin", NeedleWide = "wide", NeedleGlow = "glow", NeedleNone = "none";
    public const string TicksAuto = "auto", TicksNone = "none";
    public const string LengthShort = "short", LengthNormal = "normal", LengthLong = "long";
    public const string InkPlain = "plain", InkGear = "gear", InkTiming = "timing";
    public const string AllCars = "all", ThisCar = "car";
    public const int LightSlots = 8;

    public static readonly string[] LightKeys = { "lightColor1", "lightColor2", "lightColor3", "lightColor4", "lightColor5", "lightColor6", "lightColor7", "lightColor8" };
    public static readonly string[] GearKeys = { "gearColorR", "gearColorN", "gearColor1", "gearColor2", "gearColor3", "gearColor4", "gearColor5", "gearColor6", "gearColor7", "gearColor8" };
    private static readonly string[] GearLabels = { "R", "N", "1", "2", "3", "4", "5", "6", "7", "8" };

    public static readonly HudChoice[] OwnSets =
    {
        new(Zones, "Your own zones", "Pick the color and the start of the green, amber and red bands"),
        new(Fade, "Fade", "From a start color to an end color along the lights"),
        new(Each, "Pick each light", "Up to 8 colors, spread evenly along the lights"),
    };

    public static HudOption[] Colors() => new[]
    {
        HudOption.Color(GreenKey, "Green band color", "Empty uses the theme's color"),
        HudOption.Int(GreenFromKey, "Green from", 0, 0, 100, "%", "0% is the first shift light, 100% the shift point") with { Slider = true },
        HudOption.Color(AmberKey, "Amber band color"),
        HudOption.Int(AmberFromKey, "Amber from", 42, 0, 100, "%") with { Slider = true },
        HudOption.Color(RedKey, "Red band color"),
        HudOption.Int(RedFromKey, "Red from", 75, 0, 100, "%") with { Slider = true },
        HudOption.Color(FadeFromKey, "Start color", "Empty uses the theme's green"),
        HudOption.Color(FadeToKey, "End color", "Empty uses the theme's red"),
        HudOption.Color(LightKeys[0], "1"), HudOption.Color(LightKeys[1], "2"), HudOption.Color(LightKeys[2], "3"), HudOption.Color(LightKeys[3], "4"),
        HudOption.Color(LightKeys[4], "5"), HudOption.Color(LightKeys[5], "6"), HudOption.Color(LightKeys[6], "7"), HudOption.Color(LightKeys[7], "8"),
        HudOption.Color(BlinkKey, "Blink color", "At the shift point; empty keeps the light set's own"),
    };

    public static HudOption Flash() => HudOption.Choice(FlashKey, "Shift flash", FlashGauge,
        new HudChoice(FlashGauge, "Gauge only", "Only the gauge flashes at the shift point"),
        new HudChoice(FlashBorder, "Border", "The widget's border flashes too"),
        new HudChoice(FlashWidget, "Whole widget", "The whole widget pulses too"));

    public static HudOption[] NeedleAndTicks() => new[]
    {
        HudOption.Choice(NeedleKey, "Needle", NeedleStandard, new HudChoice(NeedleStandard, "Standard"), new HudChoice(NeedleThin, "Thin"), new HudChoice(NeedleWide, "Wide"),
            new HudChoice(NeedleGlow, "Glowing tip"), new HudChoice(NeedleNone, "No needle", "The fill only")),
        HudOption.Choice(TicksKey, "Tick marks", TicksAuto, new HudChoice(TicksAuto, "Automatic", "Every 1,000 RPM, or 2,000 on high-revving cars"),
            new HudChoice("250", "Every 250 RPM"), new HudChoice("500", "Every 500 RPM"), new HudChoice("1000", "Every 1,000 RPM"), new HudChoice("2000", "Every 2,000 RPM"), new HudChoice(TicksNone, "None")),
        HudOption.Bool(TickLabelsKey, "Tick numbers", true),
        HudOption.Choice(TickLengthKey, "Tick length", LengthNormal, new HudChoice(LengthShort, "Short"), new HudChoice(LengthNormal, "Normal"), new HudChoice(LengthLong, "Long")),
    };

    public static HudOption[] GearInk()
    {
        var list = new List<HudOption>
        {
            HudOption.Choice(GearInkKey, "Gear color", InkPlain, new HudChoice(InkPlain, "Plain"), new HudChoice(InkGear, "By gear", "Pick a color for each gear"),
                new HudChoice(InkTiming, "Shift timing", "After each upshift: amber if early, green on time, red if late, against your usual shift points")),
        };
        for (int i = 0; i < GearKeys.Length; i++) list.Add(HudOption.Color(GearKeys[i], GearLabels[i]));
        return list.ToArray();
    }

    public static HudOption Sweep() => HudOption.Bool(SweepKey, "Start-up sweep", false, "The gauge sweeps to the top and back when you get in the car");

    public static HudOption Memory() => HudOption.Choice(MemoryKey, "Keep for", AllCars, new HudChoice(AllCars, "All cars"), new HudChoice(ThisCar, "This car only")) with { Help = "This car only: light colors, color bands, shift points and gear colors are kept for each car you drive; a car you haven't driven yet starts from what's set now" };

    public static bool OwnSet(string set) => set is Zones or Fade or Each;

    public static bool HasNeedle(string look) => look is Tach.Arc or Tach.HalfMoon or Tach.Analog;

    public static bool HasTicks(string look) => look is Tach.Arc or Tach.HalfMoon or Tach.Analog or Tach.Vertical or Tach.Curved;

    public static bool HasTickNumbers(string look) => look is Tach.Arc or Tach.HalfMoon or Tach.Analog or Tach.Vertical;

    public static int TickStep(string ticks) => ticks switch
    {
        TicksNone => 0,
        "250" => 250, "500" => 500, "1000" => 1000, "2000" => 2000,
        _ => -1,
    };

    public static float TickLength(string length) => length switch { LengthShort => 0.6f, LengthLong => 1.6f, _ => 1f };

    public static int Band(double pos, double greenFrom, double amberFrom, double redFrom)
    {
        if (pos >= redFrom) return 3;
        if (pos >= amberFrom) return 2;
        return pos >= greenFrom ? 1 : 0;
    }

    public static int Slot(double pos, int count) => count <= 0 ? -1 : Math.Clamp((int)Math.Floor(Math.Clamp(pos, 0, 1) * count), 0, count - 1);

    public static int GearSlot(int? gear) => gear switch { null => -1, < 0 => 0, 0 => 1, > 8 => -1, _ => gear.Value + 1 };
}

internal sealed class RpmStyle
{
    public string Lights = Tach.Classic;
    public bool Night;
    public Color? Green, Amber, Red, FadeFrom, FadeTo, Blink;
    public double GreenFrom, AmberFrom = 5 / 12.0, RedFrom = 9 / 12.0;
    public readonly Color[] Each = new Color[RpmOptions.LightSlots];
    public int EachCount;
    public string Flash = RpmOptions.FlashGauge, Needle = RpmOptions.NeedleStandard, GearInk = RpmOptions.InkPlain;
    public int Ticks = -1;
    public bool TickLabels = true, Sweep;
    public float TickLength = 1;
    public float GearScale = 1, GearShift;
    public readonly Color?[] Gears = new Color?[RpmOptions.GearKeys.Length];

    public bool Zoned => Lights == RpmOptions.Zones;

    public void Read(HudOptions o, bool night)
    {
        Night = night;
        Lights = o.Choice(RpmOptions.LightsKey);
        if (Lights.Length == 0) Lights = Tach.Classic;
        Green = Pick(o, RpmOptions.GreenKey);
        Amber = Pick(o, RpmOptions.AmberKey);
        Red = Pick(o, RpmOptions.RedKey);
        FadeFrom = Pick(o, RpmOptions.FadeFromKey);
        FadeTo = Pick(o, RpmOptions.FadeToKey);
        Blink = Pick(o, RpmOptions.BlinkKey);
        if (o.Option(RpmOptions.GreenFromKey) is not null)
        {
            GreenFrom = o.Int(RpmOptions.GreenFromKey) / 100.0;
            AmberFrom = Math.Max(GreenFrom, o.Int(RpmOptions.AmberFromKey) / 100.0);
            RedFrom = Math.Max(AmberFrom, o.Int(RpmOptions.RedFromKey) / 100.0);
        }
        EachCount = 0;
        for (int i = 0; i < RpmOptions.LightKeys.Length; i++)
            if (Pick(o, RpmOptions.LightKeys[i]) is { } c) Each[EachCount++] = c;
        Flash = Known(o.Choice(RpmOptions.FlashKey), RpmOptions.FlashGauge);
        Needle = Known(o.Choice(RpmOptions.NeedleKey), RpmOptions.NeedleStandard);
        Ticks = o.Option(RpmOptions.TicksKey) is null ? -1 : RpmOptions.TickStep(o.Choice(RpmOptions.TicksKey));
        TickLabels = o.Option(RpmOptions.TickLabelsKey) is null || o.Bool(RpmOptions.TickLabelsKey);
        TickLength = RpmOptions.TickLength(o.Choice(RpmOptions.TickLengthKey));
        GearInk = Known(o.Choice(RpmOptions.GearInkKey), RpmOptions.InkPlain);
        for (int i = 0; i < Gears.Length; i++) Gears[i] = GearInk == RpmOptions.InkGear ? Pick(o, RpmOptions.GearKeys[i]) : null;
        Sweep = o.Option(RpmOptions.SweepKey) is not null && o.Bool(RpmOptions.SweepKey);
        GearScale = o.Option(InputsOptions.GearSizeKey) is null ? 1 : Math.Clamp(o.Int(InputsOptions.GearSizeKey) / 100f, 0.6f, 1.6f);
        GearShift = o.Option(InputsOptions.GearPlaceKey) is null ? 0 : InputsOptions.GearShift(o.Choice(InputsOptions.GearPlaceKey));
    }

    private static string Known(string value, string fallback) => value.Length == 0 ? fallback : value;

    private Color? Pick(HudOptions o, string key) => Night ? null : o.ColorOf(key);

    public Color? Own(HudPainter p, double pos)
    {
        if (Night && RpmOptions.OwnSet(Lights)) return HudPalette.Mix(p.P.Muted, p.P.Heading, Math.Clamp(pos, 0, 1));
        switch (Lights)
        {
            case RpmOptions.Zones:
                return RpmOptions.Band(pos, GreenFrom, AmberFrom, RedFrom) switch
                {
                    0 => HudPalette.Mix(p.P.Heading, p.P.Muted, 0.3),
                    1 => Green ?? p.P.Good,
                    2 => Amber ?? p.P.Warn,
                    _ => Red ?? p.P.Danger,
                };
            case RpmOptions.Fade:
                return HudPalette.Mix(FadeFrom ?? p.P.Good, FadeTo ?? p.P.Danger, Math.Clamp(pos, 0, 1));
            case RpmOptions.Each:
                return EachCount > 0 ? Each[RpmOptions.Slot(pos, EachCount)] : null;
            default:
                return null;
        }
    }

    public Color RedInk(HudPainter p) => Zoned && Red is { } r ? r : p.P.Danger;

    public double RedLine(double red, double first, double shift) => Zoned && shift > first ? Math.Min(red, first + RedFrom * (shift - first)) : red;

    public Color? GearColor(int? gear) => RpmOptions.GearSlot(gear) is >= 0 and var i ? Gears[i] : null;
}

internal static class ShiftTiming
{
    public const int None = 0, Early = 1, OnTime = 2, Late = 3;
    public const double HoldSeconds = 2;

    public static int Judge(double rpm, ShiftBand band, double shift)
    {
        if (!(rpm > 0)) return None;
        if (band.Known && band.Hi > band.Lo) return rpm < band.Lo ? Early : rpm > band.Hi ? Late : OnTime;
        if (shift <= 0) return None;
        return rpm < shift * 0.97 ? Early : rpm > shift * 1.02 ? Late : OnTime;
    }
}

internal sealed class GearInk
{
    private int? _gear;
    private double _peak, _peakAt = double.NegativeInfinity, _verdictAt = double.NegativeInfinity;
    private long _seq = long.MinValue;
    private int _verdict;

    public void Update(HudView v, HudPainter p, RpmStyle s, double shift)
    {
        var f = v.Frame;
        if (f.Sequence == _seq) return;
        _seq = f.Sequence;
        double now = v.Now, rpm = f.Rpm ?? 0;
        if (s.GearInk == RpmOptions.InkTiming && _gear is { } last && f.Gear is { } g && last >= 1 && g == last + 1)
        {
            _verdict = ShiftTiming.Judge(_peak, ShiftWindow.Of(v, p, last), shift);
            _verdictAt = now;
        }
        if (f.Gear != _gear || now - _peakAt > 0.5 || rpm >= _peak) { _peak = rpm; _peakAt = now; }
        _gear = f.Gear;
    }

    public Color Of(HudPainter p, RpmStyle s, int? gear, double now, Color plain)
    {
        if (s.GearInk == RpmOptions.InkGear) return s.GearColor(gear) ?? plain;
        if (s.GearInk != RpmOptions.InkTiming || now - _verdictAt > ShiftTiming.HoldSeconds || now < _verdictAt) return plain;
        if (p.P.Night) return _verdict switch { ShiftTiming.Early => p.P.Muted, ShiftTiming.Late => p.P.Danger, _ => plain };
        return _verdict switch { ShiftTiming.Early => p.P.Warn, ShiftTiming.OnTime => p.P.Good, ShiftTiming.Late => p.P.Danger, _ => plain };
    }
}

internal sealed class StartSweep
{
    public const double Seconds = 1.6;
    private bool? _in;
    private double _at = double.NegativeInfinity;

    public double? Fraction(bool inCar, double now, bool enabled)
    {
        bool was = _in ?? inCar;
        _in = inCar;
        if (!enabled) { _at = double.NegativeInfinity; return null; }
        if (inCar && !was) _at = now;
        double t = now - _at;
        return t >= 0 && t <= Seconds ? Shape(t / Seconds) : null;
    }

    internal static double Shape(double x)
    {
        double k = x < 0.5 ? x * 2 : (1 - x) * 2;
        k = Math.Clamp(k, 0, 1);
        return k * k * (3 - 2 * k);
    }

    public static bool InCar(TelemetryFrame f) => f.Status == SimStatus.Connected && f.IsOnTrack && !f.IsReplayPlaying;
}

internal static class RpmFlash
{
    public static void Draw(HudPainter p, RpmStyle s, RectangleF box, bool atShift, double now)
    {
        if (!atShift || s.Flash == RpmOptions.FlashGauge) return;
        var c = Tach.ShiftColor(p, s.Lights, s);
        float radius = Math.Min(p.Look.Corner, Math.Min(box.Width, box.Height) / 2);
        double wave = p.NoFlash ? 0.6 : 0.5 + 0.5 * Math.Sin(now * Math.PI * 2 * 4);
        double calm = p.P.Night ? 0.5 : 1;
        if (s.Flash == RpmOptions.FlashBorder)
        {
            float w = Math.Max(1.5f, Math.Min(box.Width, box.Height) * 0.03f) * (p.P.Night ? 0.7f : 1);
            var edge = RectangleF.Inflate(box, -w / 2, -w / 2);
            p.Outline(edge, HudPalette.Alpha(c, (int)(255 * calm * (0.35 + 0.65 * wave))), w, radius);
            return;
        }
        p.Fill(box, HudPalette.Alpha(c, (int)(60 * calm * wave)), radius);
    }
}

internal static class RpmMemory
{
    public const string NowKey = "rpmCarNow", StashPrefix = "rpmCar:", BaseCar = "*";

    public static readonly string[] Keys = BuildKeys();

    private static string[] BuildKeys()
    {
        var keys = new List<string>
        {
            RpmOptions.LightsKey, RpmOptions.GreenKey, RpmOptions.AmberKey, RpmOptions.RedKey, RpmOptions.GreenFromKey, RpmOptions.AmberFromKey, RpmOptions.RedFromKey,
            RpmOptions.FadeFromKey, RpmOptions.FadeToKey, RpmOptions.BlinkKey, RpmOptions.GearInkKey, "shiftPoint",
        };
        keys.AddRange(RpmOptions.LightKeys);
        keys.AddRange(RpmOptions.GearKeys);
        keys.AddRange(InputsWidget.ShiftKeys.Where(k => k.Length > 0));
        return keys.ToArray();
    }

    public static string Pack(IReadOnlyDictionary<string, string> options)
    {
        var parts = new List<string>();
        foreach (var k in Keys)
            if (options.TryGetValue(k, out var v) && v is not null && v.IndexOfAny(new[] { ';', '=' }) < 0) parts.Add(k + "=" + v);
        return string.Join(";", parts);
    }

    public static void Unpack(IDictionary<string, string> options, string packed)
    {
        foreach (var k in Keys) options.Remove(k);
        foreach (var part in packed.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string key = part[..eq];
            if (Keys.Contains(key, StringComparer.OrdinalIgnoreCase)) options[key] = part[(eq + 1)..];
        }
    }

    public static bool Swap(HudWidgetConfig w, string car)
    {
        bool changed = SwapOne(w.Options, car);
        if (w.Parts is { } parts)
            foreach (var part in parts) changed |= SwapOne(part.Options, car);
        return changed;
    }

    internal static bool SwapOne(Dictionary<string, string> o, string car)
    {
        if (car.Length == 0 || !o.TryGetValue(RpmOptions.MemoryKey, out var mode) || mode != RpmOptions.ThisCar) return false;
        string now = o.GetValueOrDefault(NowKey) ?? "";
        if (string.Equals(now, car, StringComparison.OrdinalIgnoreCase)) return false;
        string live = Pack(o);
        if (now.Length == 0) o[StashPrefix + BaseCar] = live;
        else
        {
            o[StashPrefix + now] = live;
            if (o.TryGetValue(StashPrefix + car, out var mine)) Unpack(o, mine);
            else if (o.TryGetValue(StashPrefix + BaseCar, out var start)) Unpack(o, start);
        }
        o[NowKey] = car;
        return true;
    }

    public static string CarOf(TelemetryFrame f) => f.Session.Player?.CarPath is { Length: > 0 } path ? path.ToLowerInvariant().Replace(';', '_').Replace('=', '_') : "";
}
