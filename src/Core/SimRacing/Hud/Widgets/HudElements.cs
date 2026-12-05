using System.Drawing;
using System.Drawing.Drawing2D;
using Core.Config;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal enum ValueFormat { Number, LapTime, Delta, Clock, Percent, Gear }

internal sealed record ValueSource(string Id, string Label, string Group, Func<HudView, double?> Get, ValueFormat Format = ValueFormat.Number, int Decimals = 0, Func<HudView, string>? Unit = null, double Lo = 0, double Hi = 100);

internal static class HudElements
{
    public const string Prefix = "el.";

    private static string Temp(HudView v) => v.TempUnits == HudUnits.Imperial ? "°F" : "°C";
    private static double? T(HudView v, double? c) => c is { } x ? v.TempUnits == HudUnits.Imperial ? x * 9 / 5 + 32 : x : null;
    private static double? Avg(params double?[] xs) => xs.All(x => x is not null) && xs.Length > 0 ? xs.Average(x => x!.Value) : null;
    private static double? Tyre(HudView v, int i) => Avg(v.Frame.TyreTempInner[i], v.Frame.TyreTempMiddle[i], v.Frame.TyreTempOuter[i]);
    private static double? Wear(HudView v, int i) => Avg(v.Frame.TyreWearInner[i], v.Frame.TyreWearMiddle[i], v.Frame.TyreWearOuter[i]) is { } w ? w * 100 : null;
    private static double? Fuel(HudView v, double? litres) => litres is { } l ? v.FuelUnits == HudUnits.Imperial ? l * 0.264172 : l : null;
    private static string FuelUnit(HudView v) => v.FuelUnits == HudUnits.Imperial ? Units.Gal : Units.L;

    private static double? GapTo(HudView v, bool ahead)
    {
        var f = v.Frame;
        if (f.PlayerCarIdx < 0) return null;
        var rows = FieldOrder.Relative(f, 1, 1, true, profile: v.Race.Profile);
        int me = rows.FindIndex(r => r.IsPlayer);
        if (me < 0) return null;
        int at = ahead ? me - 1 : me + 1;
        return at >= 0 && at < rows.Count && rows[at].Gap is { } g ? Math.Abs(g) : null;
    }

    public static readonly ValueSource[] Sources =
    {
        new("speed", "Speed", "Car", v => v.Frame.Speed is { } s ? RaceFormat.SpeedValue(s, v.SpeedUnits) : null, Unit: v => RaceFormat.SpeedUnit(v.SpeedUnits), Hi: 320),
        new("rpm", "RPM", "Car", v => v.Frame.Rpm, Unit: _ => Units.Rpm, Hi: 9000),
        new("gear", "Gear", "Car", v => v.Frame.Gear, ValueFormat.Gear, Lo: -1, Hi: 8),
        new("throttle", "Throttle", "Car", v => v.Frame.Throttle * 100, ValueFormat.Percent),
        new("brake", "Brake", "Car", v => v.Frame.Brake * 100, ValueFormat.Percent),
        new("clutch", "Clutch", "Car", v => v.Frame.Clutch is { } c ? (1 - c) * 100 : null, ValueFormat.Percent),
        new("steering", "Steering", "Car", v => v.Frame.Steering is { } s ? -s * 180 / Math.PI : null, Unit: _ => "°", Lo: -450, Hi: 450),
        new("brakeBias", "Brake bias", "Car", v => v.Frame.BrakeBias, Decimals: 1, Unit: _ => "%", Lo: 40, Hi: 70),
        new("tc", "Traction control", "Car", v => v.Frame.TractionControl, Hi: 12),
        new("abs", "ABS", "Car", v => v.Frame.Abs, Hi: 12),
        new("engineMap", "Engine map", "Car", v => v.Frame.EngineMap, Hi: 12),
        new("waterTemp", "Water temp", "Car", v => T(v, v.Frame.WaterTemp), Unit: Temp, Lo: 40, Hi: 120),
        new("oilTemp", "Oil temp", "Car", v => T(v, v.Frame.OilTemp), Unit: Temp, Lo: 40, Hi: 140),
        new("oilPress", "Oil pressure", "Car", v => v.Frame.OilPress, Decimals: 1, Unit: _ => "BAR", Hi: 8),
        new("voltage", "Voltage", "Car", v => v.Frame.Voltage, Decimals: 1, Unit: _ => "V", Lo: 10, Hi: 15),
        new("latG", "Lateral G", "Car", v => v.Frame.LatAccel / 9.81, Decimals: 2, Unit: _ => "G", Lo: -3, Hi: 3),
        new("longG", "Braking / accel G", "Car", v => v.Frame.LongAccel / 9.81, Decimals: 2, Unit: _ => "G", Lo: -3, Hi: 3),
        new("battery", "Battery", "Car", v => v.Frame.BatteryPct * 100, ValueFormat.Percent),
        new("tempLF", "Tire temp LF", "Tires", v => T(v, Tyre(v, 0)), Unit: Temp, Lo: 40, Hi: 120),
        new("tempRF", "Tire temp RF", "Tires", v => T(v, Tyre(v, 1)), Unit: Temp, Lo: 40, Hi: 120),
        new("tempLR", "Tire temp LR", "Tires", v => T(v, Tyre(v, 2)), Unit: Temp, Lo: 40, Hi: 120),
        new("tempRR", "Tire temp RR", "Tires", v => T(v, Tyre(v, 3)), Unit: Temp, Lo: 40, Hi: 120),
        new("wearLF", "Tire left LF", "Tires", v => Wear(v, 0), ValueFormat.Percent),
        new("wearRF", "Tire left RF", "Tires", v => Wear(v, 1), ValueFormat.Percent),
        new("wearLR", "Tire left LR", "Tires", v => Wear(v, 2), ValueFormat.Percent),
        new("wearRR", "Tire left RR", "Tires", v => Wear(v, 3), ValueFormat.Percent),
        new("fuel", "Fuel", "Fuel", v => Fuel(v, v.Frame.Fuel), Decimals: 1, Unit: FuelUnit, Hi: 120),
        new("fuelPct", "Fuel tank", "Fuel", v => v.Frame.FuelPct * 100, ValueFormat.Percent),
        new("fuelPerLap", "Fuel per lap", "Fuel", v => Fuel(v, v.Race.FuelPerLap), Decimals: 2, Unit: FuelUnit, Hi: 6),
        new("fuelLaps", "Laps of fuel", "Fuel", v => v.Race.Fuel?.LapsOfFuel, Decimals: 1, Hi: 40),
        new("fuelToFinish", "Fuel to finish", "Fuel", v => Fuel(v, v.Race.Fuel?.ToFinish), Decimals: 1, Unit: FuelUnit, Hi: 120),
        new("fuelThisLap", "Fuel used this lap", "Fuel", v => Fuel(v, v.Race.FuelThisLap), Decimals: 2, Unit: FuelUnit, Hi: 6),
        new("lapCurrent", "Current lap", "Timing", v => v.Frame.LapCurrent, ValueFormat.LapTime),
        new("lapLast", "Last lap", "Timing", v => v.Frame.LapLast, ValueFormat.LapTime),
        new("lapBest", "Best lap", "Timing", v => v.Frame.LapBest, ValueFormat.LapTime),
        new("deltaBest", "Delta to best", "Timing", v => v.Frame.DeltaBestOk ? v.Frame.DeltaBest : null, ValueFormat.Delta, Lo: -2, Hi: 2),
        new("deltaSession", "Delta to session best", "Timing", v => v.Frame.DeltaSessionBestOk ? v.Frame.DeltaSessionBest : null, ValueFormat.Delta, Lo: -2, Hi: 2),
        new("deltaOptimal", "Delta to optimal", "Timing", v => v.Frame.DeltaOptimalOk ? v.Frame.DeltaOptimal : null, ValueFormat.Delta, Lo: -2, Hi: 2),
        new("lap", "Lap", "Race", v => v.Frame.Lap, Hi: 60),
        new("lapsLeft", "Laps left", "Race", v => v.Race.LapsToGo(v.Frame), Decimals: 1, Hi: 60),
        new("timeLeft", "Time left", "Race", v => v.Frame.SessionTimeRemain is { } t && t < 1e6 ? t : null, ValueFormat.Clock, Hi: 3600),
        new("position", "Position", "Race", v => v.Frame.PlayerPosition, Hi: 60),
        new("classPosition", "Class position", "Race", v => v.Frame.PlayerClassPosition, Hi: 60),
        new("gapAhead", "Gap ahead", "Race", v => GapTo(v, true), Decimals: 1, Unit: _ => Units.S, Hi: 5),
        new("gapBehind", "Gap behind", "Race", v => GapTo(v, false), Decimals: 1, Unit: _ => Units.S, Hi: 5),
        new("incidents", "Incidents", "Race", v => v.Frame.Incidents, Unit: _ => "X", Hi: 25),
        new("airTemp", "Air temp", "Track", v => T(v, v.Frame.AirTemp), Unit: Temp, Hi: 45),
        new("trackTemp", "Track temp", "Track", v => T(v, v.Frame.TrackTemp), Unit: Temp, Hi: 60),
        new("wind", "Wind speed", "Track", v => v.Frame.WindSpeed is { } s ? RaceFormat.SpeedValue(s, v.SpeedUnits) : null, Unit: v => RaceFormat.SpeedUnit(v.SpeedUnits), Hi: 60),
        new("humidity", "Humidity", "Track", v => v.Frame.Humidity * 100, ValueFormat.Percent),
    };

    public static ValueSource Source(string id) => Sources.FirstOrDefault(s => s.Id == id) ?? Sources[0];

    public static string Text(ValueSource s, HudView v, double? value, int? decimals = null)
    {
        if (value is not { } x || !double.IsFinite(x)) return RaceFormat.Missing;
        int d = decimals ?? s.Decimals;
        return s.Format switch
        {
            ValueFormat.LapTime => RaceFormat.LapTime(x, Math.Clamp(decimals ?? 3, 0, 3)),
            ValueFormat.Delta => (x > 0 ? "+" : x < 0 ? "−" : "") + Math.Abs(x).ToString("0." + new string('0', Math.Clamp(decimals ?? 2, 1, 3)), System.Globalization.CultureInfo.InvariantCulture),
            ValueFormat.Clock => RaceFormat.Clock(x),
            ValueFormat.Gear => x < 0 ? "R" : x == 0 ? "N" : ((int)x).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ValueFormat.Percent => Math.Round(x).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%",
            _ => (x < 0 ? "−" : "") + Math.Abs(x).ToString(d <= 0 ? "0" : "0." + new string('0', d), System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    internal static readonly HudChoice[] Tones =
    {
        new("auto", "Automatic"), new("text", "White"), new("accent", "Accent"), new("good", "Green"),
        new("warn", "Yellow"), new("danger", "Red"), new("slate", "Blue"), new("plum", "Purple"),
    };

    public static Color Tone(HudPainter p, string id, Color auto) => id switch
    {
        "text" => p.P.Heading,
        "accent" => p.P.Accent,
        "good" => p.P.Good,
        "warn" => p.P.Warn,
        "danger" => p.P.Danger,
        "slate" => p.P.Slate,
        "plum" => p.P.Plum,
        _ => auto,
    };

    internal static HudOption ToneOption(string key = "tone", string label = "Color") => HudOption.Choice(key, label, "auto", Tones);

    internal static HudOption SourceOption(string value, string key = "src", string label = "Shows") =>
        HudOption.Choice(key, label, value, Sources.Select(s => new HudChoice(s.Id, s.Label, null, s.Group)).ToArray());

    internal static HudWidgetDef Def(string kind, string name, string description, double w, double h, double minW, double minH, Func<HudWidget> create, params HudOption[] options) =>
        new(Prefix + kind, name, description, w, h, create) { MinW = minW, MinH = minH, DefaultHz = 30, Options = options };

    public static readonly (string Group, HudWidgetDef[] Defs)[] Groups =
    {
        ("Basics", new[]
        {
            Def("value", "Value", "Any number from the car or race: a big number, a bar, a dial or a graph", 120, 64, 60, 30, () => new ValueElement(),
                SourceOption("speed"),
                HudOption.Choice("look", "Look", "number", new HudChoice("number", "Number"), new HudChoice("bar", "Bar"), new HudChoice("dial", "Dial"), new HudChoice("graph", "Graph")),
                HudOption.Bool("label", "Label", true),
                HudOption.Choice("align", "Align", "center", new HudChoice("left", "Left"), new HudChoice("center", "Center"), new HudChoice("right", "Right")),
                HudOption.Int("dec", "Decimals", -1, -1, 3, help: "-1 picks the usual amount"),
                ToneOption(),
                HudOption.Choice("rule", "Turns red when", "none", new HudChoice("none", "Never"), new HudChoice("below", "Below the limit"), new HudChoice("above", "Above the limit")),
                HudOption.Number("limit", "Limit", 3, -10000, 10000, 0.1)),
            Def("title", "Title bar", "A heading strip with your widget's name and the session on the right", 260, 26, 120, 20, () => new TitleElement(),
                HudOption.Choice("info", "Right side", "session", new HudChoice("session", "Position, lap, time left"), new HudChoice("track", "Track and air temp"), new HudChoice("none", "Nothing")),
                HudOption.Bool("mark", "Accent mark", true)),
            Def("text", "Text", "Your own words with live values: Fuel {fuel}, {fuelLaps:1} laps", 120, 28, 40, 18, () => new TextElement(),
                HudOption.Choice("align", "Align", "left", new HudChoice("left", "Left"), new HudChoice("center", "Center"), new HudChoice("right", "Right")),
                HudOption.Bool("bold", "Bold", true),
                HudOption.Bool("caps", "Capitals", true),
                HudOption.Bool("units", "Units after values", true, "Off: write your own, like Fuel {fuel} L"),
                ToneOption()),
            CreatorParts.Panel,
            CreatorParts.Line,
            CreatorParts.Image,
        }),
        ("Timing", new[]
        {
            Def("delta", "Delta bar", "Gaining or losing against your best lap, as a bar from the middle", 260, 34, 100, 24, () => new DeltaElement(),
                HudOption.Choice("ref", "Against", "deltaBest", new HudChoice("deltaBest", "My best lap"), new HudChoice("deltaSession", "Session best"), new HudChoice("deltaOptimal", "Optimal lap")),
                HudOption.Number("range", "Full bar", 1, 0.2, 5, 0.1, Units.S),
                HudOption.Bool("number", "Number", true)),
            Def("graph", "Delta trace", "The delta over the last part of the lap as a line", 240, 70, 120, 40, () => new TraceElement("delta"),
                HudOption.Choice("ref", "Against", "deltaBest", new HudChoice("deltaBest", "My best lap"), new HudChoice("deltaSession", "Session best"), new HudChoice("deltaOptimal", "Optimal lap"))),
            Def("laptimes", "Lap times", "Current, last and best lap in rows", 160, 66, 120, 54, () => new LapTimesElement(),
                HudOption.Bool("current", "Current lap", true), HudOption.Bool("last", "Last lap", true), HudOption.Bool("best", "Best lap", true), HudOption.Bool("delta", "Delta to best", false)),
            CreatorParts.Clock,
            Def("sectors", "Sectors", "This lap's sectors: purple best, green faster than your best lap, yellow slower", 220, 30, 100, 18, () => new SectorsElement(),
                HudOption.Choice("show", "Shows", "times", new HudChoice("times", "Times"), new HudChoice("delta", "Gap to my best"), new HudChoice("names", "Sector names"))),
            Def("laphistory", "Lap history", "Your recent laps with the gap to your best; taller shows more laps", 170, 110, 170, 62, () => new LapHistoryElement(),
                HudOption.Bool("head", "Heading", true), HudOption.Int("row", "Row height", 20, 14, 60, "PX")),
            Def("spread", "Lap time spread", "How even your laps are: best, average and spread with a dot per lap", 200, 64, 140, 44, () => new SpreadElement()),
            Def("session", "Session", "Session name with laps or time left", 200, 34, 120, 22, () => new SessionElement(),
                HudOption.Choice("show", "Shows", "auto", new HudChoice("auto", "Automatic"), new HudChoice("time", "Time left"), new HudChoice("laps", "Laps left")), HudOption.Bool("label", "Session name", true)),
            CreatorParts.Stopwatch,
            CreatorParts.Countdown,
            CreatorParts.Target,
            CreatorParts.Ghost,
        }),
        ("Car", new[]
        {
            Def("gear", "Gear", "The gear, with RPM around it and the speed below", 110, 110, 70, 70, () => new GearElement(),
                new[]
                {
                    HudOption.Choice("look", "Look", "dial", new[] { new HudChoice("dial", "Dial"), new HudChoice("number", "Number only") }.Concat(Tach.Looks).ToArray()),
                    HudOption.Bool("speed", "Speed", true), HudOption.Bool("rpm", "RPM", false, "Dial and number only: the other looks always show the RPM"),
                    HudOption.Choice("lights", "Light colors", Tach.Classic, Tach.LightSets),
                    HudOption.Bool("window", "Shift window", false, "Marks where you shift up in each gear on your fastest clean laps"),
                }.Concat(RpmOptions.Colors()).Append(RpmOptions.Flash()).Append(RpmOptions.Sweep()).Concat(RpmOptions.NeedleAndTicks()).Concat(RpmOptions.GearInk()).Append(RpmOptions.Memory()).ToArray())
                with { Editor = RpmParts.GearEditor },
            Def("shift", "Shift lights", "The car's own shift light points as a row of lights", 240, 22, 80, 12, () => new ShiftElement(),
                new[]
                {
                    HudOption.Int("size", "Light width", 20, 8, 60, "PX", "Longer shift lights get more lights instead of wider ones"),
                    HudOption.Choice("look", "Look", "blocks", new HudChoice("blocks", "Blocks"), new HudChoice("dots", "Dots"),
                        new HudChoice(Tach.Strip, "LED strip", "Round lights in a dark strip"), new HudChoice(Tach.Center, "Center-in lights", "Lights fill from both ends and meet in the middle"),
                        new HudChoice(Tach.Curved, "Curved bar", "A bar along a wide curve")),
                    HudOption.Bool("flash", "Flash at the shift point", true),
                    HudOption.Choice("lights", "Light colors", Tach.Classic, Tach.LightSets),
                }.Concat(RpmOptions.Colors()).Append(RpmOptions.Flash()).Append(RpmOptions.Sweep()).Append(RpmOptions.Memory()).ToArray())
                with { Editor = RpmParts.ShiftEditor },
            Def("pedals", "Pedal bars", "Throttle, brake and clutch as bars", 90, 100, 54, 60, () => new PedalsElement(),
                HudOption.Choice("look", "Look", PedalLooks.Bars, PedalLooks.Looks),
                HudOption.Bool("clutch", "Clutch", true),
                HudOption.Bool("numbers", "Numbers", true, "Bars only"),
                HudOption.Bool("peak", "Brake peak hold", false, "A mark that stays at your hardest brake press for two seconds")),
            Def("trace", "Input trace", "Throttle and brake over the last few seconds", 240, 70, 120, 40, () => new TraceElement("inputs"),
                HudOption.Int("seconds", "Seconds shown", 6, 2, 20, Units.S),
                HudOption.Bool("ghost", "Best lap ghost", false, "Your best clean lap's throttle and brake as a faint line, at the same place on track"),
                HudOption.Bool("trail", "Trail braking shading", false, "Shades where you brake and steer at once"),
                HudOption.Bool("coast", "Coasting shading", false, "Shades where neither pedal is pressed")),
            Def("steer", "Steering wheel", "A wheel that turns with yours", 70, 70, 36, 36, () => new SteerElement(),
                HudOption.Choice("shape", "Shape", WheelShape.Round, WheelShape.Shapes)),
            Def("tyres", "Tires", "Four tires colored by temperature", 100, 110, 60, 64, () => new TyresElement(),
                HudOption.Bool("numbers", "Numbers", true), HudOption.Choice("show", "Shows", "temp", new HudChoice("temp", "Temperature"), new HudChoice("wear", "Tire left"))),
            Def("gforce", "G-force", "A dot showing cornering and braking force", 90, 90, 56, 56, () => new GForceElement()),
            Def("fuelbar", "Fuel gauge", "The tank as a bar, with laps of fuel", 160, 40, 110, 30, () => new FuelElement(),
                HudOption.Choice("show", "Shows", "laps", new HudChoice("laps", "Laps of fuel"), new HudChoice("amount", "Fuel in the tank"), new HudChoice("both", "Both"))),
            Def("controls", "Car controls", "Brake bias, TC, ABS and engine map as chips", 220, 40, 120, 26, () => new ControlsElement(),
                HudOption.Bool("bias", "Brake bias", true), HudOption.Bool("tc", "TC", true), HudOption.Bool("abs", "ABS", true), HudOption.Bool("map", "Engine map", true)),
            Def("ers", "Boost and ERS", "Battery charge as a bar with the deploy mode", 180, 40, 100, 24, () => new ErsElement()),
            Def("radar", "Car alongside", "Side bars that light up when a car is next to you", 120, 80, 60, 40, () => new SidesElement()),
        }),
        ("Race", new[]
        {
            Def("position", "Position", "Your place, overall or in class", 90, 56, 50, 30, () => new PositionElement(),
                HudOption.Bool("cls", "In class", true), HudOption.Bool("field", "Out of how many", false)),
            Def("gaps", "Gaps", "The cars right ahead and behind with their gaps", 220, 60, 210, 44, () => new GapsElement(),
                HudOption.Bool("labels", "Ahead and behind labels", true), HudOption.Bool("numbers", "Car numbers", true)),
            Def("nearby", "Nearby cars", "A short relative list around you", 220, 120, 180, 72, () => new NearbyElement(),
                HudOption.Bool("head", "Heading", true), HudOption.Bool("numbers", "Car numbers", true), HudOption.Int("row", "Row height", 22, 14, 60, "PX", "A taller part shows more cars")),
            Def("flag", "Flag", "The flag that's out, or nothing", 120, 40, 70, 24, () => new FlagElement(),
                HudOption.Bool("text", "Words", true),
                HudOption.Bool("green", "Show green", false)),
            Def("limiter", "Pit limiter", "A light that's on while the pit limiter is", 110, 32, 90, 24, () => new LimiterElement()),
            Def("standings", "Standings", "The top of your class; taller shows more rows", 220, 140, 200, 72, () => new StandingsElement(),
                HudOption.Bool("head", "Heading", true), HudOption.Choice("classes", "Classes", "mine", new HudChoice("mine", "My class"), new HudChoice("all", "All classes")), HudOption.Choice("gap", "Gap", "leader", new HudChoice("leader", "To the leader"), new HudChoice("interval", "To the car ahead")), HudOption.Bool("numbers", "Car numbers", true), HudOption.Int("row", "Row height", 22, 14, 60, "PX")),
            Def("hstandings", "Standings strip", "Positions around you side by side; wider shows more cars", 360, 36, 220, 26, () => new StripElement(),
                HudOption.Choice("classes", "Classes", "mine", new HudChoice("mine", "My class"), new HudChoice("all", "All classes")), HudOption.Int("cell", "Car width", 86, 50, 200, "PX")),
            Def("battle", "Head to head", "The car ahead and behind with how fast the gap is changing", 220, 64, 160, 64, () => new BattleElement(),
                HudOption.Bool("head", "Heading", true), HudOption.Bool("trend", "Gap change per lap", true)),
            Def("traffic", "Multiclass traffic", "A faster car closing from behind", 240, 34, 220, 24, () => new TrafficElement(),
                HudOption.Bool("cls", "Class name", true)),
            Def("incidents", "Incidents", "Your incident count and the limit", 120, 40, 70, 26, () => new IncidentsElement(),
                HudOption.Bool("bar", "Bar to the limit", true)),
            Def("alerts", "Alerts", "The latest race alert", 260, 34, 180, 22, () => new AlertsElement(),
                HudOption.Bool("detail", "Details", true)),
            Def("overtake", "Overtake alert", "A warning when a car is alongside", 200, 34, 120, 22, () => new OvertakeElement(),
                HudOption.Choice("look", "Look", "banner", new HudChoice("banner", "Banner"), new HudChoice("sides", "Arrows to the side"))),
            Def("rejoin", "Rejoin helper", "While you're off track: wait or go, by the gap to the next car", 200, 40, 120, 26, () => new RejoinElement(),
                HudOption.Number("wait", "Wait below", 2.5, 1, 6, 0.5, Units.S)),
            CreatorParts.Badge,
            CreatorParts.Ticker,
        }),
        ("Track", new[]
        {
            Def("wind", "Wind", "An arrow for the wind against the car, with its speed", 90, 90, 60, 60, () => new WindElement()),
            Def("weather", "Weather", "Track and air temperature and how wet it is", 200, 40, 120, 26, () => new WeatherElement(),
                HudOption.Bool("track", "Track temp", true), HudOption.Bool("air", "Air temp", true), HudOption.Bool("surface", "Surface", true), HudOption.Bool("humidity", "Humidity", false)),
        }),
        ("Build your own", CreatorParts.Builders),
    };

    public static IEnumerable<HudWidgetDef> All => Groups.SelectMany(g => g.Defs);

    public static bool Is(string? kind) => kind?.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) == true;

    public static Font Fit(HudPainter p, RectangleF box, float share, bool bold, float most = 200) =>
        p.Font(MathF.Max(6, MathF.Min(most, MathF.Round(box.Height * share * 2) / 2)), bold);
}

internal abstract class ElementWidget : HudWidget
{
    protected static string Caps(string s) => s.ToUpperInvariant();

    protected static HAlign Align(string id) => id switch { "left" => HAlign.Left, "right" => HAlign.Right, _ => HAlign.Center };
}

internal sealed class ValueElement : ElementWidget
{
    private readonly float[] _history = new float[120];
    private int _count;
    private double _sampled;

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var src = HudElements.Source(o.Choice("src"));
        var value = src.Get(v);
        int dec = o.Int("dec");
        string text = HudElements.Text(src, v, value, dec < 0 ? null : dec);
        string unit = value is null ? "" : src.Unit?.Invoke(v) ?? "";
        Color auto = src.Format == ValueFormat.Delta && value is { } d ? d < 0 ? p.P.Good : p.P.Danger : p.P.Heading;
        string rule = o.Choice("rule");
        if (value is { } x && (rule == "below" && x < o.Number("limit") || rule == "above" && x > o.Number("limit"))) auto = p.P.Danger;
        var tone = HudElements.Tone(p, o.Choice("tone"), auto);
        var box = p.Bounds;
        double f = value is { } y && src.Hi > src.Lo ? Math.Clamp((y - src.Lo) / (src.Hi - src.Lo), 0, 1) : 0;
        bool label = o.Bool("label");
        string look = o.Choice("look");
        if (value is { } h && v.Now - _sampled > 0.1)
        {
            _sampled = v.Now;
            Array.Copy(_history, 1, _history, 0, _history.Length - 1);
            _history[^1] = (float)f;
            _count = Math.Min(_count + 1, _history.Length);
        }
        var fill = HudElements.Tone(p, o.Choice("tone"), src.Format == ValueFormat.Delta ? auto : p.P.Accent);
        float pad = MathF.Min(8, box.Width * 0.06f);
        var inner = RectangleF.FromLTRB(box.Left + pad, box.Top + pad * 0.5f, box.Right - pad, box.Bottom - pad * 0.5f);
        switch (look)
        {
            case "bar":
            {
                float barH = MathF.Max(3, inner.Height * 0.22f);
                var top = RectangleF.FromLTRB(inner.Left, inner.Top, inner.Right, inner.Bottom - barH - 3);
                if (label) p.Text(Caps(src.Label), HudElements.Fit(p, top, 0.42f, true, 14), p.LabelColor, top, HAlign.Left);
                Number(p, text, unit, tone, top, label ? HAlign.Right : HAlign.Center, 0.8f);
                p.Bar(RectangleF.FromLTRB(inner.Left, inner.Bottom - barH, inner.Right, inner.Bottom), f, fill);
                break;
            }
            case "dial":
            {
                float size = MathF.Min(inner.Width, inner.Height);
                var ring = new RectangleF(inner.X + (inner.Width - size) / 2, inner.Y + (inner.Height - size) / 2, size, size);
                float w = MathF.Max(2, size * 0.09f);
                var arc = RectangleF.Inflate(ring, -w / 2, -w / 2);
                p.G.DrawArc(p.FlatPen(p.Raised(0.12), w), arc, 135, 270);
                if (f > 0) p.G.DrawArc(p.FlatPen(fill, w), arc, 135, (float)(270 * f));
                var mid = RectangleF.Inflate(ring, -size * 0.18f, -size * 0.22f);
                Number(p, text, "", tone, mid, HAlign.Center, 0.55f);
                if (label) p.Text(Caps(src.Label), HudElements.Fit(p, ring, 0.1f, true, 12), p.LabelColor, RectangleF.FromLTRB(ring.Left, ring.Bottom - size * 0.2f, ring.Right, ring.Bottom), HAlign.Center);
                break;
            }
            case "graph":
            {
                float head = inner.Height * 0.38f;
                var top = new RectangleF(inner.X, inner.Y, inner.Width, head);
                if (label) p.Text(Caps(src.Label), HudElements.Fit(p, top, 0.5f, true, 13), p.LabelColor, top, HAlign.Left);
                Number(p, text, unit, tone, top, HAlign.Right, 0.85f);
                var graph = RectangleF.FromLTRB(inner.Left, inner.Top + head + 3, inner.Right, inner.Bottom);
                Spark(p, graph, _history, _count, fill);
                break;
            }
            default:
            {
                var align = Align(o.Choice("align"));
                if (label && inner.Height > 26)
                {
                    float lh = inner.Height * 0.3f;
                    var top = new RectangleF(inner.X, inner.Y, inner.Width, lh);
                    p.Text(Caps(src.Label), HudElements.Fit(p, top, 0.75f, true, 14), p.LabelColor, top, align);
                    Number(p, text, unit, tone, RectangleF.FromLTRB(inner.Left, inner.Top + lh, inner.Right, inner.Bottom), align, 0.85f);
                }
                else Number(p, text, unit, tone, inner, align, 0.85f);
                break;
            }
        }
    }

    internal static void Number(HudPainter p, string text, string unit, Color color, RectangleF box, HAlign align, float share)
    {
        float px = MathF.Max(6, MathF.Round(box.Height * share * 2) / 2);
        var font = p.Font(px, true);
        float tw = p.Measure(text, font);
        while (tw > box.Width && px > 7)
        {
            px = MathF.Max(6, px * 0.85f);
            font = p.Font(px, true);
            tw = p.Measure(text, font);
        }
        var small = p.Font(MathF.Max(6, px * 0.42f), true);
        float uw = unit.Length > 0 ? p.Measure(unit, small) + 3 : 0;
        float total = tw + uw;
        float x = align switch { HAlign.Left => box.Left, HAlign.Right => box.Right - total, _ => box.X + (box.Width - total) / 2 };
        p.Text(text, font, color, new RectangleF(x, box.Y, tw + 2, box.Height), HAlign.Left, ellipsis: false);
        if (uw > 0) p.Text(unit, small, p.LabelColor, new RectangleF(x + tw + 3, box.Y + box.Height * 0.12f, uw + 2, box.Height), HAlign.Left, ellipsis: false);
    }

    internal static void Spark(HudPainter p, RectangleF r, float[] values, int count, Color c)
    {
        p.Fill(r, p.Sunken(0.25), 3);
        if (count < 2) return;
        int start = values.Length - count;
        var pts = new PointF[count];
        for (int i = 0; i < count; i++)
            pts[i] = new PointF(r.Left + r.Width * i / (count - 1), r.Bottom - 2 - (r.Height - 4) * values[start + i]);
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        p.G.DrawLines(p.Pen(c, 1.6f), pts);
        p.G.Restore(state);
    }
}

internal sealed class TitleElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var box = p.Bounds;
        p.Fill(box, p.Raised(0.06), 4);
        float x = box.Left + 8;
        if (v.Options.Bool("mark"))
        {
            p.Fill(new RectangleF(box.Left + 7, box.Y + box.Height * 0.22f, 3, box.Height * 0.56f), p.P.Accent, 1.5f);
            x += 8;
        }
        float px = MathF.Max(6, MathF.Min(15, box.Height * 0.5f));
        var font = p.Font(px, true);
        string title = Caps(v.Config.Name ?? "My widget");
        float tw = MathF.Min(p.Measure(title, font) + 2, box.Width * 0.6f);
        p.Text(title, font, p.P.Heading, new RectangleF(x, box.Y, tw, box.Height), HAlign.Left);
        var f = v.Frame;
        int? pos = f.PlayerClassPosition is > 0 ? f.PlayerClassPosition : v.Race.StandingOf(f.PlayerCarIdx)?.ClassPosition;
        string[] bits = v.Options.Choice("info") switch
        {
            "session" => new[] { "P" + (pos?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? RaceFormat.Missing), "Lap " + (f.Lap?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? RaceFormat.Missing), RaceFormat.Clock(f.SessionTimeRemain) + " left" },
            "track" => new[] { $"Track {HudElements.Text(HudElements.Source("trackTemp"), v, HudElements.Source("trackTemp").Get(v))}°", $"Air {HudElements.Text(HudElements.Source("airTemp"), v, HudElements.Source("airTemp").Get(v))}°" },
            _ => Array.Empty<string>(),
        };
        var infoFont = p.Font(MathF.Max(7, px * 0.85f), false);
        var room = RectangleF.FromLTRB(x + tw + 8, box.Top, box.Right - 8, box.Bottom);
        for (int count = bits.Length; count > 0; count--)
        {
            string info = string.Join(" · ", bits.Take(count));
            if (p.Measure(info, infoFont) > room.Width) continue;
            p.Text(info, infoFont, p.P.Muted, room, HAlign.Right, ellipsis: false);
            break;
        }
    }
}

internal sealed class TextElement : ElementWidget
{
    private string? _template;
    private string _expanded = "";
    private double _expandedAt = double.NegativeInfinity;

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        string text = v.Config.Name ?? "Text";
        if (CreatorText.HasTokens(text))
        {
            if (!ReferenceEquals(text, _template) || v.Now - _expandedAt >= 0.25 || v.Now < _expandedAt)
            {
                _template = text;
                _expandedAt = v.Now;
                _expanded = CreatorText.Expand(text, v, o.Bool("units"));
            }
            text = _expanded;
        }
        if (o.Bool("caps")) text = Caps(text);
        var box = RectangleF.Inflate(p.Bounds, -4, 0);
        p.Text(text, HudElements.Fit(p, box, 0.62f, o.Bool("bold")), HudElements.Tone(p, o.Choice("tone"), p.P.Heading), box, Align(o.Choice("align")));
    }
}

internal sealed class PanelElement : ElementWidget
{
    private readonly PointF[] _shape = new PointF[6];

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        float round = o.Int("round");
        string fill = o.Choice("fill");
        double opacity = o.Int("opacity") / 100.0;
        var color = fill == "panel" ? p.Raised(o.Int("shade") / 100.0) : HudElements.Tone(p, fill, p.P.Accent);
        color = HudPalette.Alpha(color, (int)Math.Round(color.A * opacity));
        var edge = HudElements.Tone(p, o.Choice("edgeTone"), p.P.Accent);
        var b = p.Bounds;
        string shape = o.Choice("shape");
        if (shape == "box")
        {
            p.Fill(b, color, round);
            if (o.Bool("edge")) p.Outline(b, edge, 1, round);
            return;
        }
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        if (shape == "circle")
        {
            var r = RectangleF.Inflate(b, -0.5f, -0.5f);
            p.G.FillEllipse(p.Brush(color), r);
            if (o.Bool("edge")) p.G.DrawEllipse(p.Pen(edge, 1), r);
            p.G.Restore(state);
            return;
        }
        int n = Outline(shape, RectangleF.Inflate(b, -0.5f, -0.5f), o.Bool("mirror"));
        var pts = n == 6 ? _shape : _quad;
        if (n == 4) Array.Copy(_shape, _quad, 4);
        p.G.FillPolygon(p.Brush(color), pts);
        if (o.Bool("edge")) p.G.DrawPolygon(p.Pen(edge, 1), pts);
        p.G.Restore(state);
    }

    private readonly PointF[] _quad = new PointF[4];

    private int Outline(string shape, RectangleF r, bool mirror)
    {
        float l = r.Left, t = r.Top, rt = r.Right, bt = r.Bottom, cy = r.Y + r.Height / 2;
        switch (shape)
        {
            case "hexagon":
            {
                float k = MathF.Min(r.Height * 0.29f, r.Width / 2);
                Set(0, l, cy); Set(1, l + k, t); Set(2, rt - k, t); Set(3, rt, cy); Set(4, rt - k, bt); Set(5, l + k, bt);
                return 6;
            }
            case "chevron":
            {
                float k = MathF.Min(r.Height * 0.4f, r.Width / 2);
                if (mirror) { Set(0, rt, t); Set(1, l + k, t); Set(2, l, cy); Set(3, l + k, bt); Set(4, rt, bt); Set(5, rt - k, cy); }
                else { Set(0, l, t); Set(1, rt - k, t); Set(2, rt, cy); Set(3, rt - k, bt); Set(4, l, bt); Set(5, l + k, cy); }
                return 6;
            }
            default:
            {
                float k = MathF.Min(r.Height * 0.35f, r.Width / 2);
                if (mirror) { Set(0, l, t); Set(1, rt - k, t); Set(2, rt, bt); Set(3, l + k, bt); }
                else { Set(0, l + k, t); Set(1, rt, t); Set(2, rt - k, bt); Set(3, l, bt); }
                return 4;
            }
        }
    }

    private void Set(int i, float x, float y) => _shape[i] = new PointF(x, y);
}

internal sealed class LineElement : ElementWidget
{
    private Pen? _pen;
    private (int Argb, int Width, string Dash) _penKey;

    public override void Dispose() => _pen?.Dispose();

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        var b = p.Bounds;
        var c = HudElements.Tone(p, o.Choice("tone"), p.P.LineStrong);
        int width = o.Int("width");
        string dash = o.Choice("dash"), slant = o.Choice("slant");
        if (dash == "solid" && slant == "straight")
        {
            if (b.Width >= b.Height) p.Line(b.Left, b.Y + b.Height / 2, b.Right, b.Y + b.Height / 2, c, width);
            else p.Line(b.X + b.Width / 2, b.Top, b.X + b.Width / 2, b.Bottom, c, width);
            return;
        }
        var key = (c.ToArgb(), width, dash);
        if (_pen is null || key != _penKey)
        {
            _pen?.Dispose();
            _penKey = key;
            _pen = new Pen(c, width) { DashStyle = dash switch { "dashed" => DashStyle.Dash, "dotted" => DashStyle.Dot, _ => DashStyle.Solid } };
            if (dash == "dotted") _pen.DashCap = DashCap.Round;
        }
        var state = p.G.Save();
        if (slant != "straight") p.G.SmoothingMode = SmoothingMode.AntiAlias;
        float inset = width / 2f;
        if (slant == "up") p.G.DrawLine(_pen, b.Left + inset, b.Bottom - inset, b.Right - inset, b.Top + inset);
        else if (slant == "down") p.G.DrawLine(_pen, b.Left + inset, b.Top + inset, b.Right - inset, b.Bottom - inset);
        else if (b.Width >= b.Height) p.G.DrawLine(_pen, b.Left, b.Y + b.Height / 2, b.Right, b.Y + b.Height / 2);
        else p.G.DrawLine(_pen, b.X + b.Width / 2, b.Top, b.X + b.Width / 2, b.Bottom);
        p.G.Restore(state);
    }
}

internal sealed class DeltaElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var src = HudElements.Source(v.Options.Choice("ref"));
        var d = src.Get(v);
        var box = p.Bounds;
        bool number = v.Options.Bool("number");
        float textH = number ? box.Height * 0.55f : 0;
        var bar = RectangleF.FromLTRB(box.Left + 2, box.Top + textH + 2, box.Right - 2, box.Bottom - 2);
        if (bar.Height < 3) bar = RectangleF.FromLTRB(box.Left + 2, box.Bottom - 5, box.Right - 2, box.Bottom - 1);
        p.Fill(bar, p.Sunken(0.3), 3);
        float mid = bar.X + bar.Width / 2;
        var color = d is < 0 ? p.P.Good : p.P.Danger;
        if (d is { } x)
        {
            double f = Math.Clamp(x / Math.Max(0.1, v.Options.Number("range")), -1, 1);
            float w = (float)(Math.Abs(f) * bar.Width / 2);
            var fill = f < 0 ? new RectangleF(mid - w, bar.Y, w, bar.Height) : new RectangleF(mid, bar.Y, w, bar.Height);
            p.Fill(fill, color, 2);
        }
        p.Line(mid, bar.Top - 1, mid, bar.Bottom + 1, p.P.Heading, 1);
        if (number)
            ValueElement.Number(p, HudElements.Text(src, v, d), "", d is null ? p.P.Muted : color, new RectangleF(box.X, box.Y, box.Width, textH), HAlign.Center, 0.95f);
    }
}

internal sealed class TraceElement(string what) : ElementWidget
{
    private readonly float[] _a = new float[200], _b = new float[200], _c = new float[200], _d = new float[200];
    private int _count;
    private double _sampled = double.NegativeInfinity;
    private readonly GraphicsPath _path = new();

    public override bool Animating => true;

    public override void Dispose() => _path.Dispose();

    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -3, -3);
        bool inputs = what == "inputs";
        double span = inputs ? v.Options.Int("seconds") : 20;
        if (v.Now - _sampled >= span / _a.Length || v.Now < _sampled)
        {
            _sampled = v.Now;
            Array.Copy(_a, 1, _a, 0, _a.Length - 1);
            Array.Copy(_b, 1, _b, 0, _b.Length - 1);
            Array.Copy(_c, 1, _c, 0, _c.Length - 1);
            Array.Copy(_d, 1, _d, 0, _d.Length - 1);
            if (inputs)
            {
                _a[^1] = (float)(v.Frame.Throttle ?? 0);
                _b[^1] = (float)(v.Frame.Brake ?? 0);
                _c[^1] = (float)(InputsWidget.SteerDegrees(v.Frame.Steering) ?? 0);
                _d[^1] = v.Frame.LapDist is { } ld && double.IsFinite(ld) ? (float)ld : float.NaN;
            }
            else
            {
                var d = HudElements.Source(v.Options.Choice("ref")).Get(v) ?? 0;
                _a[^1] = (float)Math.Clamp(0.5 - d / 4, 0, 1);
            }
            _count = Math.Min(_count + 1, _a.Length);
        }
        p.Fill(box, p.Sunken(0.25), 4);
        if (what == "delta") p.Line(box.Left, box.Y + box.Height / 2, box.Right, box.Y + box.Height / 2, p.P.LineStrong, 1);
        if (_count < 2 && !p.IsPreview) return;
        var state = p.G.Save();
        if (_count < 2)
        {
            Sample(p, box, inputs ? p.P.ThrottleInput : p.P.Accent, 0);
            if (inputs) Sample(p, box, p.P.BrakeInput, 1);
            p.G.Restore(state);
            return;
        }
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        if (inputs)
        {
            var o = v.Options;
            if (o.Bool("coast")) Shade(p, box, false, HudPalette.Alpha(p.P.Muted, 38));
            if (o.Bool("trail")) Shade(p, box, true, HudPalette.Alpha(p.P.Plum, 70));
            if (o.Bool("ghost") && GhostLap.Of(v, p) is { LengthM: > 0 } best)
            {
                Ghost(p, box, best, Core.SessionStats.TraceChannel.Brake, HudPalette.Alpha(p.P.BrakeInput, 120));
                Ghost(p, box, best, Core.SessionStats.TraceChannel.Throttle, HudPalette.Alpha(p.P.ThrottleInput, 120));
            }
        }
        Lines(p, box, _a, inputs ? p.P.ThrottleInput : p.P.Accent);
        if (inputs) Lines(p, box, _b, p.P.BrakeInput);
        p.G.Restore(state);
    }

    private float X(RectangleF r, int i) => r.Left + r.Width * (_a.Length - _count + i) / (_a.Length - 1);

    private void Shade(HudPainter p, RectangleF r, bool trail, Color c)
    {
        int start = _a.Length - _count;
        float from = float.NaN;
        for (int i = 0; i < _count; i++)
        {
            int k = start + i;
            bool on = trail ? InputsWidget.TrailBraking(_b[k], _c[k]) : InputsWidget.Coasting(_a[k], _b[k]);
            float x = X(r, i);
            if (on && float.IsNaN(from)) from = x;
            else if (!on && !float.IsNaN(from)) { p.Fill(RectangleF.FromLTRB(from, r.Top, x, r.Bottom), c); from = float.NaN; }
        }
        if (!float.IsNaN(from)) p.Fill(RectangleF.FromLTRB(from, r.Top, r.Right, r.Bottom), c);
    }

    private void Ghost(HudPainter p, RectangleF r, Core.SessionStats.LapTrace best, Core.SessionStats.TraceChannel channel, Color c)
    {
        _path.Reset();
        int start = _a.Length - _count;
        bool have = false, open = false;
        PointF last = default;
        double lastDist = double.NaN;
        for (int i = 0; i < _count; i++)
        {
            float dist = _d[start + i];
            if (float.IsNaN(dist)) { have = open = false; continue; }
            double d = dist % best.LengthM;
            if (have && Math.Abs(d - lastDist) > 60) have = open = false;
            var pt = new PointF(X(r, i), r.Bottom - 2 - (r.Height - 4) * (float)Math.Clamp(best.At(channel, d) ?? 0, 0, 1));
            if (have)
            {
                if (!open) { _path.StartFigure(); open = true; }
                _path.AddLine(last, pt);
            }
            last = pt;
            lastDist = d;
            have = true;
        }
        if (_path.PointCount > 1) p.G.DrawPath(p.Pen(c, 1.3f), _path);
    }

    private static void Sample(HudPainter p, RectangleF r, Color c, int kind)
    {
        var pts = new PointF[48];
        for (int i = 0; i < pts.Length; i++)
        {
            double t = (double)i / (pts.Length - 1);
            double y = kind == 0 ? 0.5 + 0.38 * Math.Sin(t * Math.PI * 3.2) : Math.Max(0, Math.Sin(t * Math.PI * 3.2 + Math.PI)) * 0.85;
            pts[i] = new PointF(r.Left + r.Width * (float)t, r.Bottom - 2 - (r.Height - 4) * (float)Math.Clamp(y, 0, 1));
        }
        p.G.DrawLines(p.Pen(c, 1.8f), pts);
    }

    private void Lines(HudPainter p, RectangleF r, float[] values, Color c)
    {
        _path.Reset();
        int start = values.Length - _count;
        var last = new PointF(X(r, 0), r.Bottom - 2 - (r.Height - 4) * values[start]);
        for (int i = 1; i < _count; i++)
        {
            var pt = new PointF(X(r, i), r.Bottom - 2 - (r.Height - 4) * values[start + i]);
            _path.AddLine(last, pt);
            last = pt;
        }
        p.G.DrawPath(p.Pen(c, 1.8f), _path);
    }
}

internal sealed class LapTimesElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -6, -3);
        var o = v.Options;
        var rows = new List<(string Label, string Text, Color Color)>();
        if (o.Bool("current")) rows.Add(("Current", RaceFormat.LapTime(v.Frame.LapCurrent), p.P.Heading));
        if (o.Bool("last")) rows.Add(("Last", RaceFormat.LapTime(v.Frame.LapLast), v.Frame.LapLast is { } last && v.Frame.LapBest is { } b0 && last <= b0 ? p.P.Fastest : p.P.Text));
        if (o.Bool("best")) rows.Add(("Best", RaceFormat.LapTime(v.Frame.LapBest), p.P.Fastest));
        if (o.Bool("delta"))
        {
            var src = HudElements.Source("deltaBest");
            var d = src.Get(v);
            rows.Add(("Delta", HudElements.Text(src, v, d), d is null ? p.P.Muted : d < 0 ? p.P.Good : p.P.Danger));
        }
        if (rows.Count == 0) return;
        float h = box.Height / rows.Count;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = new RectangleF(box.X, box.Y + i * h, box.Width, h);
            if (i > 0) p.Line(r.Left, r.Top, r.Right, r.Top, p.Raised(0.1), 1);
            p.Text(Caps(rows[i].Label), HudElements.Fit(p, r, 0.42f, true, 12), p.LabelColor, r, HAlign.Left);
            p.Text(rows[i].Text, HudElements.Fit(p, r, 0.6f, true, 20), rows[i].Color, r, HAlign.Right);
        }
    }
}

internal sealed class ClockElement : ElementWidget
{
    private readonly string[] _text = { "", "" };
    private readonly long[] _key = { -1, -1 };

    public override bool Animating => _animating;

    private bool _animating;

    private string Time(int slot, double? seconds, bool twelve, bool withSeconds)
    {
        if (seconds is not { } s || !double.IsFinite(s)) return RaceFormat.Missing;
        long key = (long)Math.Floor(s) * 4 + (twelve ? 2 : 0) + (withSeconds ? 1 : 0);
        if (key != _key[slot])
        {
            _key[slot] = key;
            _text[slot] = CreatorClock.TimeOfDay(s, twelve, withSeconds);
        }
        return _text[slot];
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var o = v.Options;
        string show = o.Choice("show");
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        _animating = show != "left";
        if (show == "left")
        {
            var t = v.Frame.SessionTimeRemain is { } x && x < 1e6 ? x : (double?)null;
            ValueElement.Number(p, RaceFormat.Clock(t), "", p.P.Heading, box, HAlign.Center, 0.8f);
            return;
        }
        string hours = o.Choice("hours");
        bool twelve = hours == "12" || hours == "auto" && Core.Services.Dates.TwelveHour;
        bool secs = o.Bool("seconds");
        string real = Time(0, DateTime.Now.TimeOfDay.TotalSeconds, twelve, secs);
        string sim = Time(1, v.Frame.SimTimeOfDay, twelve, secs);
        if (show != "both")
        {
            ValueElement.Number(p, show == "sim" ? sim : real, "", p.P.Heading, box, HAlign.Center, 0.8f);
            return;
        }
        float h = box.Height / 2;
        ElementDraw.Row(p, new RectangleF(box.X, box.Y, box.Width, h), "LOCAL", real, p.LabelColor, p.P.Heading, 0.62f);
        ElementDraw.Row(p, new RectangleF(box.X, box.Y + h, box.Width, h), "SIM", sim, p.LabelColor, p.P.Heading, 0.62f);
    }
}

internal sealed class GearElement : ElementWidget
{
    private readonly TachScratch _scratch = new();
    private readonly RpmStyle _style = new();
    private readonly GearInk _ink = new();
    private readonly StartSweep _sweeper = new();

    public override void Dispose() => _scratch.Dispose();

    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var box = p.Bounds;
        string gear = f.Gear is { } g ? g < 0 ? "R" : g == 0 ? "N" : g.ToString(System.Globalization.CultureInfo.InvariantCulture) : RaceFormat.Missing;
        bool speed = v.Options.Bool("speed");
        string look = v.Options.Choice("look");
        _style.Read(v.Options, p.P.Night);
        var s = f.Session;
        double top0 = Math.Max(s.RedlineRpm ?? 0, Math.Max(s.BlinkRpm ?? 0, s.ShiftRpm ?? 0));
        if (top0 <= 0) top0 = 8000;
        double shiftAt = Math.Min(s.ShiftRpm ?? top0 * 0.95, top0);
        double? rpmNow = f.Rpm;
        if (_sweeper.Fraction(StartSweep.InCar(f), v.Now, _style.Sweep && !p.ReducedMotion && !p.IsPreview) is { } k) rpmNow = k * top0;
        _ink.Update(v, p, _style, shiftAt);
        var ink = _ink.Of(p, _style, f.Gear, v.Now, p.P.Heading);
        if (Tach.IsLook(look))
        {
            var t = Tach.ForElement(v, p, rpmNow, v.Options.Choice("lights"), v.Options.Bool("window"), true, speed, false, _style, ink);
            Tach.Draw(p, _scratch, look, box, t);
            RpmFlash.Draw(p, _style, box, rpmNow >= t.Shift, v.Now);
            return;
        }
        if (look == "number")
        {
            bool rpmLine = v.Options.Bool("rpm");
            int lines = (speed ? 1 : 0) + (rpmLine ? 1 : 0);
            var top = new RectangleF(box.X, box.Y, box.Width, box.Height * (1 - 0.24f * lines));
            ValueElement.Number(p, gear, "", ink, top, HAlign.Center, 0.95f);
            float y = top.Bottom, lh = box.Height * 0.24f;
            if (speed) { Speed(p, v, new RectangleF(box.X, y, box.Width, lh)); y += lh; }
            if (rpmLine) Rpm(p, v, new RectangleF(box.X, y, box.Width, lh), p.P.Muted);
            return;
        }
        float size = MathF.Min(box.Width, box.Height) - 4;
        var ring = new RectangleF(box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size);
        float w = MathF.Max(2, size * 0.075f);
        var arc = RectangleF.Inflate(ring, -w / 2, -w / 2);
        double max = s.RedlineRpm ?? s.ShiftRpm ?? 8000, shift = s.ShiftRpm ?? max * 0.95;
        double frac = rpmNow is { } rpm && max > 0 ? Math.Clamp(rpm / max, 0, 1) : 0;
        p.G.DrawArc(p.FlatPen(p.Raised(0.12), w), arc, 135, 270);
        string lights = v.Options.Choice("lights");
        var color = lights == Tach.Classic ? rpmNow >= shift ? _style.Blink ?? p.P.Danger : p.P.Good
            : rpmNow >= shift ? Tach.ShiftColor(p, lights, _style) : Tach.LightColor(p, lights, frac, _style);
        if (frac > 0) p.G.DrawArc(p.FlatPen(color, w), arc, 135, (float)(270 * frac));
        if (v.Options.Bool("window") && ShiftWindow.Of(v, p, f.Gear) is { Known: true } band && max > 0)
        {
            float a = 135 + 270 * (float)Math.Clamp(band.Lo / max, 0, 1), b = Math.Max(135 + 270 * (float)Math.Clamp(band.Hi / max, 0, 1), a + 3);
            p.G.DrawArc(p.FlatPen(Tach.BandInk(p), MathF.Max(1.5f, w * 0.4f)), RectangleF.Inflate(arc, -w, -w), a, b - a);
        }
        var mid = new RectangleF(ring.X, ring.Y + size * 0.16f, ring.Width, size * 0.5f);
        ValueElement.Number(p, gear, "", ink, mid, HAlign.Center, 0.95f);
        bool rpmOn = v.Options.Bool("rpm");
        if (speed) Speed(p, v, new RectangleF(ring.X + size * 0.22f, ring.Y + size * 0.66f, size * 0.56f, size * 0.16f));
        if (rpmOn) Rpm(p, v, new RectangleF(ring.X + size * 0.25f, ring.Y + (speed ? size * 0.82f : size * 0.68f), size * 0.5f, size * 0.13f), f.Rpm >= shift ? p.P.Danger : p.P.Muted);
        RpmFlash.Draw(p, _style, box, rpmNow >= shift, v.Now);
    }

    private static void Rpm(HudPainter p, HudView v, RectangleF r, Color c)
    {
        var src = HudElements.Source("rpm");
        ValueElement.Number(p, HudElements.Text(src, v, src.Get(v)), src.Unit!(v), c, r, HAlign.Center, 0.85f);
    }

    private static void Speed(HudPainter p, HudView v, RectangleF r)
    {
        var src = HudElements.Source("speed");
        ValueElement.Number(p, HudElements.Text(src, v, src.Get(v)), src.Unit!(v), p.P.Text, r, HAlign.Center, 0.85f);
    }
}

internal sealed class ShiftElement : ElementWidget
{
    private readonly RpmStyle _style = new();
    private readonly StartSweep _sweeper = new();

    public override bool Animating => true;

    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var s = f.Session;
        _style.Read(v.Options, p.P.Night);
        int n = Math.Clamp((int)Math.Round(p.Bounds.Width / Math.Max(4, v.Options.Int("size"))), 3, 40);
        double shift = s.ShiftRpm ?? s.RedlineRpm ?? 7500, first = s.ShiftLightFirstRpm is { } fl && fl < shift ? fl : shift * 0.75;
        double rpm = f.Rpm ?? 0;
        if (_sweeper.Fraction(StartSweep.InCar(f), v.Now, _style.Sweep && !p.ReducedMotion && !p.IsPreview) is { } k) rpm = k * Math.Max(shift, s.BlinkRpm ?? 0);
        if (p.IsPreview && rpm < first) rpm = first + (shift - first) * 0.62;
        string look = v.Options.Choice("look"), lights = v.Options.Choice("lights");
        var box = p.Bounds;
        if (look is Tach.Strip or Tach.Center or Tach.Curved)
        {
            var t = Tach.ForElement(v, p, rpm, lights, false, false, false, !v.Options.Bool("flash"), _style);
            if (look == Tach.Curved) Tach.CurvedBar(p, box, t);
            else
            {
                float u = Math.Max(0.2f, box.Height / 20f);
                int count = look == Tach.Center ? Math.Max(4, n / 2 * 2) : n;
                Tach.Leds(p, RectangleF.FromLTRB(box.Left + 2 * u, box.Top + 2 * u, box.Right - 2 * u, box.Bottom - 2 * u), t, count, look == Tach.Center, u);
            }
            if (v.Options.Bool("flash")) RpmFlash.Draw(p, _style, box, rpm >= shift, v.Now);
            return;
        }
        int lit = rpm <= first ? 0 : (int)Math.Ceiling(Math.Clamp((rpm - first) / Math.Max(1, shift - first), 0, 1) * n);
        bool flash = v.Options.Bool("flash") && rpm >= shift && !p.NoFlash && ((int)(v.Now * 8) & 1) == 0;
        float gap = MathF.Max(1.5f, box.Width / n * 0.12f);
        float w = (box.Width - gap * (n - 1)) / n;
        bool dots = look == "dots";
        for (int i = 0; i < n; i++)
        {
            double at = (double)i / n;
            var on = lights == Tach.Classic ? at < 0.4 ? p.P.Good : at < 0.75 ? p.P.Warn : p.P.Danger : Tach.LightColor(p, lights, n > 1 ? (double)i / (n - 1) : 1, _style);
            if (rpm >= shift && v.Options.Bool("flash")) on = lights == Tach.Classic ? _style.Blink ?? p.P.Slate : Tach.ShiftColor(p, lights, _style);
            var c = i < lit && !(rpm >= shift && flash) ? on : p.Raised(0.1);
            var r = new RectangleF(box.X + i * (w + gap), box.Y, w, box.Height);
            if (dots)
            {
                float d = MathF.Min(w, box.Height);
                p.Dot(r.X + w / 2, r.Y + box.Height / 2, d / 2, c);
            }
            else p.Fill(r, c, MathF.Min(3, box.Height / 4));
        }
        if (v.Options.Bool("flash")) RpmFlash.Draw(p, _style, box, rpm >= shift, v.Now);
    }
}

internal sealed class PedalsElement : ElementWidget
{
    private static readonly string[] Labels = { "CLU", "BRK", "THR" };
    private readonly TachScratch _scratch = new();
    private readonly PedalSlosh _slosh = new();
    private double _peak, _peakAt = double.NegativeInfinity;

    public override bool Animating => true;

    public override void Dispose() => _scratch.Dispose();

    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        bool clutch = v.Options.Bool("clutch"), numbers = v.Options.Bool("numbers"), peakOn = v.Options.Bool("peak");
        double c = 1 - (f.Clutch ?? 1), b = f.Brake ?? 0, t = f.Throttle ?? 0;
        _peak = PedalLooks.HoldPeak(_peak, _peakAt, b, v.Now, out _peakAt);
        _slosh.Update(v.Now, t, b, c);
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        string look = v.Options.Choice("look");
        if (look != PedalLooks.Bars)
        {
            PedalLooks.Draw(p, _scratch, _slosh, look, box, new PedalInput(t, b, c, true, true, clutch, p.P.BrakeInput, peakOn ? _peak : 0, true, v.Now, Math.Max(0.4f, box.Height / 100f)));
            return;
        }
        int count = clutch ? 3 : 2;
        float gap = MathF.Max(3, box.Width * 0.08f), w = (box.Width - gap * (count - 1)) / count;
        float head = numbers ? Math.Clamp(box.Height * 0.18f, 11, 16) : 0, foot = Math.Clamp(box.Height * 0.17f, 10, 14);
        for (int i = 0; i < count; i++)
        {
            int which = clutch ? i : i + 1;
            double value = which == 0 ? c : which == 1 ? b : t;
            var color = which == 0 ? p.P.ClutchInput : which == 1 ? p.P.BrakeInput : p.P.ThrottleInput;
            float x = box.X + i * (w + gap);
            var track = new RectangleF(x, box.Y + head + 2, w, box.Height - head - foot - 4);
            p.Fill(track, p.Sunken(0.3), 3);
            float h = (float)(track.Height * Math.Clamp(value, 0, 1));
            if (h > 0) p.Fill(new RectangleF(track.X, track.Bottom - h, w, h), color, 3);
            if (which == 1 && peakOn && _peak > 0.03)
            {
                float py = track.Bottom - (float)(track.Height * Math.Clamp(_peak, 0, 1));
                p.Line(track.X - 1, py, track.Right + 1, py, p.P.Heading, 1.6f);
            }
            if (numbers) p.Text(PooledText.Number("", (long)Math.Round(value * 100)), p.Font(MathF.Max(7, head * 0.78f), true), p.P.Heading, new RectangleF(x - 4, box.Y, w + 8, head), HAlign.Center, ellipsis: false);
            p.Text(Labels[which], p.Font(MathF.Max(7, foot * 0.78f), true), p.LabelColor, new RectangleF(x - 4, box.Bottom - foot, w + 8, foot), HAlign.Center, ellipsis: false);
        }
    }
}

internal sealed class SteerElement : ElementWidget
{
    private readonly PointF[] _poly = new PointF[8];

    public override void Draw(HudPainter p, HudView v)
    {
        var box = p.Bounds;
        float size = MathF.Min(box.Width, box.Height) - 4;
        float w = MathF.Max(2, size * 0.1f);
        float angle = (float)(-(v.Frame.Steering ?? 0) * 180 / Math.PI);
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        var body = p.Raised(0.2);
        var ink = new WheelShape.Ink(body, body, p.P.Accent, body, w, size * 0.14f);
        WheelShape.Draw(p, _poly, box.X + box.Width / 2, box.Y + box.Height / 2, size / 2, angle, v.Options.Choice("shape"), ink);
        p.G.Restore(state);
    }
}

internal sealed class TyresElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        float gx = box.Width * 0.14f, gy = box.Height * 0.1f;
        float w = (box.Width - gx) / 2, h = (box.Height - gy) / 2;
        bool numbers = v.Options.Bool("numbers");
        for (int i = 0; i < 4; i++)
        {
            var r = new RectangleF(box.X + (i % 2) * (w + gx), box.Y + (i / 2) * (h + gy), w, h);
            string corner = i switch { 0 => "LF", 1 => "RF", 2 => "LR", _ => "RR" };
            bool wear = v.Options.Choice("show") == "wear";
            double? t = wear ? HudElements.Source("wear" + corner).Get(v) : v.Frame.TyreTempMiddle[i] is not null ? HudElements.Source("temp" + corner).Get(v) : null;
            double c = v.Frame.TyreTempMiddle[i] ?? 0;
            var color = t is null ? p.Raised(0.12) : wear ? t > 70 ? p.P.Good : t > 40 ? p.P.Warn : p.P.Danger : c < 70 ? p.P.Slate : c < 95 ? p.P.Good : c < 105 ? p.P.Warn : p.P.Danger;
            p.Fill(r, color, MathF.Min(6, w / 4));
            if (numbers && t is { } x)
                p.Text(Math.Round(x).ToString(System.Globalization.CultureInfo.InvariantCulture), HudElements.Fit(p, r, 0.32f, true, 16), HudPalette.On(color), r, HAlign.Center);
        }
    }
}

internal sealed class GForceElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var box = p.Bounds;
        float size = MathF.Min(box.Width, box.Height) - 4;
        var ring = new RectangleF(box.X + (box.Width - size) / 2, box.Y + (box.Height - size) / 2, size, size);
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        p.G.FillEllipse(p.Brush(p.Sunken(0.25)), ring);
        p.G.DrawEllipse(p.Pen(p.P.LineStrong, 1), RectangleF.Inflate(ring, -size * 0.25f, -size * 0.25f));
        p.G.DrawEllipse(p.Pen(p.P.LineStrong, 1), ring);
        p.G.Restore(state);
        float cx = ring.X + size / 2, cy = ring.Y + size / 2;
        double lat = (v.Frame.LatAccel ?? 0) / 9.81 / 3, lon = (v.Frame.LongAccel ?? 0) / 9.81 / 3;
        float dx = (float)Math.Clamp(lat, -1, 1) * size / 2, dy = (float)Math.Clamp(lon, -1, 1) * size / 2;
        p.Dot(cx + dx, cy + dy, MathF.Max(3, size * 0.07f), p.P.Accent);
    }
}

internal sealed class FuelElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -3, -2);
        var pct = v.Frame.FuelPct;
        float barH = MathF.Max(4, box.Height * 0.32f);
        var bar = RectangleF.FromLTRB(box.Left, box.Bottom - barH, box.Right, box.Bottom);
        var laps = v.Race.Fuel?.LapsOfFuel;
        var color = laps is < 3 ? p.P.Danger : laps is < 6 ? p.P.Warn : p.P.Good;
        p.Bar(bar, pct ?? 0, color);
        var top = RectangleF.FromLTRB(box.Left, box.Top, box.Right, bar.Top - 2);
        var amountSrc = HudElements.Source("fuel");
        string amount = HudElements.Text(amountSrc, v, amountSrc.Get(v)) + " " + amountSrc.Unit!(v);
        string lapsText = laps is { } l ? l.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " LAPS" : RaceFormat.Missing;
        string text = v.Options.Choice("show") switch { "amount" => amount, "both" => amount + " · " + lapsText, _ => lapsText };
        var big = HudElements.Fit(p, top, 0.7f, true, 18);
        float used = p.Measure(text, big) + 6;
        var label = HudElements.Fit(p, top, 0.5f, true, 12);
        if (top.Width - used >= p.Measure("FUEL", label) + 2) p.Text("FUEL", label, p.LabelColor, RectangleF.FromLTRB(top.Left, top.Top, top.Right - used, top.Bottom), HAlign.Left, ellipsis: false);
        p.Text(text, big, p.P.Heading, top, HAlign.Right, ellipsis: false);
    }
}

internal sealed class PositionElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        bool cls = v.Options.Bool("cls");
        int? pos = cls ? f.PlayerClassPosition : f.PlayerPosition;
        if (pos is not > 0 && v.Race.StandingOf(f.PlayerCarIdx) is { } me) pos = cls ? me.ClassPosition : me.Position;
        string unit = "";
        if (v.Options.Bool("field") && pos is > 0)
        {
            int mine = FieldOrder.ClassOf(f, f.PlayerCarIdx);
            int field = f.Session.Drivers.Count(d => d.Races && (!cls || d.ClassId == mine));
            if (field > 0) unit = "/" + field;
        }
        ValueElement.Number(p, pos is > 0 ? "P" + pos : RaceFormat.Missing, unit, p.P.Heading, RectangleF.Inflate(p.Bounds, -4, -2), HAlign.Center, 0.85f);
    }
}

internal sealed class GapsElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var box = RectangleF.Inflate(p.Bounds, -6, -2);
        var rows = f.PlayerCarIdx >= 0 ? FieldOrder.Relative(f, 1, 1, true, profile: v.Race.Profile) : new();
        int me = rows.FindIndex(r => r.IsPlayer);
        float h = box.Height / 2;
        for (int i = 0; i < 2; i++)
        {
            int at = me < 0 ? -1 : i == 0 ? me - 1 : me + 1;
            var r = new RectangleF(box.X, box.Y + i * h, box.Width, h);
            var font = HudElements.Fit(p, r, 0.55f, true, 18);
            if (at < 0 || at >= rows.Count)
            {
                p.Text(RaceFormat.Missing, font, p.P.Muted, r, HAlign.Left);
                continue;
            }
            var row = rows[at];
            var color = i == 0 ? p.P.Attack : p.P.Defend;
            p.Fill(new RectangleF(r.X, r.Y + r.Height * 0.2f, 3, r.Height * 0.6f), color, 1);
            float x = r.Left + 9;
            if (v.Options.Bool("labels"))
            {
                var small = p.Font(MathF.Max(7, r.Height * 0.32f), true);
                string label = i == 0 ? "AHEAD" : "BEHIND";
                p.Text(label, small, color, new RectangleF(x, r.Y, p.Measure("BEHIND", small) + 4, r.Height), HAlign.Left, ellipsis: false);
                x += p.Measure("BEHIND", small) + 8;
            }
            if (v.Options.Bool("numbers")) x = ElementDraw.Number(p, f, row.CarIdx, r, x, false);
            string gapText = row.Gap is { } g ? Math.Abs(g).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : RaceFormat.Missing;
            p.Text(RaceState.Name(f, row.CarIdx), font, p.P.Heading, RectangleF.FromLTRB(x, r.Top, r.Right - p.Measure(gapText, font) - 8, r.Bottom), HAlign.Left);
            p.Text(gapText, font, color, r, HAlign.Right, ellipsis: false);
        }
    }
}

internal sealed class NearbyElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        if (v.Options.Bool("head")) box = ElementDraw.Head(p, box, "RELATIVE", f.Session.ByCar.TryGetValue(f.PlayerCarIdx, out var mine) ? mine.ClassName : null, ElementDraw.ClassColor(p, f, f.PlayerCarIdx));
        int n = Math.Max(3, (int)(box.Height / Math.Max(10, v.Options.Int("row"))));
        if (n % 2 == 0) n--;
        int around = Math.Max(0, n / 2);
        var all = f.PlayerCarIdx >= 0 ? FieldOrder.Relative(f, around, around, true, profile: v.Race.Profile) : new();
        int me = all.FindIndex(r => r.IsPlayer);
        var rows = me < 0 ? all : all.Skip(Math.Max(0, me - around)).Take(n).ToList();
        float h = box.Height / n;
        for (int i = 0; i < rows.Count && i < n; i++)
        {
            var row = rows[i];
            var r = new RectangleF(box.X, box.Y + i * h, box.Width, h);
            if (row.IsPlayer) p.Fill(r, p.Solid(p.P.Player), 3);
            var font = HudElements.Fit(p, r, 0.55f, true, 16);
            var color = row.LapDiff > 0 ? p.P.Lapping : row.LapDiff < 0 ? p.P.Lapped : p.P.Heading;
            p.Fill(new RectangleF(r.X, r.Y + 2, 3, r.Height - 4), ElementDraw.ClassColor(p, f, row.CarIdx), 1);
            float pw = p.Measure("00", font) + 4;
            p.Text(f.CarClassPosition[row.CarIdx] > 0 ? f.CarClassPosition[row.CarIdx].ToString(System.Globalization.CultureInfo.InvariantCulture) : "", font, row.IsPlayer ? p.P.PlayerText : p.P.Muted, new RectangleF(r.X + 6, r.Y, pw, r.Height), HAlign.Right, ellipsis: false);
            float nx = v.Options.Bool("numbers") ? ElementDraw.Number(p, f, row.CarIdx, r, r.Left + pw + 12, row.IsPlayer) : r.Left + pw + 12;
            p.Text(RaceState.Name(f, row.CarIdx), font, row.IsPlayer ? p.P.PlayerText : color, RectangleF.FromLTRB(nx, r.Top, r.Right - p.Measure("00.0", font) - 10, r.Bottom), HAlign.Left);
            if (!row.IsPlayer) p.Text(row.Gap is { } g ? Math.Abs(g).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "", font, color, RectangleF.FromLTRB(r.Left, r.Top, r.Right - 4, r.Bottom), HAlign.Right);
        }
    }
}

internal sealed class FlagElement : ElementWidget
{
    public override bool Animating => true;

    public override bool HasContent(HudView v) => Pick(v.Frame.Flags, v.Options.Bool("green")) is not null;

    private static (string Text, Color Color)? Pick(RaceFlags f, bool green)
    {
        if ((f & (RaceFlags.Black | RaceFlags.Disqualify)) != 0) return ("Black flag", HudPalette.FlagBlack);
        if ((f & RaceFlags.Red) != 0) return ("Red flag", HudPalette.FlagRed);
        if ((f & RaceFlags.Checkered) != 0) return ("Checkered", HudPalette.FlagWhite);
        if ((f & (RaceFlags.Yellow | RaceFlags.YellowWaving | RaceFlags.Caution | RaceFlags.CautionWaving)) != 0) return ("Yellow", HudPalette.FlagYellow);
        if ((f & RaceFlags.Blue) != 0) return ("Blue flag", HudPalette.FlagBlue);
        if ((f & RaceFlags.Repair) != 0) return ("Meatball", HudPalette.FlagOrange);
        if ((f & RaceFlags.White) != 0) return ("Last lap", HudPalette.FlagWhite);
        if (green && (f & RaceFlags.Green) != 0) return ("Green", HudPalette.FlagGreen);
        return null;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        var box = p.Bounds;
        if (Pick(v.Frame.Flags, v.Options.Bool("green")) is not { } flag)
        {
            if (!p.IsPreview) return;
            p.Fill(box, HudPalette.Alpha(HudPalette.FlagYellow, 60), 5);
            p.Outline(box, HudPalette.Alpha(HudPalette.FlagYellow, 160), 1, 5);
            p.Text("FLAG", HudElements.Fit(p, box, 0.45f, true, 20), HudPalette.Alpha(HudPalette.FlagYellow, 220), box, HAlign.Center);
            return;
        }
        p.Fill(box, flag.Color, 5);
        if (v.Options.Bool("text")) p.Text(Caps(flag.Text), HudElements.Fit(p, box, 0.5f, true, 24), HudPalette.On(flag.Color), box, HAlign.Center);
    }
}

internal sealed class LimiterElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        bool on = (v.Frame.Warnings & EngineWarnings.PitLimiter) != 0;
        var box = p.Bounds;
        var c = on ? p.P.Warn : p.Raised(0.08);
        p.Fill(box, c, 5);
        p.Text("PIT LIMITER", HudElements.Fit(p, box, 0.42f, true, 16), on ? HudPalette.On(c) : p.P.Muted, box, HAlign.Center);
    }
}
