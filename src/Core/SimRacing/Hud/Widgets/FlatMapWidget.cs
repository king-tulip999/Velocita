using System.Drawing;
using System.Globalization;
using Core.SimRacing.Hud.Editors;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class FlatMapWidget : HudWidget
{
    public const string Strip = "strip", Around = "around", Lanes = "lanes", Profile = "profile", Bar = "bar", Ring = "ring";

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Strip,
            new HudChoice(Strip, "Lap strip", "The whole lap as one line, start / finish at the left"),
            new HudChoice(Around, "Around me", "Your car stays in the middle"),
            new HudChoice(Lanes, "Class lanes", "One line per class"),
            new HudChoice(Profile, "Corner profile", "The line bends up for left turns and down for right turns"),
            new HudChoice(Bar, "Thin bar", "No title row"),
            new HudChoice(Ring, "Ring lap", "The lap as a circle, start / finish at the top, cars going round clockwise")),
        HudOption.Bool("upright", "Upright", false, "Start / finish at the bottom, the lap running upwards"),
        HudOption.Choice("range", "Range", "half",
            new HudChoice("half", "½ lap"), new HudChoice("quarter", "¼ lap"), new HudChoice("eighth", "⅛ lap")),
        HudOption.Bool("gaps", "Gap labels", true, "Seconds to the nearest car ahead and behind"),
        HudOption.Bool("rivalRings", "Ring the cars ahead and behind", true, "Blue ring on the car ahead, orange on the car behind"),
        HudOption.Bool("youTag", "You label", true),
        HudOption.Bool("legend", "Ahead and behind arrows", true, "Under the track"),
        HudOption.Bool("driven", "Lap progress on the track", true),
        HudOption.Bool("pulse", "Pulse around my dot", true),
        HudOption.Bool("lapColors", "Lap colors", true, "Race only. Red edge: lapping you. Blue edge: a lap or more behind you"),
        HudOption.Number("bend", "Bend strength", 100, 50, 200, 10, "%"),
        HudOption.Choice("bendBy", "Line bends with", "turns",
            new HudChoice("turns", "Turns", "Up for left turns, down for right turns"),
            new HudChoice("speed", "My best lap's speed", "Up where you're fast, down where you're slow, so straights and corners show. Needs Session Stats and 3 clean laps in this car and track")),
        HudOption.Bool("turns", "Turn numbers", true),
        HudOption.Bool("sectors", "Sector marks", true),
        HudOption.Bool("pit", "Cars on pit road", true, "On the pit lane under the track"),
        HudOption.Bool("positions", "Text on the dots", true),
        HudOption.Choice("dotText", "Text", "position", new HudChoice("position", "Class position"), new HudChoice("number", "Car number")),
        HudOption.Number("dotSize", "Dot size", 100, 50, 300, 10, "%"),
        HudOption.Color("myColor", "My color", "Until one is picked, the overlay's accent color"),
        HudOption.Color("carColor", "Other cars' color", "Until one is picked, grey or iRacing's class colors. A picked color is used for every class"),
        HudOption.Number("trackWidth", "Track width", 100, 50, 250, 10, "%"),
        HudOption.Number("edgeWidth", "Border width", 1, 0, 6, 0.5, "px", "0 for no border"),
        MapTrackLook.Look,
        MapTrackLook.TrackColor,
        MapTrackLook.EdgeColor,
        HudOption.Bool("startLine", "Start / finish line", true),
        HudClassFilter.Scope,
        HudClassFilter.List,
        MapTrail.On,
        MapTrail.Length,
        MapTrail.Color,
    }.Concat(MapCarColors.All).ToArray();


    private const float StripDot = 7, AroundDot = 6.5f, LaneDot = 6.5f, ProfileDot = 6, BarDot = 5;
    private const float TrackWidth = 6, PitWidth = 3;
    private const float StripTrackY = 26, StripPitY = 20, StripRow = 13, StripBand = 54, LabelAbove = 17;
    private const float AroundRow = 14, AroundBand = 52, AroundTagY = 19;
    private static readonly string[] StripParts = { "turns", "track", "sectors" }, AroundParts = { "turns", "track", "legend" }, ProfileParts = { "track", "sectors" };
    private readonly float[] _sizes = new float[3];
    private readonly RectangleF[] _boxes = new RectangleF[3];
    private readonly MapMarks _marks = new();
    private (int Ahead, int Behind) _rivals = (-1, -1);
    private readonly List<RectangleF> _tags = new();
    private const float LaneLabel = 40, LaneGap = 6, LanePad = 4, LaneHeight = 107f / 3;
    private const float ProfileHeight = 101, ProfileAmp = 0.3f, ProfileDrop = 4, ProfileLabel = 15;
    private const float BarHeight = 34, UprightWidth = 64, UprightEnd = 16;
    private static readonly string[] LaneParts = { "labels", "lanes" }, UprightParts = { "labels", "track" };
    private const double PitIn = 0.04, PitInBend = 0.02, PitOut = 0.035, PitOutBend = 0.02;

    private readonly HudMapSource _maps = new();
    private TrackMap? _builtFor;
    private bool _built;
    private double? _builtKm;
    private float[] _bends = Array.Empty<float>();
    private (double Start, double End)? _pitSpan;
    private double[] _turnPct = Array.Empty<double>();
    private string[] _turnText = Array.Empty<string>();

    private SessionInfo? _laneSession;
    private string? _laneScope, _laneList;
    private readonly Dictionary<int, int> _laneOf = new();
    private readonly List<string> _laneName = new();
    private readonly List<int> _laneClass = new();
    private float[] _laneY = Array.Empty<float>();

    private PointF[] _profile = Array.Empty<PointF>();
    private (float X0, float X1, float Mid, float Amp, float[]? Bends) _profileFor;

    private Pen? _dash;
    private Color _dashColor;
    private readonly PointF[] _marker = new PointF[3];
    private int? _lapFor;
    private string _lapText = "";

    private readonly float[] _dotX = new float[TelemetryFrame.MaxCars], _dotY = new float[TelemetryFrame.MaxCars], _dotR = new float[TelemetryFrame.MaxCars];
    private readonly int[] _dotCar = new int[TelemetryFrame.MaxCars];
    private readonly Color[] _dotColor = new Color[TelemetryFrame.MaxCars];
    private readonly bool[] _dotCovered = new bool[TelemetryFrame.MaxCars];
    private int _dotCount;
    private readonly MapMarker _me = new();
    private readonly List<(int Turn, RectangleF Box)> _turnQueue = new();
    private float _lanesTop;
    private int _myClass = -1;

    private string _style = Strip;
    private double _now;
    private bool _upright;
    private float _x0, _x1, _y, _pitY, _cx, _halfW, _mid, _amp, _top, _bottom;
    private double _myPct, _range;
    private float _trackW, _edgeW;
    private Color _trackColor, _edgeColor;
    private bool _startLine, _driven, _pulse, _rivalRings;

    public override void Dispose()
    {
        _dash?.Dispose();
        _dash = null;
        _marks.Dispose();
    }

    public override void Draw(HudPainter p, HudView v)
    {
        _style = v.Options.Choice("style");
        bool bar = _style == Bar;
        if (DrawWaiting(p, v, bar ? null : _style == Around ? "Around me" : "Track map")) return;
        var f = v.Frame;
        var map = _maps.Get(p, f);
        Build(map, f.Session.TrackLengthKm);
        _shape = _bends;
        _shapeNote = false;
        if (_style == Profile && v.Options.Choice("bendBy") == "speed") SpeedShape(p, f, map);
        float d = p.Density;
        float size = (float)(v.Options.Number("dotSize") / 100);
        float dot = d * size * _style switch { Around => AroundDot, Lanes => LaneDot, Profile => ProfileDot, Bar => BarDot, Ring => RingDot, _ => StripDot };
        int me = f.PlayerCarIdx;
        _myPct = me >= 0 && me < TelemetryFrame.MaxCars && f.CarLapDistPct[me] >= 0 ? f.CarLapDistPct[me] : 0;
        _upright = bar && v.Options.Bool("upright");
        _trackW = TrackWidth * d * (float)(v.Options.Number("trackWidth") / 100);
        _edgeW = (float)v.Options.Number("edgeWidth") * d;
        (_trackColor, _edgeColor) = MapTrackLook.Colors(p, v.Options);
        _startLine = v.Options.Bool("startLine");
        _driven = v.Options.Bool("driven");
        _pulse = v.Options.Bool("pulse");
        _rivalRings = v.Options.Bool("rivalRings");
        _rivals = bar ? (-1, -1) : Rivals.Of(v);
        _now = v.Now;
        _labels.Clear();
        _turnQueue.Clear();
        RectangleF area;
        if (bar)
        {
            p.Panel();
            area = p.Bounds;
        }
        else if (_style == Around) area = p.Header("Around me", LapText(f));
        else area = p.Header("Track map", f.Session.TrackDisplayName);

        switch (_style)
        {
            case Around: LayoutAround(p, v, area); break;
            case Lanes: LayoutLanes(p, v, area); break;
            case Profile: LayoutProfile(p, v, area); break;
            case Bar: LayoutBar(p, v, area); break;
            case Ring: LayoutRing(p, v, area); break;
            default: LayoutStrip(p, v, area); break;
        }
        if (_style == Lanes) MyLaneLine(p);
        if (_shapeNote) ShapeNote(p, area);
        Cars(p, v, dot);
        TurnTexts(p);
        if (_style == Around) AroundMarks(p, v);
        else if (_style == Strip) StripTags(p, v);
    }

    private static float Centred(RectangleF area, float content) => area.Y + Math.Max(0, (area.Height - content) / 2);

    private string LapText(TelemetryFrame f)
    {
        if (f.Lap != _lapFor)
        {
            _lapFor = f.Lap;
            _lapText = f.Lap is { } lap and > 0 ? "Lap " + lap.ToString(CultureInfo.InvariantCulture) : "";
        }
        return _lapText;
    }

    private void Build(TrackMap? map, double? km)
    {
        if (_built && ReferenceEquals(map, _builtFor) && km == _builtKm) return;
        _built = true;
        _builtFor = map;
        _builtKm = km;
        if (map is null)
        {
            _bends = Array.Empty<float>();
            _pitSpan = null;
            _turnPct = Array.Empty<double>();
            _turnText = Array.Empty<string>();
            return;
        }
        _bends = FlatMapShape.Bends(map, km);
        _pitSpan = FlatMapShape.PitSpan(map);
        var turns = map.Turns.Select(t => (Pct: map.PctOf(t.At), t.Text)).OrderBy(t => t.Pct).ToArray();
        _turnPct = turns.Select(t => t.Pct).ToArray();
        _turnText = turns.Select(t => t.Text).ToArray();
    }

    private float X(double pct) => _x0 + (_x1 - _x0) * (float)(pct - Math.Floor(pct));

    private static Color PitColor(HudPainter p) => MapTrackLook.Pit(p);

    private void Track(HudPainter p, float x1, float y1, float x2, float y2)
    {
        if (_edgeW > 0) p.Line(x1, y1, x2, y2, _edgeColor, _trackW + 2 * _edgeW);
        p.Line(x1, y1, x2, y2, _trackColor, _trackW);
    }

    private float Reach(HudPainter p, float half, float beyond) => Math.Max(half * p.Density, _trackW / 2 + _edgeW + beyond * p.Density);

    private void StartLine(HudPainter p, float x, float y, float half)
    {
        if (!_startLine) return;
        float r = Reach(p, half, 3);
        p.Line(x, y - r, x, y + r, p.P.Heading, 3 * p.Density);
    }

    private void Tick(HudPainter p, float x, float y, float half)
    {
        float r = Reach(p, half, 2);
        p.Line(x, y - r, x, y + r, p.P.Faint, 1);
    }

    private readonly List<RectangleF> _labels = new();

    private void TurnText(HudPainter p, int i, float cx, float cy)
    {
        var font = p.Tiny;
        float h = p.LineHeight(font), w = p.Measure(_turnText[i], font) + 4;
        var box = new RectangleF(cx - w / 2, cy - h / 2, w, h);
        foreach (var other in _labels)
            if (other.IntersectsWith(box)) return;
        _labels.Add(box);
        _turnQueue.Add((i, box));
    }

    private void TurnTexts(HudPainter p)
    {
        if (_turnQueue.Count == 0) return;
        var font = p.Tiny;
        float pad = p.Density;
        foreach (var (i, box) in _turnQueue)
        {
            var ink = MapWidget.Ink(box);
            bool hit = false;
            for (int k = 0; k < _dotCount && !hit; k++)
            {
                float r = _dotR[k] + pad;
                hit = MapWidget.Touches(new RectangleF(_dotX[k] - r, _dotY[k] - r, r * 2, r * 2), ink);
            }
            if (!hit) p.Text(_turnText[i], font, p.P.Faint, box, HAlign.Center, VAlign.Center, false);
        }
    }

    private void LayoutStrip(HudPainter p, HudView v, RectangleF area)
    {
        float d = p.Density;
        bool turns = v.Options.Bool("turns") && _turnPct.Length > 0, marks = v.Options.Bool("sectors");
        var sectors = v.Frame.Session.Sectors;
        _sizes[0] = turns ? StripRow * d : -1;
        _sizes[1] = StripBand * d;
        _sizes[2] = marks && sectors.Count > 1 ? StripRow * d : -1;
        float total = 0;
        for (int i = 0; i < 3; i++) if (_sizes[i] > 0) total += _sizes[i] + 2 * d;
        p.NeedBelow(area, total);
        float top = Centred(area, total);
        p.Arrange(v, "flatmap.strip", new RectangleF(area.X, top, area.Width, total), false, 2 * d, StripParts, _sizes.AsSpan(0, 3), _boxes.AsSpan(0, 3));
        var band = _boxes[1];
        _x0 = area.X + 14 * d;
        _x1 = area.Right - 14 * d;
        _y = band.Y + StripTrackY * d;
        _pitY = _y + StripPitY * d;
        if (turns)
            for (int i = 0; i < _turnPct.Length; i++) TurnText(p, i, X(_turnPct[i]), _boxes[0].Y + _boxes[0].Height / 2);
        bool pitShown = v.Options.Bool("pit") && _pitSpan is not null;
        if (pitShown) PitLane(p, _pitSpan!.Value);
        Track(p, _x0, _y, _x1, _y);
        Driven(p, _x0, X(_myPct), _y);
        if (marks)
            foreach (var s in sectors)
                if (s.StartPct is > 0 and < 1) Tick(p, MathF.Round(X(s.StartPct)) + 0.5f, _y, 8);
        StartLine(p, _x0, _y, 9);
        if (_sizes[2] > 0) SectorLabels(p, sectors, _boxes[2]);
    }

    private void SectorLabels(HudPainter p, IReadOnlyList<SectorEntry> sectors, RectangleF row)
    {
        var font = p.Tiny;
        float d = p.Density, h = p.LineHeight(font);
        for (int i = 0; i < sectors.Count; i++)
        {
            string label = SectorLabel(i);
            float x = X(Math.Clamp(sectors[i].StartPct, 0, 0.999999)) + 4 * d;
            p.Text(label, font, p.P.Faint, new RectangleF(x, row.Y + (row.Height - h) / 2, p.Measure(label, font) + 2, h), HAlign.Left, VAlign.Top, false);
        }
    }

    private void Driven(HudPainter p, float from, float to, float y)
    {
        if (!_driven) return;
        float w = MathF.Round(to - from);
        if (w < 2) return;
        var r = new RectangleF(from, y - _trackW / 2, w, _trackW);
        float radius = _trackW / 2;
        p.Glow(r, p.P.Accent, radius);
        p.Gradient(r, HudPalette.Alpha(p.P.Accent, 20), HudPalette.Alpha(p.P.Accent, 170), radius);
    }

    private static readonly string[] SectorNames = Enumerable.Range(1, 12).Select(i => "S" + i.ToString(CultureInfo.InvariantCulture)).ToArray();

    private static string SectorLabel(int i) => i < SectorNames.Length ? SectorNames[i] : "S" + (i + 1).ToString(CultureInfo.InvariantCulture);

    private void PitLane(HudPainter p, (double Start, double End) span)
    {
        float d = p.Density, w = _x1 - _x0;
        var pen = p.Pen(PitColor(p), PitWidth * d);
        var g = p.G;
        float xs = X(span.Start), xe = X(span.End), join = _y + 4 * d;
        float inEnd = xs + (float)PitIn * w, outStart = xe - (float)PitOut * w;
        Curve(g, pen, new PointF(xs, join), new PointF(xs + (float)PitInBend * w, _pitY), new PointF(inEnd, _pitY));
        Curve(g, pen, new PointF(outStart, _pitY), new PointF(outStart + (float)PitOutBend * w, _pitY), new PointF(xe, join));
        if (span.Start <= span.End)
        {
            if (outStart > inEnd) g.DrawLine(pen, inEnd, _pitY, outStart, _pitY);
        }
        else
        {
            if (_x1 > inEnd) g.DrawLine(pen, inEnd, _pitY, _x1, _pitY);
            if (outStart > _x0) g.DrawLine(pen, _x0, _pitY, outStart, _pitY);
        }
    }

    private static void Curve(Graphics g, Pen pen, PointF from, PointF control, PointF to)
    {
        var c1 = new PointF(from.X + (control.X - from.X) * 2 / 3, from.Y + (control.Y - from.Y) * 2 / 3);
        var c2 = new PointF(to.X + (control.X - to.X) * 2 / 3, to.Y + (control.Y - to.Y) * 2 / 3);
        g.DrawBezier(pen, from, c1, c2, to);
    }

    private void LayoutAround(HudPainter p, HudView v, RectangleF area)
    {
        float d = p.Density;
        _range = v.Options.Choice("range") switch { "quarter" => 0.25, "eighth" => 0.125, _ => 0.5 };
        bool turns = v.Options.Bool("turns") && _turnPct.Length > 0;
        _sizes[0] = turns ? AroundRow * d : -1;
        _sizes[1] = AroundBand * d;
        bool legendRow = v.Options.Bool("legend");
        _sizes[2] = legendRow ? AroundRow * d : -1;
        float total = 0;
        for (int i = 0; i < 3; i++) if (_sizes[i] > 0) total += _sizes[i] + 2 * d;
        p.NeedBelow(area, total);
        float top = Centred(area, total);
        p.Arrange(v, "flatmap.around", new RectangleF(area.X, top, area.Width, total), false, 2 * d, AroundParts, _sizes.AsSpan(0, 3), _boxes.AsSpan(0, 3));
        _cx = area.X + area.Width / 2;
        _halfW = Math.Max(1, area.Width / 2 - 14 * d);
        _y = _boxes[1].Y + _boxes[1].Height / 2;
        Track(p, _cx - _halfW, _y, _cx + _halfW, _y);
        if (turns)
            for (int i = 0; i < _turnPct.Length; i++)
            {
                double dd = FieldOrder.Wrap(_turnPct[i], _myPct);
                if (Math.Abs(dd) < _range * 0.96) TurnText(p, i, AroundX(dd), _boxes[0].Y + _boxes[0].Height / 2);
            }
        double sf = FieldOrder.Wrap(0, _myPct);
        if (Math.Abs(sf) < _range * 0.98) StartLine(p, AroundX(sf), _y, 9);
        if (!legendRow) return;
        var legend = _boxes[2];
        var font = p.Tiny;
        float h = p.LineHeight(font), cy = legend.Y + legend.Height / 2, tri = 3.5f * d, x0 = _cx - _halfW, x1 = _cx + _halfW;
        string behind = p.LabelText("Behind"), ahead = p.LabelText("Ahead");
        float aw = p.Measure(ahead, font) + 2;
        Arrow(p, x0 + tri, cy, -tri);
        p.Text(behind, font, p.P.Faint, new RectangleF(x0 + tri * 2 + 4 * d, cy - h / 2, p.Measure(behind, font) + 2, h), HAlign.Left, VAlign.Center, false);
        Arrow(p, x1 - tri, cy, tri);
        p.Text(ahead, font, p.P.Faint, new RectangleF(x1 - tri * 2 - 4 * d - aw, cy - h / 2, aw, h), HAlign.Left, VAlign.Center, false);
    }

    private void Arrow(HudPainter p, float x, float y, float size)
    {
        _marker[0] = new PointF(x + size, y);
        _marker[1] = new PointF(x - size, y - Math.Abs(size));
        _marker[2] = new PointF(x - size, y + Math.Abs(size));
        p.G.FillPolygon(p.Brush(p.P.Faint), _marker);
    }

    private float AroundX(double dd) => _cx + (float)(dd / _range) * _halfW;

    private void AroundMarks(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        var youFont = p.Font(10f, true);
        string you = p.LabelText("You");
        float yh = p.LineHeight(youFont), yw = p.Measure(you, youFont) + 4;
        var youBox = new RectangleF(_cx - yw / 2, _y - AroundTagY * d - yh / 2, yw, yh);
        bool youTag = v.Options.Bool("youTag");
        if (youTag) p.Text(you, youFont, p.P.AccentText, youBox, HAlign.Center, VAlign.Center, false);
        int me = f.PlayerCarIdx;
        if (!v.Options.Bool("gaps") || me < 0 || me >= TelemetryFrame.MaxCars) return;
        _tags.Clear();
        if (youTag) _tags.Add(youBox.Inflated(6 * d, 2 * d));
        for (int pass = 0; pass < 2; pass++)
            for (int car = 0; car < TelemetryFrame.MaxCars; car++)
            {
                bool rival = car == _rivals.Ahead || car == _rivals.Behind;
                if (rival != (pass == 0) || car == me || f.CarLapDistPct[car] < 0 || !f.Session.ByCar.TryGetValue(car, out var driver) || !driver.Races || !v.ClassShown(car)) continue;
                double dd = FieldOrder.Wrap(f.CarLapDistPct[car], _myPct);
                if (Math.Abs(dd) > _range * 0.98 || FieldOrder.GapSeconds(f, me, car, v.Race.Profile) is not { } gap) continue;
                if (!rival && Math.Abs(gap) >= TagWithin) continue;
                string text = PooledText.Concat(PooledText.Concat("#", driver.CarNumber, " "), RaceFormat.Gap(-gap, 1));
                float x = AroundX(dd), w = MapMarks.TagWidth(p, text), th = MapMarks.TagHeight(p);
                bool placed = false;
                for (int side = 0; side < 2 && !placed; side++)
                {
                    float cy = _y + (side == 0 ? AroundTagY : -AroundTagY) * d;
                    var box = new RectangleF(x - w / 2, cy - th / 2, w, th);
                    bool hit = false;
                    foreach (var t in _tags) if (t.IntersectsWith(box)) { hit = true; break; }
                    if (hit) continue;
                    _tags.Add(box);
                    var bg = car == _rivals.Ahead ? p.P.Attack : car == _rivals.Behind ? p.P.Defend : HudPalette.Alpha(p.P.Heading, 215);
                    MapMarks.Tag(p, x, cy, text, bg, HAlign.Center);
                    placed = true;
                }
            }
    }

    private const double TagWithin = 4;

    private void StripTags(HudPainter p, HudView v)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (!v.Options.Bool("gaps") || me < 0 || me >= TelemetryFrame.MaxCars) return;
        float d = p.Density;
        for (int k = 0; k < 2; k++)
        {
            int car = k == 0 ? _rivals.Ahead : _rivals.Behind;
            if (car < 0 || f.CarLapDistPct[car] < 0 || f.CarOnPitRoad[car] || FieldOrder.GapSeconds(f, me, car, v.Race.Profile) is not { } gap) continue;
            float x = X(f.CarLapDistPct[car]), w = MapMarks.TagWidth(p, RaceFormat.Gap(-gap, 1)) + 12 * d;
            x = Math.Clamp(x, _x0 + w / 2 - 10 * d, _x1 - w / 2 + 10 * d);
            MapMarks.Tag(p, x, _y + (k == 0 ? 18 : -18) * d, PooledText.Concat(RaceFormat.Gap(-gap, 1), " " + Services.CapsUnits.S), k == 0 ? p.P.Attack : p.P.Defend, HAlign.Center);
        }
    }

    private void LayoutLanes(HudPainter p, HudView v, RectangleF area)
    {
        float d = p.Density;
        var s = v.Frame.Session;
        BuildLanes(v, s);
        _myClass = FieldOrder.ClassOf(v.Frame, v.Frame.PlayerCarIdx < 0 ? 0 : v.Frame.PlayerCarIdx);
        int count = Math.Max(1, _laneName.Count);
        float laneH = LaneHeight * d;
        p.NeedBelow(area, laneH * count + LanePad * d);
        _lanesTop = Centred(area, laneH * count + LanePad * d);
        Span<RectangleF> cols = stackalloc RectangleF[2];
        p.Arrange(v, "flatmap.lanes", RectangleF.FromLTRB(area.X + 4 * d, area.Y, area.Right - 12 * d, area.Bottom), true, LaneGap * d, LaneParts, stackalloc float[] { LaneLabel * d, 0 }, cols);
        float labelX = cols[0].X;
        _x0 = cols[1].X;
        _x1 = cols[1].Right;
        for (int i = 0; i < count; i++)
        {
            float y = _lanesTop + laneH * i + laneH / 2;
            _laneY[i] = y;
            if (i < _laneName.Count)
            {
                var cc = p.ClassColor(s, _laneClass[i]);
                float tw = Math.Min(cols[0].Width, MapMarks.TagWidth(p, _laneName[i]));
                var tag = new RectangleF(labelX, y - MapMarks.TagHeight(p) / 2, tw, MapMarks.TagHeight(p));
                p.Fill(tag, cc, Math.Min(4 * d, tag.Height / 2));
                p.Text(_laneName[i], MapMarks.TagFont(p), HudPalette.On(cc), tag, HAlign.Center, VAlign.Center);
            }
            Track(p, _x0, y, _x1, y);
            if (i < _laneClass.Count && _laneClass[i] == _myClass) Driven(p, _x0, X(_myPct), y);
            StartLine(p, _x0, y, 7);
        }
    }

    private void MyLaneLine(HudPainter p)
    {
        var color = HudPalette.Alpha(p.P.Accent, 115);
        if (_dash is null || _dashColor != color)
        {
            _dash?.Dispose();
            _dash = new Pen(color, 1) { DashPattern = new[] { 2f, 3f } };
            _dashColor = color;
        }
        float x = X(_myPct);
        float bottom = _lanesTop + LaneHeight * p.Density * Math.Max(1, _laneName.Count) + LanePad * p.Density;
        p.G.DrawLine(_dash, x, _lanesTop, x, bottom);
    }

    private void BuildLanes(HudView v, SessionInfo s)
    {
        string scope = v.Options.Raw(HudClassFilter.ScopeKey), list = v.Options.Raw(HudClassFilter.ListKey);
        if (ReferenceEquals(s, _laneSession) && scope == _laneScope && list == _laneList) return;
        _laneSession = s;
        _laneScope = scope;
        _laneList = list;
        _laneOf.Clear();
        _laneName.Clear();
        _laneClass.Clear();
        var classes = s.Drivers.Where(d => d.Races && v.ClassShown(d.CarIdx)).GroupBy(d => d.ClassId)
            .OrderBy(g => g.First().ClassEstLapTime ?? double.MaxValue).ToList();
        for (int i = 0; i < classes.Count; i++)
        {
            _laneOf[classes[i].Key] = i;
            _laneName.Add(classes[i].First().ClassLabel);
            _laneClass.Add(classes[i].Key);
        }
        _laneY = new float[Math.Max(1, classes.Count)];
    }

    private void LayoutProfile(HudPainter p, HudView v, RectangleF area)
    {
        float d = p.Density;
        float strength = (float)(v.Options.Number("bend") / 100);
        _amp = ProfileHeight * ProfileAmp * d * strength;
        float height = ProfileHeight * d + Math.Max(0, _amp - ProfileHeight * ProfileAmp * d) * 2;
        var sectors = v.Frame.Session.Sectors;
        bool marks = v.Options.Bool("sectors") && sectors.Count > 1;
        _sizes[0] = marks ? height - StripRow * d : height;
        _sizes[1] = marks ? StripRow * d : -1;
        p.NeedBelow(area, height);
        p.Arrange(v, "flatmap.profile", new RectangleF(area.X, Centred(area, height), area.Width, height), false, 0, ProfileParts, _sizes.AsSpan(0, 2), _boxes.AsSpan(0, 2));
        _mid = _boxes[0].Y + _boxes[0].Height / 2 + ProfileDrop * d;
        if (marks) _amp = Math.Min(_amp, _boxes[0].Height / 2 - 6 * d);
        _x0 = area.X + 14 * d;
        _x1 = area.Right - 14 * d;
        var key = (_x0, _x1, _mid, _amp, (float[]?)_shape);
        if (key != _profileFor)
        {
            _profileFor = key;
            int n = Math.Max(2, (int)((_x1 - _x0) / 1.5f));
            _profile = new PointF[n + 1];
            for (int i = 0; i <= n; i++)
            {
                double pct = (double)i / n;
                _profile[i] = new PointF(_x0 + (_x1 - _x0) * (float)pct, ProfileY(i == n ? 0.999999 : pct));
            }
        }
        if (_edgeW > 0) p.G.DrawLines(p.Pen(_edgeColor, _trackW + 2 * _edgeW), _profile);
        p.G.DrawLines(p.Pen(_trackColor, _trackW), _profile);
        StartLine(p, _x0, ProfileY(0), 9);
        if (marks)
        {
            foreach (var sec in sectors)
                if (sec.StartPct is > 0 and < 1) Tick(p, MathF.Round(X(sec.StartPct)) + 0.5f, ProfileY(sec.StartPct), 7);
            SectorLabels(p, sectors, _boxes[1]);
        }
        if (v.Options.Bool("turns"))
            for (int i = 0; i < _turnPct.Length; i++)
            {
                double pct = _turnPct[i];
                float side = FlatMapShape.At(_shape, pct) >= 0 ? -1 : 1;
                TurnText(p, i, X(pct), ProfileY(pct) + side * ProfileLabel * d);
            }
    }

    private float ProfileY(double pct) => _mid - FlatMapShape.At(_shape, pct) * _amp;

    private void LayoutBar(HudPainter p, HudView v, RectangleF area)
    {
        float d = p.Density;
        if (!_upright)
        {
            p.NeedBelow(area, BarHeight * d);
            _y = area.Y + area.Height / 2;
            _x0 = area.X + 16 * d;
            _x1 = area.Right - 16 * d;
            Track(p, _x0, _y, _x1, _y);
            Driven(p, _x0, X(_myPct), _y);
            foreach (var s in v.Frame.Session.Sectors)
                if (s.StartPct is > 0 and < 1) Tick(p, MathF.Round(X(s.StartPct)) + 0.5f, _y, 6);
            StartLine(p, _x0, _y, 7);
            return;
        }
        p.Need(UprightWidth * d, (float)v.Config.H);
        float width = Math.Min(area.Width, UprightWidth * d);
        Span<RectangleF> cols = stackalloc RectangleF[2];
        p.Arrange(v, "flatmap.upright", new RectangleF(area.X, area.Y, width, area.Height), true, 0, UprightParts, stackalloc float[] { Math.Max(1, width / 2 - 7 * d), 26 * d }, cols);
        var labels = cols[0];
        _cx = cols[1].X + 13 * d;
        _bottom = area.Bottom - UprightEnd * d;
        _top = area.Y + UprightEnd * d;
        Track(p, _cx, _bottom, _cx, _top);
        float done = UprightY(_myPct);
        if (_driven && _bottom - done > 2) p.Fill(new RectangleF(_cx - _trackW / 2, done, _trackW, _bottom - done), HudPalette.Alpha(p.P.Accent, 140), _trackW / 2);
        if (_startLine)
        {
            float r = Reach(p, 9, 3);
            p.Line(_cx - r, _bottom, _cx + r, _bottom, p.P.Heading, 3 * d);
        }
        var font = p.Tiny;
        float h = p.LineHeight(font), last = float.MaxValue;
        for (int i = 0; i < _turnPct.Length; i++)
        {
            float y = UprightY(_turnPct[i]);
            float room = labels.Width;
            if (last - y < 12 * d || p.Measure(_turnText[i], font) > room - 2 * d) continue;
            p.Text(_turnText[i], font, p.P.Muted, new RectangleF(labels.X, y - h / 2, room, h), labels.X < cols[1].X ? HAlign.Right : HAlign.Left, VAlign.Center, false);
            last = y;
        }
    }

    private float UprightY(double pct) => _bottom - (_bottom - _top) * (float)(pct - Math.Floor(pct));

    private bool Place(TelemetryFrame f, int car, double pct, bool onPit, bool pitLane, out float x, out float y)
    {
        x = y = 0;
        switch (_style)
        {
            case Around:
                double dd = FieldOrder.Wrap(pct, _myPct);
                if (Math.Abs(dd) > _range * 0.98) return false;
                x = AroundX(dd);
                y = _y;
                return true;
            case Lanes:
                if (!f.Session.ByCar.TryGetValue(car, out var driver) || !_laneOf.TryGetValue(driver.ClassId, out int lane) || lane >= _laneY.Length) return false;
                x = X(pct);
                y = _laneY[lane];
                return true;
            case Profile:
                x = X(pct);
                y = ProfileY(pct);
                return true;
            case Ring:
                (x, y) = RingAt(pct);
                return true;
            case Bar when _upright:
                x = _cx;
                y = UprightY(pct);
                return true;
            case Bar:
                x = X(pct);
                y = _y;
                return true;
            default:
                x = X(pct);
                y = onPit && pitLane ? _pitY : _y;
                return true;
        }
    }

    private readonly MapCarColors _colors = new();
    private readonly PointF[] _trail = new PointF[MapTrail.Points];
    private readonly bool[] _trailPlaced = new bool[MapTrail.Points];

    private Color CarColor(HudPainter p, HudView v, SessionInfo s, DriverEntry driver, int car, double pct, bool onPit, bool plain, bool oneColor, Color others)
    {
        if (_colors.Rule(v, car, driver, pct, onPit) is { } rule) return onPit && !_colors.PitsColored ? HudPalette.Alpha(rule, 110) : rule;
        var color = oneColor ? others : _colors.Class(s, driver.ClassId) ?? (plain ? others : p.ClassColor(s, driver.ClassId));
        return onPit ? HudPalette.Alpha(color, 110) : color;
    }

    private void Trail(HudPainter p, HudView v, float myDot, bool pitLane)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (me < 0 || me >= TelemetryFrame.MaxCars || f.CarLapDistPct[me] is var pct && pct < 0) return;
        double share = MapTrail.Share(v.Options, f.Session.TrackLengthKm);
        bool onPit = f.CarOnPitRoad[me];
        for (int i = 0; i < MapTrail.Points; i++)
        {
            double at = MapTrail.At(pct, share, i);
            at -= Math.Floor(at);
            _trailPlaced[i] = Place(f, me, at, onPit, pitLane, out float x, out float y);
            _trail[i] = new PointF(x, y);
        }
        float jump = Math.Max(12 * p.Density, Math.Min(p.Bounds.Width, p.Bounds.Height) / 3);
        MapTrail.Draw(p, _trail, _trailPlaced, MapTrail.Ink(p, v.Options), Math.Max(2 * p.Density, Math.Min(_trackW, myDot)), jump);
    }

    private void Cars(HudPainter p, HudView v, float dot)
    {
        var f = v.Frame;
        var s = f.Session;
        float d = p.Density;
        bool multiclass = s.NumCarClasses > 1;
        bool around = _style == Around;
        bool text = (_style == Strip || _style == Lanes || _style == Ring) && v.Options.Bool("positions");
        bool carNumbers = (_style == Strip || _style == Ring) && v.Options.Value("dotText") == "number";
        bool pitLane = _style == Strip && v.Options.Bool("pit");
        int me = f.PlayerCarIdx;
        bool lapColors = around && v.Options.Bool("lapColors") && f.SessionKind == SessionKind.Race && me >= 0 && me < TelemetryFrame.MaxCars && f.CarLapDistPct[me] >= 0;
        double myDist = lapColors ? FieldOrder.Distance(f, me) ?? 0 : 0;
        var others = v.Options.ColorOf("carColor") ?? p.P.MapCars ?? HudPalette.Mix(p.P.Surface, p.P.Text, 0.8);
        bool oneColor = v.Options.ColorOf("carColor") is not null;
        var myColor = v.Options.ColorOf("myColor") ?? p.P.Player;
        _colors.Begin(p, v);
        if (v.Options.Bool("trail")) Trail(p, v, dot + 2 * d, pitLane);
        int n = 0;
        for (int pass = 0; pass < 2; pass++)
            for (int car = 0; car < TelemetryFrame.MaxCars; car++)
            {
                bool mine = car == me;
                if (mine != (pass == 1)) continue;
                double pct = f.CarLapDistPct[car];
                if (pct < 0 || !s.ByCar.TryGetValue(car, out var driver) || !driver.Races || !v.ClassShown(car)) continue;
                bool onPit = f.CarOnPitRoad[car];
                if (onPit && !mine && _style == Strip && !pitLane) continue;
                if (!Place(f, car, pct, onPit, pitLane, out float x, out float y)) continue;
                var color = mine ? myColor : CarColor(p, v, s, driver, car, pct, onPit, around || !multiclass || oneColor, oneColor, others);
                float r = mine ? dot + 2 * d : dot;
                int laps = lapColors && !mine ? MapWidget.LapDiff(f, car, pct, _myPct, myDist) : 0;
                if (mine)
                {
                    float halo = MapMarker.Outer(r, d);
                    if (_pulse) MapMarks.Pulse(p, x, y, halo, p.P.AccentText, _now);
                    if (p.P.Dark && !p.ReducedGlow) p.Dot(x, y, halo + 3 * d, HudPalette.Alpha(p.P.Accent, 50));
                    var (mx, my) = _style == Ring ? RingTangent(pct) : (_upright ? 0f : 1f, _upright ? -1f : 0f);
                    _me.Draw(p, x, y, r, mx, my, color);
                    r = halo;
                }
                else
                {
                    if (laps != 0) p.Dot(x, y, r + 2 * d, laps > 0 ? p.P.Lapping : p.P.Lapped);
                    else p.Dot(x, y, r + d, p.P.Bg);
                    p.Dot(x, y, r, color);
                    if (_rivalRings && car == _rivals.Ahead) MapMarks.Ring(p, x, y, r + 3.5f * d, p.P.Attack, 2 * d);
                    else if (_rivalRings && car == _rivals.Behind) MapMarks.Ring(p, x, y, r + 3.5f * d, p.P.Defend, 2 * d);
                }
                _dotX[n] = x;
                _dotY[n] = y;
                _dotR[n] = r;
                _dotCar[n] = car;
                _dotColor[n] = color;
                n++;
            }
        _dotCount = n;
        if (!text) return;
        MapWidget.Covered(_dotX, _dotY, _dotR, n, _dotCovered);
        for (int i = 0; i < n; i++)
        {
            int car = _dotCar[i];
            if (car == me || _dotCovered[i] || !s.ByCar.TryGetValue(car, out var driver) || MapWidget.Label(f, driver, car, carNumbers) is not { Length: > 0 } label) continue;
            DotLabels.Draw(p, label, _dotX[i], _dotY[i], _dotR[i], _dotColor[i]);
        }
    }
}
