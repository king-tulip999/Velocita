using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class MapWidget : HudWidget
{
    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        TitleRow,
        HudOption.Number("zoom", "Zoom", 1, 1, 8, 0.5, null, "1 shows the whole track; above that the map closes in on your car"),
        HudOption.Bool("rotate", "Turn with my car", false, "Your direction of travel points up"),
        HudOption.Number("mapAngle", "Map angle", 0, 0, 345, 15, "°", "Turns the whole map. 0 is the track file's own way up"),
        HudOption.Bool("turns", "Turn numbers", true, "Numbers that would overlap are left out"),
        HudOption.Bool("nextTurn", "Next turn", true, "The name of the next corner above the map"),
        HudOption.Bool("gaps", "Ahead and behind gaps", false, "Seconds to the car ahead and behind, under the map"),
        HudOption.Bool("rivalRings", "Ring the cars ahead and behind", true, "Blue ring on the car ahead, orange on the car behind"),
        HudOption.Number("trackWidth", "Track width", 100, 40, 400, 10, "%", "100 is the track's real width, drawn to scale"),
        HudOption.Number("edgeWidth", "Border width", 1, 0, 10, 0.5, "px", "0 for no border"),
        HudOption.Choice("trackStyle", "Look", FlatTrack, new HudChoice(FlatTrack, "Flat"), new HudChoice(NeonTrack, "Neon tube", "The track drawn as a glowing tube in the accent color, or your own track color")),
        HudOption.Bool("speedHeat", "Speed heat", false, "The track colored by your speed on your best lap: blue where it's slowest, through green and yellow, to red where it's fastest. Needs Session Stats and 3 clean laps in this car and track"),
        MapTrackLook.Look,
        MapTrackLook.TrackColor,
        MapTrackLook.EdgeColor,
        HudOption.Bool("pitLane", "Pit lane", true, "Draw the pit lane next to the track"),
        HudOption.Color("pitColor", "Pit lane color", "Until one is picked, blue"),
        HudOption.Bool("startLine", "Start / finish line", true),
        HudOption.Choice("sectors", "Sectors", SectorsOff,
            new HudChoice(SectorsOff, "Off"),
            new HudChoice(SectorLines, "Lines between sectors"),
            new HudChoice(SectorTimes, "Colored by my times", "Purple: your best. Green: faster than your last lap. Yellow: slower. The sector you're in shows in the accent color")),
        HudOption.Choice("dotStyle", "Style", "dot", new HudChoice("dot", "Dot"), new HudChoice("pill", "Pill"), new HudChoice("circle", "Circle"), new HudChoice(ArrowDots, "Arrow", "Each car as a small arrow pointing the way it drives. No text on the arrows")),
        HudOption.Number("dotSize", "Dot size", 100, 50, 300, 10, "%"),
        HudOption.Number("myDotSize", "My dot size", 100, 50, 300, 10, "%", "Compared with the other dots"),
        HudOption.Color("myColor", "My color", "Until one is picked, the overlay's accent color"),
        HudOption.Color("carColor", "Other cars' color", "Until one is picked, grey with one class and iRacing's class colors with several. A picked color is used for every class"),
        HudOption.Bool("positions", "Text on the dots", true, "Shown once the dots are big enough"),
        HudOption.Choice("dotText", "Text", "position", new HudChoice("position", "Class position"), new HudChoice("number", "Car number")),
        HudOption.Bool("spread", "Spread packs along the track", true, "Cars in a pack slide a little along the track so their numbers fit"),
        HudOption.Int("maxMove", "Max move", 8, 0, 20, "%", "How far, as a share of a lap, a car may slide from where it really is"),
        HudOption.Bool("lapColors", "Lap colors", false, "Race only. Red edge: lapping you. Blue edge: a lap or more behind you"),
        HudOption.Bool("pit", "Cars on pit road", true, "Dimmed where iRacing places them along the track"),
        HudOption.Number("closeGap", "Ring close cars", 0, 0, 5, 0.5, Units.S, "A white ring on cars this many seconds or less ahead of or behind you. 0 for off"),
        HudOption.Bool("incidents", "Off-track and stopped cars", false, "A yellow ring for a few seconds after a car leaves the track or stops on it while racing"),
        HudOption.Bool("radar", "Zoom in when a car is close", false, "The map closes in around your car and turns with it, with the cars drawn to size, then zooms back out after 1.5 s of clear road"),
        HudOption.Number("radarAt", "When a car is within", 20, 5, 60, 1, Units.M),
        HudOption.Number("radarRange", "Zoomed-in range", 35, 15, 80, 1, Units.M, "How far around you the zoomed-in map reaches"),
        HudOption.Bool("radarRings", "Distance rings when zoomed in", true),
        HudOption.Bool("cornerZoom", "Next corner close-up", false, "A small zoomed-in view of the next corner in the map's lower right corner, with the cars near it"),
        MapTrail.On,
        MapTrail.Length,
        MapTrail.Color,
        MapCornerLabels.Size,
        MapDotOutline.Width,
        MapDotOutline.Color,
        MapBackdrop.Shape,
        MapBrakeMarks.On,
        MapBrakeMarks.Color,
        MapPaceCar.On,
        MapPaceCar.Gap,
    }.Concat(MapCarColors.All).Concat(MapSectorColors.All).ToArray();

    public const string SectorsOff = "off", SectorLines = "lines", SectorTimes = "times";


    private const float PitMinPx = 2.5f;
    private const double HeadingLookMetres = 25;
    private const double TurnSettleSeconds = 0.3, MarkerTurnSeconds = 0.15;

    private readonly HudMapSource _maps = new();
    private TrackMap? _angleFor;
    private TrackMap? _builtFor;
    private RectangleF _extent;
    private float _reach;
    private GraphicsPath? _surface, _centre, _pit, _pitLines;
    private float _pitWidth, _pitLaneWidth;
    private GraphicsPath? _pitLanes;
    private float _angle;
    private bool _angleSet;
    private long _angleAt;
    private MapView _view;
    private readonly Matrix _toScreen = new();
    private readonly Matrix _back = new();
    private readonly List<RectangleF> _labels = new();
    private readonly RectangleF[] _avoid = new RectangleF[TelemetryFrame.MaxCars + 1];
    private int _avoidCount;
    private readonly MapMarker _marker = new();
    private const float LabelReach = 0.95f;
    private readonly float[] _dotX = new float[TelemetryFrame.MaxCars], _dotY = new float[TelemetryFrame.MaxCars], _dotR = new float[TelemetryFrame.MaxCars];
    private readonly int[] _dotCar = new int[TelemetryFrame.MaxCars];
    private readonly Color[] _dotColor = new Color[TelemetryFrame.MaxCars];
    private readonly bool[] _dotCovered = new bool[TelemetryFrame.MaxCars];
    private const float BadgeHeight = 1.8f;
    private const double TextReturnSeconds = 0.2;
    private const double SlideSettleSeconds = 0.05;
    private const float SlidePixelsPerSecond = 240;
    private readonly Badge[] _badges = new Badge[TelemetryFrame.MaxCars];
    private readonly int[] _order = new int[TelemetryFrame.MaxCars], _chain = new int[TelemetryFrame.MaxCars], _blockCount = new int[TelemetryFrame.MaxCars];
    private readonly double[] _orderKey = new double[TelemetryFrame.MaxCars], _chainKey = new double[TelemetryFrame.MaxCars];
    private readonly double[] _real = new double[TelemetryFrame.MaxCars], _need = new double[TelemetryFrame.MaxCars], _placed = new double[TelemetryFrame.MaxCars], _blockSum = new double[TelemetryFrame.MaxCars];
    private readonly double[] _shown = new double[TelemetryFrame.MaxCars];
    private readonly bool[] _hasShown = new bool[TelemetryFrame.MaxCars];
    private readonly long[] _clearSince = new long[TelemetryFrame.MaxCars];
    private long _badgesAt;

    private struct Badge
    {
        public int Car;
        public double Rel, Shift;
        public float X, Y, HalfW, HalfH;
        public Color Color;
        public Color? Edge;
        public string? Label;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Track map")) return;
        var f = v.Frame;
        var area = p.Header("Track map", HeaderRight(f));
        if (_maps.Get(p, f) is not { } map)
        {
            if (_maps.Loading)
            {
                p.Text("Loading the map", p.Body, p.P.Muted, area, HAlign.Center, VAlign.Center);
                return;
            }
            float line = p.LineHeight(p.Body);
            var upper = new RectangleF(area.X, area.Y + area.Height / 2 - line, area.Width, line);
            p.Text("No map yet", p.Body, p.P.Muted, upper, HAlign.Center, VAlign.Center);
            p.Text("Drive one clean lap", p.Body, p.P.Muted, upper with { Y = upper.Bottom }, HAlign.Center, VAlign.Center);
            return;
        }
        if (!ReferenceEquals(map, _angleFor))
        {
            _angleFor = map;
            _angleSet = false;
        }
        float d = p.Density;
        _now = v.Now;
        _rivals = v.Options.Bool("gaps") || v.Options.Bool("rivalRings") ? Rivals.Of(v) : (-1, -1);
        _rivalRings = v.Options.Bool("rivalRings");
        _gapTags = v.Options.Bool("gaps");
        _tagBoxes.Clear();
        area = Parts(p, v, area);
        string back = v.Options.Choice("mapBack");
        _circle = back == MapBackdrop.Circle ? MapBackdrop.Disc(area) : RectangleF.Empty;
        MapBackdrop.Draw(p, back, area);
        float side = Math.Min(area.Width, area.Height);
        float dot = Math.Clamp(side / 60, 4, 8) * d * (float)(v.Options.Number("dotSize") / 100);
        if (v.Options.Bool("positions") && v.Options.Value("dotStyle") is not ("pill" or "circle" or ArrowDots)) dot = Math.Max(dot, LabelDot(p, v));
        Build(map);
        float mine = (dot + 2 * d) * (float)(v.Options.Number("myDotSize") / 100);
        float widthScale = (float)(v.Options.Number("trackWidth") / 100);
        float edgePx = (float)v.Options.Number("edgeWidth") * d;
        float grow = Math.Max(0, widthScale - 1) * map.Width / 2;
        _view = View(p, v, map, area, Math.Max(dot, mine) + 2 * d, edgePx, grow);
        float radar = RadarZoom(p, v, map, area, Math.Max(dot, mine) + 2 * d);
        var (track, edge) = MapTrackLook.Colors(p, v.Options);
        bool neon = v.Options.Choice("trackStyle") == NeonTrack;
        if (neon && !MapTrackLook.Picking(v.Options)) track = p.P.Accent;
        UpdateHeat(p, v, map);
        var g = p.G;
        _backdrop.Clip(p, back, area);
        _toScreen.Reset();
        _toScreen.Translate(_view.Screen.X, _view.Screen.Y);
        _toScreen.Rotate(_view.Angle * 180 / MathF.PI);
        _toScreen.Scale(_view.Scale, _view.Scale);
        _toScreen.Translate(-_view.Centre.X, -_view.Centre.Y);
        var pitColor = v.Options.ColorOf("pitColor") ?? p.P.MapPit ?? p.P.Lapped;
        DrawTrackLayer(p, map, new TrackLook(track, edge, pitColor, widthScale, edgePx, v.Options.Bool("pitLane"), neon, _heat is null ? 0 : _heatVersion), area);
        if (v.Options.Choice("sectors") is var sectorMode && sectorMode != SectorsOff) Sectors(p, v, map, widthScale, edgePx, sectorMode == SectorTimes);
        if (v.Options.Bool("brakeMarks")) BrakeMarks(p, v, map, widthScale, edgePx);
        Watch(p, v);
        if (v.Options.Bool("startLine") && map.StartLine is { } sf)
        {
            var (a, b) = StartLine(sf.A, sf.B, widthScale, edgePx / _view.Scale);
            a = _view.ToScreen(a);
            b = _view.ToScreen(b);
            p.Line(a.X, a.Y, b.X, b.Y, p.P.Heading, Math.Max(2, 3 * d));
        }
        _avoidCount = 0;
        _colors.Begin(p, v);
        if (v.Options.Bool("trail")) Trail(p, v, map, mine);
        _zoomBox = v.Options.Bool("cornerZoom") && radar < 0.5f ? ZoomBox(p, v, map, area) : RectangleF.Empty;
        if (radar >= 0.5f) RadarCars(p, v, radar, area);
        else if (v.Options.Value("dotStyle") is "pill" or "circle") Badges(p, v, map, dot, mine);
        else Cars(p, v, map, dot, mine);
        if (v.Options.Bool("paceCar")) PaceCar(p, v, map, dot);
        if (v.Options.Bool("turns")) Turns(p, map, area, MapCornerLabels.Px(v.Options));
        if (!_zoomBox.IsEmpty) CornerZoom(p, v, map, area, _zoomBox, track, edge, widthScale, neon ? 0 : edgePx);
        g.ResetClip();
    }

    private static readonly string[] MapParts = { "next", "map", "gaps", "sectors" };
    private static readonly int[] PartDrop = { 0, 2, 3 };
    private const float MinMap = 110;
    private readonly float[] _partSizes = new float[4];
    private readonly RectangleF[] _partBoxes = new RectangleF[4];
    private double _now;
    private (int Ahead, int Behind) _rivals = (-1, -1);
    private bool _rivalRings, _gapTags;
    private object? _headerTrack;
    private int? _headerLap;
    private string _headerText = "";
    private string? _nextName;
    private long _nextBucket = long.MinValue;
    private string _nextText = "";
    private (int Count, double Gap) _closeKey = (-1, 0);
    private string _closeText = "";
    private static readonly string[] SectorNames = Enumerable.Range(1, 12).Select(i => "S" + i.ToString(CultureInfo.InvariantCulture)).ToArray();

    private string HeaderRight(TelemetryFrame f)
    {
        string track = f.Session.TrackDisplayName;
        if (ReferenceEquals(track, _headerTrack) && f.Lap == _headerLap) return _headerText;
        _headerTrack = track;
        _headerLap = f.Lap;
        return _headerText = f.Lap is { } lap and > 0 ? PooledText.Concat(track, " · lap ", lap.ToString(CultureInfo.InvariantCulture)) : track;
    }

    private RectangleF Parts(HudPainter p, HudView v, RectangleF area)
    {
        float d = p.Density, row = MapMarks.TagHeight(p) + 2 * d, gap = 6 * d;
        var tracker = v.Race.Laps;
        bool times = v.Options.Choice("sectors") == SectorTimes && tracker.SectorStarts.Count >= 2;
        string? next = v.Options.Bool("nextTurn") ? NextText(v) : null;
        bool close = v.Options.Number("closeGap") > 0;
        bool gaps = close || _gapTags && (_rivals.Ahead >= 0 || _rivals.Behind >= 0);
        _partSizes[0] = next is null ? -1 : row;
        _partSizes[1] = 0;
        _partSizes[2] = gaps ? row : -1;
        _partSizes[3] = times ? MathF.Round(30 * d) : -1;
        foreach (int i in PartDrop)
        {
            float extra = 0;
            for (int k = 0; k < 4; k++) if (k != 1 && _partSizes[k] > 0) extra += _partSizes[k] + gap;
            if (area.Height - extra >= MinMap * d) break;
            _partSizes[i] = -1;
        }
        p.Arrange(v, "map", area, false, gap, MapParts, _partSizes, _partBoxes);
        if (_partSizes[0] > 0) MapMarks.Tag(p, _partBoxes[0].X, _partBoxes[0].Y + _partBoxes[0].Height / 2, next!, HudPalette.Alpha(p.P.Heading, 230));
        if (_partSizes[2] > 0) Gaps(p, v, _partBoxes[2], close);
        if (_partSizes[3] > 0) SectorTiles(p, v, _partBoxes[3]);
        return _partBoxes[1];
    }

    private string? NextText(HudView v)
    {
        var f = v.Frame;
        var turns = v.Race.Turns.All;
        int me = f.PlayerCarIdx;
        if (turns.Count == 0 || me < 0 || me >= TelemetryFrame.MaxCars || f.CarLapDistPct[me] < 0) return null;
        double my = f.CarLapDistPct[me];
        var (pct, name) = turns[0];
        double ahead = pct + 1 - my;
        foreach (var t in turns)
            if (t.Pct > my) { (pct, name) = t; ahead = t.Pct - my; break; }
        bool far = v.Options.Bool("rotate") || v.Options.Number("zoom") > 1;
        long bucket = far && f.Session.TrackLengthKm is > 0 and var km ? (long)Math.Round(ahead * km * 100) : -1;
        if (ReferenceEquals(name, _nextName) && bucket == _nextBucket) return _nextText;
        _nextName = name;
        _nextBucket = bucket;
        return _nextText = bucket < 0 ? PooledText.Concat("Next ", name) : PooledText.Concat("Next: ", name, PooledText.Concat(" in ", RaceFormat.Distance(bucket * 10, v.Units)));
    }

    private void Gaps(HudPainter p, HudView v, RectangleF r, bool close)
    {
        var f = v.Frame;
        float cy = r.Y + r.Height / 2;
        if (close)
        {
            int n = 0;
            double within = v.Options.Number("closeGap");
            int me = f.PlayerCarIdx;
            if (me >= 0 && me < TelemetryFrame.MaxCars)
                for (int car = 0; car < TelemetryFrame.MaxCars; car++)
                    if (car != me && f.CarLapDistPct[car] >= 0 && !f.CarOnPitRoad[car] && v.ClassShown(car)
                        && FieldOrder.GapSeconds(f, me, car, v.Race.Profile) is { } g && Math.Abs(g) <= within) n++;
            if (_closeKey != (n, within))
            {
                _closeKey = (n, within);
                _closeText = PooledText.Concat(RaceFormat.Count(n, "car"), " within ", PooledText.Number("", within, "0.#", CultureInfo.InvariantCulture, " " + Units.S));
            }
            MapMarks.Tag(p, r.X, cy, _closeText, p.P.Warn);
            return;
        }
        int mine = f.PlayerCarIdx;
        if (_rivals.Ahead >= 0 && FieldOrder.GapSeconds(f, mine, _rivals.Ahead, v.Race.Profile) is { } a)
            MapMarks.Tag(p, r.X, cy, PooledText.Number("Ahead ", Math.Abs(a), "0.0", CultureInfo.InvariantCulture, " " + Units.S), p.P.Attack);
        if (_rivals.Behind >= 0 && FieldOrder.GapSeconds(f, mine, _rivals.Behind, v.Race.Profile) is { } b)
            MapMarks.Tag(p, r.Right, cy, PooledText.Number("Behind ", Math.Abs(b), "0.0", CultureInfo.InvariantCulture, " " + Units.S), p.P.Defend, HAlign.Right);
    }

    private void RivalRing(HudPainter p, int car, float x, float y, float r)
    {
        if (!_rivalRings || _closeGap > 0 || car < 0) return;
        if (car == _rivals.Ahead) MapMarks.Ring(p, x, y, r + 3.5f * p.Density, p.P.Attack, 2 * p.Density);
        else if (car == _rivals.Behind) MapMarks.Ring(p, x, y, r + 3.5f * p.Density, p.P.Defend, 2 * p.Density);
    }

    private readonly List<RectangleF> _tagBoxes = new();

    private void CloseTag(HudPainter p, float x, float y, float r, double gap)
    {
        string text = PooledText.Concat(RaceFormat.Gap(-gap, 1), " " + Units.S);
        float w = MapMarks.TagWidth(p, text), h = MapMarks.TagHeight(p), cy = y - r - 11 * p.Density;
        var box = new RectangleF(x - w / 2, cy - h / 2, w, h);
        foreach (var other in _tagBoxes) if (other.IntersectsWith(box)) return;
        _tagBoxes.Add(box);
        MapMarks.Tag(p, x, cy, text, p.P.Warn, HAlign.Center);
    }

    private void BestSectors(LapTracker tracker)
    {
        var laps = tracker.Laps;
        int n = tracker.SectorStarts.Count;
        var key = (laps.Count, n, laps.Count > 0 ? laps[^1].Lap : -1);
        if (key == _bestKey) return;
        _bestKey = key;
        _bestSectors = LapMath.BestSectors(laps, n);
    }

    private void SectorTiles(HudPainter p, HudView v, RectangleF r)
    {
        var tracker = v.Race.Laps;
        int n = tracker.SectorStarts.Count;
        BestSectors(tracker);
        float d = p.Density, gap = 4 * d, w = (r.Width - gap * (n - 1)) / n;
        if (w < 30 * d) return;
        var laps = tracker.Laps;
        var previous = laps.Count > 0 ? laps[^1].Sectors : null;
        var current = tracker.CurrentSectors;
        var font = p.SmallBold;
        for (int i = 0; i < n; i++)
        {
            var box = new RectangleF(r.X + i * (w + gap), r.Y, w, r.Height);
            p.Tile(box);
            string value = RaceFormat.Missing;
            Color ink = p.P.Muted, edge = Color.Empty;
            if (i < current.Count && current[i] is { } time)
            {
                double? best = i < _bestSectors.Length ? _bestSectors[i] : null;
                var grade = Grade(time, best, previous is not null && i < previous.Count ? previous[i] : null);
                edge = MapSectorColors.Of(p, v.Options, grade);
                ink = MapSectorColors.PickedFor(p, v.Options, grade) ?? grade switch { SectorGrade.Best => p.P.Fastest, SectorGrade.Faster => p.P.GoodText, _ => p.P.WarnText };
                value = best is { } b ? RaceFormat.Gap(time - b, 2) : RaceFormat.LapTime(time, 2);
            }
            else if (i == tracker.CurrentSector)
            {
                value = "now";
                ink = MapSectorColors.CurrentPicked(p, v.Options) ?? p.P.Heading;
                edge = ink;
            }
            var inner = box.Inflated(-6 * d, 0);
            string label = i < SectorNames.Length ? SectorNames[i] : "S";
            float lw = p.Measure(label, p.Label) + 5 * d;
            p.Text(label, p.Label, p.P.Muted, new RectangleF(inner.X, inner.Y, lw, inner.Height));
            p.Text(value, font, ink, new RectangleF(inner.X + lw, inner.Y, Math.Max(0, inner.Width - lw), inner.Height));
            if (edge != Color.Empty) p.Fill(new RectangleF(box.X, box.Bottom - 2 * d, box.Width, 2 * d), edge);
        }
    }

    private readonly record struct TrackLook(Color Track, Color Edge, Color Pit, float Width, float EdgePx, bool PitLane, bool Neon, int Heat);

    private readonly record struct TrackLayerKey(TrackMap Map, MapView View, TrackLook Look, RectangleF Area, System.Numerics.Matrix3x2 Device, float Density);

    private TrackLayerKey? _layerKey;
    private Bitmap? _layer;
    private Rectangle _layerAt;

    private void DrawTrackLayer(HudPainter p, TrackMap map, TrackLook look, RectangleF area)
    {
        var g = p.G;
        var t = g.TransformElements;
        if (t.M12 != 0 || t.M21 != 0 || t.M11 <= 0 || t.M22 <= 0)
        {
            DrawTrackDirect(p, map, look);
            return;
        }
        var key = new TrackLayerKey(map, _view, look, area, t, p.Density);
        if (_layerKey != key)
        {
            DropLayer();
            _layerKey = key;
            DrawTrackDirect(p, map, look);
            return;
        }
        if (_layer is null)
        {
            _layerAt = Rectangle.FromLTRB((int)MathF.Floor(area.Left * t.M11 + t.M31), (int)MathF.Floor(area.Top * t.M22 + t.M32),
                (int)MathF.Ceiling(area.Right * t.M11 + t.M31), (int)MathF.Ceiling(area.Bottom * t.M22 + t.M32));
            if (_layerAt.Width < 1 || _layerAt.Height < 1)
            {
                DrawTrackDirect(p, map, look);
                return;
            }
            _layer = new Bitmap(_layerAt.Width, _layerAt.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var lg = Graphics.FromImage(_layer);
            lg.SmoothingMode = g.SmoothingMode;
            lg.PixelOffsetMode = g.PixelOffsetMode;
            lg.CompositingQuality = g.CompositingQuality;
            var shifted = t;
            shifted.M31 -= _layerAt.X;
            shifted.M32 -= _layerAt.Y;
            lg.TransformElements = shifted;
            lg.SetClip(area);
            lg.MultiplyTransform(_toScreen);
            DrawTrack(lg, p, map, look);
        }
        var interpolation = g.InterpolationMode;
        g.ResetTransform();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(_layer, _layerAt, 0, 0, _layerAt.Width, _layerAt.Height, GraphicsUnit.Pixel);
        g.InterpolationMode = interpolation;
        g.TransformElements = t;
    }

    private void DropLayer()
    {
        _layer?.Dispose();
        _layer = null;
        _layerKey = null;
    }

    private void DrawTrackDirect(HudPainter p, TrackMap map, TrackLook look)
    {
        var g = p.G;
        _back.Reset();
        _back.Multiply(_toScreen);
        _back.Invert();
        g.MultiplyTransform(_toScreen);
        DrawTrack(g, p, map, look);
        g.MultiplyTransform(_back);
    }

    private void DrawTrack(Graphics g, HudPainter p, TrackMap map, TrackLook look)
    {
        float k = _view.Scale;
        float edge = look.EdgePx / k;
        if (look.Neon) DrawNeon(g, p, map, look);
        else if (_surface is not null && look.Width >= 1)
        {
            float grow = (look.Width - 1) * map.Width;
            if (edge > 0) g.DrawPath(p.Pen(look.Edge, grow + 2 * edge), _surface);
            g.FillPath(p.Brush(look.Track), _surface);
            if (grow > 0) g.DrawPath(p.Pen(look.Track, grow), _surface);
        }
        else if (_centre is not null)
        {
            float w = Math.Max(2 / k, map.Width * look.Width);
            if (edge > 0) g.DrawPath(p.Pen(look.Edge, w + 2 * edge), _centre);
            g.DrawPath(p.Pen(look.Track, w), _centre);
        }
        DrawHeat(g, p, map, look);
        if (look.PitLane)
        {
            float lanePx = Math.Max(PitMinPx * p.Density, _pitLaneWidth * k);
            if (_pitLanes is not null) g.DrawPath(p.Pen(look.Pit, lanePx / k), _pitLanes);
            if (_pit is not null) g.FillPath(p.Brush(look.Pit), _pit);
            if (_pitLines is not null) g.DrawPath(p.Pen(look.Pit, Math.Max(PitMinPx * p.Density, _pitWidth * k) / k), _pitLines);
        }
    }

    internal static (PointF A, PointF B) StartLine(PointF a, PointF b, float widthScale, float edge)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len <= 0) return (a, b);
        float half = len * widthScale / 2 + edge;
        float mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2, ux = dx / len, uy = dy / len;
        return (new PointF(mx - ux * half, my - uy * half), new PointF(mx + ux * half, my + uy * half));
    }

    public override void Dispose()
    {
        DropLayer();
        _backdrop.Dispose();
        foreach (var path in new[] { _surface, _centre, _pit, _pitLines, _pitLanes }) path?.Dispose();
        (_surface, _centre, _pit, _pitLines, _pitLanes) = (null, null, null, null, null);
        foreach (var path in _sectorPaths) path?.Dispose();
        _sectorPaths = Array.Empty<GraphicsPath?>();
        for (int i = 0; i < _heatPaths.Length; i++) { _heatPaths[i]?.Dispose(); _heatPaths[i] = null; }
        for (int i = 0; i < _heatPens.Length; i++) { _heatPens[i]?.Dispose(); _heatPens[i] = null; }
        _heatFor = (null, null);
        _sectorMap = null;
        _builtFor = null;
        _toScreen.Dispose();
        _back.Dispose();
    }

    private MapView View(HudPainter p, HudView v, TrackMap map, RectangleF area, float margin, float edgePx, float grow)
    {
        var extent = RectangleF.Inflate(_extent, grow, grow);
        margin += edgePx;
        var f = v.Frame;
        bool turning = v.Options.Bool("rotate");
        float zoom = (float)v.Options.Number("zoom");
        var room = new SizeF(Math.Max(1, area.Width - margin * 2), Math.Max(1, area.Height - margin * 2));
        float k = (!_circle.IsEmpty ? MapBackdrop.FitScale(_reach + grow, area, margin) : turning ? MapView.FitScale(extent, room, true) : MapView.FitScale(extent, room, FixedAngle(v.Options))) * zoom;
        var middle = new PointF(extent.X + extent.Width / 2, extent.Y + extent.Height / 2);
        int me = f.PlayerCarIdx;
        double pct = me >= 0 && me < TelemetryFrame.MaxCars ? f.CarLapDistPct[me] : -1;
        var centre = middle;
        if (pct >= 0)
        {
            var car = map.At(pct);
            float follow = Math.Clamp(zoom - 1, 0, 1);
            centre = new PointF(middle.X + (car.X - middle.X) * follow, middle.Y + (car.Y - middle.Y) * follow);
        }
        float target = turning ? 0 : FixedAngle(v.Options);
        if (turning && pct >= 0) target = MapView.UpAngle(Heading(map, pct, f.Session.TrackLengthKm));
        long now = Stopwatch.GetTimestamp();
        if (!_angleSet || p.ReducedMotion) _angle = MapView.Wrap(target);
        else _angle = MapView.Ease(_angle, target, Stopwatch.GetElapsedTime(_angleAt, now).TotalSeconds, TurnSettleSeconds);
        _angleSet = true;
        _angleAt = now;
        return new MapView(new PointF(area.X + area.Width / 2, area.Y + area.Height / 2), centre, k, _angle);
    }

    internal static float FixedAngle(HudOptions o) => MapView.Wrap((float)(o.Number("mapAngle") * Math.PI / 180));

    private static PointF Heading(TrackMap map, double pct, double? trackKm)
    {
        double look = trackKm is > 0 and var km ? HeadingLookMetres / (km * 1000) : 0.005;
        var a = map.At(pct - look);
        var b = map.At(pct + look);
        double len = TrackMap.Distance(a, b);
        return len <= 0 ? map.Heading(pct) : new PointF((float)((b.X - a.X) / len), (float)((b.Y - a.Y) / len));
    }

    private void Turns(HudPainter p, TrackMap map, RectangleF area, float size)
    {
        _labels.Clear();
        var font = size == MapCornerLabels.BaseSize ? p.Tiny : p.Font(size, false);
        float h = p.LineHeight(font);
        foreach (var t in map.Turns)
        {
            var at = _view.ToScreen(t.At);
            float w = p.Measure(t.Text, font) + 4;
            var box = new RectangleF(at.X - w / 2, at.Y - h / 2, w, h);
            if (!area.Contains(box) || _zoomBox.IntersectsWith(box) || !_circle.IsEmpty && !MapBackdrop.Inside(_circle, box)) continue;
            bool overlaps = false;
            foreach (var other in _labels)
                if (other.IntersectsWith(box)) { overlaps = true; break; }
            var ink = Ink(box);
            for (int i = 0; i < _avoidCount && !overlaps; i++) overlaps = Touches(_avoid[i], ink);
            if (overlaps) continue;
            _labels.Add(box);
            p.Text(t.Text, font, p.P.Faint, box, HAlign.Center, VAlign.Center, false);
        }
    }

    internal static RectangleF Ink(RectangleF box) => RectangleF.Inflate(box, 0, -box.Height * 0.2f);

    internal static bool Touches(RectangleF round, RectangleF box)
    {
        float hw = round.Width / 2, hh = round.Height / 2;
        if (hw <= 0 || hh <= 0) return false;
        float cx = round.X + hw, cy = round.Y + hh;
        float dx = (Math.Clamp(cx, box.Left, box.Right) - cx) / hw, dy = (Math.Clamp(cy, box.Top, box.Bottom) - cy) / hh;
        return dx * dx + dy * dy < 1;
    }

    private void Avoid(float x, float y, float halfW, float halfH)
    {
        if (_avoidCount < _avoid.Length) _avoid[_avoidCount++] = new RectangleF(x - halfW, y - halfH, halfW * 2, halfH * 2);
    }

    private PointF _meDir;
    private long _meDirAt;

    private PointF ScreenHeading(HudPainter p, TrackMap map, double pct, double? trackKm)
    {
        var target = Heading(map, pct, trackKm);
        long now = Stopwatch.GetTimestamp();
        double dt = _meDirAt == 0 ? 0 : Math.Min(0.5, Stopwatch.GetElapsedTime(_meDirAt, now).TotalSeconds);
        _meDirAt = now;
        bool snap = dt <= 0 || p.ReducedMotion || _meDir.X * target.X + _meDir.Y * target.Y < -0.5f;
        _meDir = snap ? target : RadarAround.Blend(_meDir, target, 1 - Math.Exp(-dt / MarkerTurnSeconds));
        var h = _meDir;
        float cos = MathF.Cos(_view.Angle), sin = MathF.Sin(_view.Angle);
        return new PointF(cos * h.X - sin * h.Y, sin * h.X + cos * h.Y);
    }

    private void Me(HudPainter p, TrackMap map, double pct, double? trackKm, float x, float y, float r, Color color)
    {
        var dir = ScreenHeading(p, map, pct, trackKm);
        float halo = MapMarker.Outer(r, p.Density);
        MapMarks.Pulse(p, x, y, halo, p.P.AccentText, _now);
        if (p.P.Dark && !p.ReducedGlow) p.Dot(x, y, halo + 3 * p.Density, HudPalette.Alpha(p.P.Accent, 50));
        _marker.Draw(p, x, y, r, dir.X, dir.Y, color);
        float outer = MapMarker.Outer(r, p.Density), shift = outer * (MapMarker.TipReach - 1) / 2;
        Avoid(x + dir.X * shift, y + dir.Y * shift, outer + shift, outer + shift);
    }

    private readonly MapCarColors _colors = new();
    private readonly PointF[] _trail = new PointF[MapTrail.Points];
    private readonly bool[] _trailPlaced = new bool[MapTrail.Points];

    private void Trail(HudPainter p, HudView v, TrackMap map, float myDot)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (me < 0 || me >= TelemetryFrame.MaxCars || f.CarLapDistPct[me] is var pct && pct < 0) return;
        double share = MapTrail.Share(v.Options, f.Session.TrackLengthKm);
        for (int i = 0; i < MapTrail.Points; i++)
        {
            _trail[i] = _view.ToScreen(map.At(MapTrail.At(pct, share, i)));
            _trailPlaced[i] = true;
        }
        var color = MapTrail.Ink(p, v.Options);
        MapTrail.Draw(p, _trail, _trailPlaced, color, Math.Max(2 * p.Density, myDot * 0.9f), float.MaxValue);
    }

    private Color CarColor(HudPainter p, HudView v, SessionInfo s, DriverEntry driver, int car, double pct, bool onPit, bool multiclass, bool oneColor, Color others)
    {
        if (_colors.Rule(v, car, driver, pct, onPit) is { } rule) return onPit && !_colors.PitsColored ? HudPalette.Alpha(rule, 110) : rule;
        var color = oneColor ? others : _colors.Class(s, driver.ClassId) ?? (multiclass ? p.ClassColor(s, driver.ClassId) : others);
        return onPit ? HudPalette.Alpha(color, 110) : color;
    }

    private void Cars(HudPainter p, HudView v, TrackMap map, float dot, float myDot)
    {
        var f = v.Frame;
        var s = f.Session;
        float d = p.Density;
        bool multiclass = s.NumCarClasses > 1;
        bool text = v.Options.Bool("positions");
        bool carNumbers = v.Options.Value("dotText") == "number";
        bool pit = v.Options.Bool("pit");
        int me = f.PlayerCarIdx;
        bool lapColors = v.Options.Bool("lapColors") && f.SessionKind == SessionKind.Race && me >= 0 && me < TelemetryFrame.MaxCars && f.CarLapDistPct[me] >= 0;
        double myPct = lapColors ? f.CarLapDistPct[me] : 0;
        double myDist = lapColors ? FieldOrder.Distance(f, me) ?? 0 : 0;
        var others = v.Options.ColorOf("carColor") ?? p.P.MapCars ?? HudPalette.Mix(p.P.Surface, p.P.Text, 0.8);
        bool oneColor = v.Options.ColorOf("carColor") is not null;
        var myColor = v.Options.ColorOf("myColor") ?? p.P.Player;
        bool arrows = v.Options.Value("dotStyle") == ArrowDots;
        if (arrows) text = false;
        float outline = MapDotOutline.Scale(v.Options);
        var outlineColor = MapDotOutline.Ink(p, v.Options);
        int n = 0;
        for (int pass = 0; pass < 2; pass++)
            for (int car = 0; car < TelemetryFrame.MaxCars; car++)
            {
                bool mine = car == me;
                if (mine != (pass == 1)) continue;
                double pct = f.CarLapDistPct[car];
                if (pct < 0 || !s.ByCar.TryGetValue(car, out var driver) || !driver.Races || !v.ClassShown(car)) continue;
                bool onPit = f.CarOnPitRoad[car];
                if (onPit && !pit && !mine) continue;
                var at = _view.ToScreen(map.At(pct));
                float x = at.X, y = at.Y;
                var color = mine ? myColor : CarColor(p, v, s, driver, car, pct, onPit, multiclass, oneColor, others);
                float r = mine ? myDot : dot;
                int laps = lapColors && !mine ? LapDiff(f, car, pct, myPct, myDist) : 0;
                if (mine) Me(p, map, pct, s.TrackLengthKm, x, y, r, color);
                else if (arrows)
                {
                    var ring = Ring(p, v, car);
                    var status = ring ?? (laps > 0 ? p.P.Lapping : laps < 0 ? p.P.Lapped : null);
                    ArrowCar(p, x, y, r, CarHeading(map, pct), color, status ?? outlineColor, status is null ? outline : Math.Max(1, outline));
                    Avoid(x, y, r * 1.5f + d, r * 1.5f + d);
                    RivalRing(p, car, x, y, r * 1.2f);
                    if (ring is not null && _ringGap[car] is { } close) CloseTag(p, x, y, r, close);
                }
                else
                {
                    var ring = Ring(p, v, car);
                    if (ring is { } rc) p.Dot(x, y, r + 2.5f * d, rc);
                    else if (laps != 0) p.Dot(x, y, r + 2 * d, laps > 0 ? p.P.Lapping : p.P.Lapped);
                    else if (outline > 0) p.Dot(x, y, r + Math.Max(1, d) * outline, outlineColor);
                    p.Dot(x, y, r, color);
                    Avoid(x, y, r + d, r + d);
                    RivalRing(p, car, x, y, r);
                    if (ring is not null && _ringGap[car] is { } close) CloseTag(p, x, y, r, close);
                }
                _dotX[n] = x;
                _dotY[n] = y;
                _dotR[n] = r;
                _dotCar[n] = car;
                _dotColor[n] = color;
                n++;
            }
        if (!text) return;
        int last = n - 1;
        bool meLast = n > 0 && _dotCar[last] == me;
        float myR = meLast ? _dotR[last] : 0;
        if (meLast) _dotR[last] = MapMarker.Outer(myR, d);
        Covered(_dotX, _dotY, _dotR, n, _dotCovered);
        if (meLast) _dotR[last] = myR;
        for (int i = 0; i < n; i++)
        {
            int car = _dotCar[i];
            if (_dotCovered[i] || !s.ByCar.TryGetValue(car, out var driver) || Label(f, driver, car, carNumbers) is not { Length: > 0 } label) continue;
            if (!InZoom(_dotX[i], _dotY[i], _dotR[i])) DotLabels.Draw(p, label, _dotX[i], _dotY[i], _dotR[i], _dotColor[i]);
        }
    }

    private static float LabelDot(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var s = f.Session;
        bool carNumbers = v.Options.Value("dotText") == "number";
        bool pit = v.Options.Bool("pit");
        float need = 0;
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            if (car == f.PlayerCarIdx || f.CarLapDistPct[car] < 0 || !s.ByCar.TryGetValue(car, out var driver) || !driver.Races || !v.ClassShown(car)) continue;
            if (f.CarOnPitRoad[car] && !pit) continue;
            if (Label(f, driver, car, carNumbers) is { Length: > 0 } label) need = Math.Max(need, DotLabels.RadiusFor(p, label));
        }
        return need;
    }

    private void Badges(HudPainter p, HudView v, TrackMap map, float dot, float myDot)
    {
        var f = v.Frame;
        var s = f.Session;
        float d = p.Density;
        bool circle = v.Options.Value("dotStyle") == "circle";
        bool multiclass = s.NumCarClasses > 1;
        bool text = v.Options.Bool("positions");
        bool carNumbers = v.Options.Value("dotText") == "number";
        bool pit = v.Options.Bool("pit");
        int me = f.PlayerCarIdx;
        bool hasMe = me >= 0 && me < TelemetryFrame.MaxCars && f.CarLapDistPct[me] >= 0;
        double myPct = hasMe ? f.CarLapDistPct[me] : 0;
        bool lapColors = v.Options.Bool("lapColors") && f.SessionKind == SessionKind.Race && hasMe;
        double myDist = lapColors ? FieldOrder.Distance(f, me) ?? 0 : 0;
        var others = v.Options.ColorOf("carColor") ?? p.P.MapCars ?? HudPalette.Mix(p.P.Surface, p.P.Text, 0.8);
        bool oneColor = v.Options.ColorOf("carColor") is not null;
        var myColor = v.Options.ColorOf("myColor") ?? p.P.Player;
        var font = p.Font(Math.Max(8, dot * 1.15f / d), true);
        float widest = 0;
        int n = 0;
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            if (car == me) continue;
            double pct = f.CarLapDistPct[car];
            if (pct < 0 || !s.ByCar.TryGetValue(car, out var driver) || !driver.Races || !v.ClassShown(car)) continue;
            bool onPit = f.CarOnPitRoad[car];
            if (onPit && !pit) continue;
            var color = CarColor(p, v, s, driver, car, pct, onPit, multiclass, oneColor, others);
            int laps = lapColors ? LapDiff(f, car, pct, myPct, myDist) : 0;
            string? label = text ? Label(f, driver, car, carNumbers) : null;
            if (label is { Length: > 0 }) widest = Math.Max(widest, p.Measure(label, font));
            double rel = pct - myPct;
            rel -= Math.Round(rel);
            _badges[n] = new Badge { Car = car, Rel = rel, Color = color, Edge = Ring(p, v, car) ?? (laps > 0 ? p.P.Lapping : laps < 0 ? p.P.Lapped : null), Label = label };
            _orderKey[n] = FieldOrder.Distance(f, car) ?? pct;
            _order[n] = n;
            n++;
        }
        var size = BadgeSize(circle, Math.Max(dot * BadgeHeight, text && widest > 0 ? p.LineHeight(font) * 0.85f : 0), text ? widest : 0);
        float outline = MapDotOutline.Scale(v.Options), edge = 1.5f * d, plain = edge * outline;
        var outlineColor = MapDotOutline.Ink(p, v.Options);
        for (int i = 0; i < n; i++)
        {
            _badges[i].HalfW = size.Width / 2 + edge;
            _badges[i].HalfH = size.Height / 2 + edge;
        }
        string? myLabel = text && hasMe && s.ByCar.TryGetValue(me, out var myDriver) ? Label(f, myDriver, me, carNumbers) : null;
        if (myLabel is { Length: > 0 }) myDot = Math.Max(myDot, DotLabels.RadiusFor(p, myLabel));
        float myHalf = MapMarker.Outer(myDot, d);
        long now = Stopwatch.GetTimestamp();
        double dt = _badgesAt == 0 ? 0 : Math.Min(0.5, Stopwatch.GetElapsedTime(_badgesAt, now).TotalSeconds);
        _badgesAt = now;
        bool spread = text && hasMe && v.Options.Bool("spread");
        bool snap = p.ReducedMotion || dt <= 0;
        double trackPx = Math.Max(1, map.Length * _view.Scale);
        if (spread)
        {
            double maxShift = v.Options.Int("maxMove") / 100.0;
            Chain(map, n, myPct, myHalf, edge, trackPx, maxShift, 1);
            Chain(map, n, myPct, myHalf, edge, trackPx, maxShift, -1);
        }
        double most = SlidePixelsPerSecond * d * dt / trackPx;
        double ease = 1 - Math.Exp(-dt / SlideSettleSeconds);
        for (int i = 0; i < n; i++)
        {
            ref var b = ref _badges[i];
            double want = spread ? b.Shift : 0;
            double shown = snap || !_hasShown[b.Car] ? want : _shown[b.Car] + Math.Clamp((want - _shown[b.Car]) * ease, -most, most);
            _shown[b.Car] = shown;
            _hasShown[b.Car] = true;
            var at = _view.ToScreen(map.At(myPct + b.Rel + shown));
            b.X = at.X;
            b.Y = at.Y;
        }
        Array.Sort(_orderKey, _order, 0, n);
        var mineAt = hasMe ? _view.ToScreen(map.At(myPct)) : new PointF(float.NaN, float.NaN);
        for (int k = 0; k < n; k++)
        {
            ref var b = ref _badges[_order[k]];
            var box = new RectangleF(b.X - size.Width / 2, b.Y - size.Height / 2, size.Width, size.Height);
            Avoid(b.X, b.Y, b.HalfW, b.HalfH);
            float rim = b.Edge is null ? plain : Math.Max(edge, plain);
            if (circle)
            {
                if (rim > 0) p.Dot(b.X, b.Y, size.Width / 2 + rim, b.Edge ?? outlineColor);
                p.Dot(b.X, b.Y, size.Width / 2, b.Color);
            }
            else
            {
                if (rim > 0) p.Fill(RectangleF.Inflate(box, rim, rim), b.Edge ?? outlineColor, size.Height / 2 + rim);
                p.Fill(box, b.Color, size.Height / 2);
            }
            RivalRing(p, b.Car, b.X, b.Y, circle ? size.Width / 2 + edge : b.HalfH);
            if (b.Label is not { Length: > 0 } label) continue;
            float tw = p.Measure(label, font) / 2 + d, th = p.LineHeight(font) * 0.45f;
            bool covered = hasMe && TextCovered(b.X, b.Y, tw, th, mineAt.X, mineAt.Y, myHalf * 2, myHalf * 2, d);
            for (int j = k + 1; j < n && !covered; j++)
            {
                ref var o = ref _badges[_order[j]];
                covered = TextCovered(b.X, b.Y, tw, th, o.X, o.Y, size.Width, size.Height, d);
            }
            if (covered) _clearSince[b.Car] = 0;
            else if (_clearSince[b.Car] == 0) _clearSince[b.Car] = now;
            bool show = !covered && (snap || Stopwatch.GetElapsedTime(_clearSince[b.Car], now).TotalSeconds >= TextReturnSeconds);
            if (show && !InZoom(b.X, b.Y, b.HalfW)) p.Text(label, font, HudPalette.On(b.Color), box, HAlign.Center, VAlign.Center, false);
        }
        if (hasMe)
        {
            Me(p, map, myPct, s.TrackLengthKm, mineAt.X, mineAt.Y, myDot, myColor);
            if (myLabel is { Length: > 0 } && !InZoom(mineAt.X, mineAt.Y, myDot)) DotLabels.Draw(p, myLabel, mineAt.X, mineAt.Y, myDot, myColor);
        }
    }

    private const double IncidentHoldSeconds = 3, StoppedSeconds = 2, StoppedMetres = 3;
    private readonly double[] _incidentAt = new double[TelemetryFrame.MaxCars], _movedPct = new double[TelemetryFrame.MaxCars], _movedAt = new double[TelemetryFrame.MaxCars];
    private bool _watching;
    private double _closeGap;
    private bool _incidents;

    private void Watch(HudPainter p, HudView v)
    {
        _closeGap = v.Options.Number("closeGap");
        _incidents = v.Options.Bool("incidents");
        if (!_incidents || p.IsPreview)
        {
            _watching = false;
            return;
        }
        var f = v.Frame;
        double now = v.Now;
        bool racing = f.Phase == SessionPhase.Racing;
        double trackMetres = f.Session.TrackLengthKm is > 0 and var km ? km * 1000 : 0;
        if (!_watching)
        {
            Array.Fill(_incidentAt, double.NegativeInfinity);
            Array.Fill(_movedPct, -1);
            _watching = true;
        }
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            double pct = f.CarLapDistPct[car];
            if (pct < 0 || f.CarOnPitRoad[car])
            {
                _movedPct[car] = -1;
                continue;
            }
            if (Incident.Stepped(f.CarSurface[car], racing, pct, now, trackMetres, ref _movedPct[car], ref _movedAt[car])) _incidentAt[car] = now;
        }
    }

    internal static class Incident
    {
        public static bool Stepped(TrackSurface surface, bool racing, double pct, double now, double trackMetres, ref double movedPct, ref double movedAt)
        {
            if (surface == TrackSurface.OffTrack) { movedPct = pct; movedAt = now; return true; }
            if (!racing || surface != TrackSurface.OnTrack) { movedPct = pct; movedAt = now; return false; }
            double moved = movedPct < 0 ? double.PositiveInfinity : Math.Abs(FieldOrder.Wrap(pct, movedPct));
            double enough = trackMetres > 0 ? StoppedMetres / trackMetres : 0.0005;
            if (moved > enough) { movedPct = pct; movedAt = now; return false; }
            return now - movedAt >= StoppedSeconds;
        }
    }

    private readonly double?[] _ringGap = new double?[TelemetryFrame.MaxCars];

    private Color? Ring(HudPainter p, HudView v, int car)
    {
        _ringGap[car] = null;
        if (_watching && v.Now - _incidentAt[car] <= IncidentHoldSeconds) return HudPalette.FlagYellow;
        if (_closeGap <= 0 || car == v.Frame.PlayerCarIdx || v.Frame.PlayerCarIdx < 0 || v.Frame.CarOnPitRoad[car]) return null;
        if (FieldOrder.GapSeconds(v.Frame, v.Frame.PlayerCarIdx, car, v.Race.Profile) is not { } gap || Math.Abs(gap) > _closeGap) return null;
        _ringGap[car] = gap;
        return p.P.Warn;
    }

    private TrackMap? _sectorMap;
    private double[] _sectorStarts = Array.Empty<double>();
    private GraphicsPath?[] _sectorPaths = Array.Empty<GraphicsPath?>();
    private (int Laps, int Count, int Last) _bestKey = (-1, -1, -1);
    private double?[] _bestSectors = Array.Empty<double?>();

    internal enum SectorGrade { Best, Faster, Slower }

    internal static SectorGrade Grade(double time, double? best, double? previous) =>
        best is null || time <= best.Value + 0.0005 ? SectorGrade.Best : previous is { } before && time < before ? SectorGrade.Faster : SectorGrade.Slower;

    private void Sectors(HudPainter p, HudView v, TrackMap map, float widthScale, float edgePx, bool colored)
    {
        var tracker = v.Race.Laps;
        var starts = tracker.SectorStarts;
        int n = starts.Count;
        if (n < 2) return;
        float d = p.Density;
        if (colored)
        {
            SectorPaths(map, starts);
            var laps = tracker.Laps;
            BestSectors(tracker);
            var previous = laps.Count > 0 ? laps[^1].Sectors : null;
            var current = tracker.CurrentSectors;
            float width = Math.Max(3 * d / _view.Scale, map.Width * widthScale * 0.45f);
            _back.Reset();
            _back.Multiply(_toScreen);
            _back.Invert();
            p.G.MultiplyTransform(_toScreen);
            for (int i = 0; i < n; i++)
            {
                if (_sectorPaths[i] is not { } path) continue;
                Color? color = null;
                if (i < current.Count && current[i] is { } time)
                    color = MapSectorColors.Of(p, v.Options, Grade(time, i < _bestSectors.Length ? _bestSectors[i] : null, previous is not null && i < previous.Count ? previous[i] : null));
                else if (i == tracker.CurrentSector) color = MapSectorColors.Current(p, v.Options);
                if (color is { } c) p.G.DrawPath(p.Pen(HudPalette.Alpha(c, 210), width), path);
            }
            p.G.MultiplyTransform(_back);
        }
        var divider = MapSectorColors.Divider(p, v.Options);
        for (int i = 0; i < n; i++)
        {
            double pct = starts[i];
            if (pct is <= 0.0005 or >= 0.9995) continue;
            Across(p, map, pct, widthScale, edgePx, divider, Math.Max(1.5f, 2 * d));
        }
    }

    private void Across(HudPainter p, TrackMap map, double pct, float widthScale, float edgePx, Color color, float width)
    {
        float half = map.Width * widthScale / 2 + (edgePx + 3 * p.Density) / _view.Scale;
        var at = map.At(pct);
        var h = map.Heading(pct);
        var a = _view.ToScreen(new PointF(at.X - h.Y * half, at.Y + h.X * half));
        var b = _view.ToScreen(new PointF(at.X + h.Y * half, at.Y - h.X * half));
        p.Line(a.X, a.Y, b.X, b.Y, color, width);
    }

    private static bool Same(IReadOnlyList<double> a, double[] b)
    {
        if (a.Count != b.Length) return false;
        for (int i = 0; i < b.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    private void SectorPaths(TrackMap map, IReadOnlyList<double> starts)
    {
        if (ReferenceEquals(map, _sectorMap) && Same(starts, _sectorStarts)) return;
        foreach (var old in _sectorPaths) old?.Dispose();
        _sectorMap = map;
        _sectorStarts = starts.ToArray();
        int n = _sectorStarts.Length;
        _sectorPaths = new GraphicsPath?[n];
        for (int i = 0; i < n; i++)
        {
            double from = _sectorStarts[i], to = i + 1 < n ? _sectorStarts[i + 1] : 1 + _sectorStarts[0];
            if (to <= from) continue;
            int steps = Math.Max(8, (int)Math.Ceiling((to - from) * 600));
            var points = new PointF[steps + 1];
            for (int k = 0; k <= steps; k++) points[k] = map.At(from + (to - from) * k / steps);
            var path = new GraphicsPath();
            path.AddLines(points);
            _sectorPaths[i] = path;
        }
    }

    internal static SizeF BadgeSize(bool circle, float height, float textWidth)
    {
        if (circle)
        {
            float across = Math.Max(height, textWidth > 0 ? textWidth + height * 0.35f : 0);
            return new SizeF(across, across);
        }
        return new SizeF(Math.Max(height, textWidth > 0 ? textWidth + height * 0.5f : 0), height);
    }

    internal static bool TextCovered(float x, float y, float halfW, float halfH, float ox, float oy, float w, float h, float density)
    {
        float r = h / 2 + 0.5f * density, half = Math.Max(0, (w - h) / 2);
        for (int i = 0; i < TextSamples.Length; i += 2)
        {
            float px = x + TextSamples[i] * halfW, py = y + TextSamples[i + 1] * halfH;
            float cx = Math.Clamp(px, ox - half, ox + half);
            if ((px - cx) * (px - cx) + (py - oy) * (py - oy) < r * r) return true;
        }
        return false;
    }

    private static readonly float[] TextSamples = { 0, 0, -0.8f, 0, 0.8f, 0, -0.5f, -0.7f, 0.5f, -0.7f, -0.5f, 0.7f, 0.5f, 0.7f };

    private void Chain(TrackMap map, int n, double myPct, float myHalf, float gap, double trackPx, double maxShift, int sign)
    {
        int m = 0;
        for (int i = 0; i < n; i++)
        {
            double rel = _badges[i].Rel;
            if (sign > 0 ? rel < 0 : rel >= 0) continue;
            _chain[m] = i;
            _chainKey[m] = Math.Abs(rel);
            m++;
        }
        if (m == 0) return;
        Array.Sort(_chainKey, _chain, 0, m);
        double prevAbs = 0;
        float prevW = myHalf, prevH = myHalf;
        float cos = MathF.Cos(_view.Angle), sin = MathF.Sin(_view.Angle);
        for (int k = 0; k < m; k++)
        {
            ref var b = ref _badges[_chain[k]];
            double abs = Math.Abs(b.Rel);
            var t = map.Heading(myPct + sign * (prevAbs + abs) / 2);
            float ax = MathF.Abs(cos * t.X - sin * t.Y), ay = MathF.Abs(sin * t.X + cos * t.Y);
            _real[k] = abs;
            _need[k] = (ax * (prevW + b.HalfW) + ay * (prevH + b.HalfH) + gap) / trackPx;
            prevAbs = abs;
            prevW = b.HalfW;
            prevH = b.HalfH;
        }
        PlaceChain(_real, _need, m, maxShift, _placed, _blockSum, _blockCount);
        for (int k = 0; k < m; k++)
        {
            ref var b = ref _badges[_chain[k]];
            b.Shift = sign * _placed[k] - b.Rel;
        }
    }

    internal static void PlaceChain(double[] real, double[] need, int count, double maxShift, double[] placed, double[] blockSum, int[] blockCount)
    {
        int blocks = 0;
        double total = 0;
        for (int k = 0; k < count; k++)
        {
            total += need[k];
            placed[k] = total;
            blockSum[blocks] = real[k] - total;
            blockCount[blocks] = 1;
            blocks++;
            while (blocks > 1 && blockSum[blocks - 2] / blockCount[blocks - 2] > blockSum[blocks - 1] / blockCount[blocks - 1])
            {
                blockSum[blocks - 2] += blockSum[blocks - 1];
                blockCount[blocks - 2] += blockCount[blocks - 1];
                blocks--;
            }
        }
        int at = 0;
        for (int bl = 0; bl < blocks; bl++)
        {
            double mean = Math.Max(0, blockSum[bl] / blockCount[bl]);
            for (int c = 0; c < blockCount[bl]; c++, at++)
                placed[at] = Math.Clamp(mean + placed[at], real[at] - maxShift, real[at] + maxShift);
        }
    }

    internal static void Covered(float[] x, float[] y, float[] r, int count, bool[] covered)
    {
        for (int i = 0; i < count; i++)
        {
            covered[i] = false;
            for (int j = i + 1; j < count; j++)
            {
                float reach = r[i] * LabelReach + r[j];
                float dx = x[j] - x[i], dy = y[j] - y[i];
                if (dx * dx + dy * dy < reach * reach) { covered[i] = true; break; }
            }
        }
    }

    internal static string? Label(TelemetryFrame f, DriverEntry driver, int car, bool carNumbers) =>
        carNumbers ? driver.CarNumber
        : f.CarClassPosition[car] > 0 ? f.CarClassPosition[car].ToString(CultureInfo.InvariantCulture) : null;

    internal static int LapDiff(TelemetryFrame f, int car, double pct, double myPct, double myDist) =>
        FieldOrder.Distance(f, car) is { } dist ? (int)Math.Round(dist - myDist - FieldOrder.Wrap(pct, myPct)) : 0;

    private void Build(TrackMap map)
    {
        if (ReferenceEquals(map, _builtFor)) return;
        _builtFor = map;
        _extent = Extent(map);
        _reach = MapBackdrop.Reach(map, _extent, 0);
        foreach (var old in new[] { _surface, _centre, _pit, _pitLines, _pitLanes }) old?.Dispose();
        _surface = map.Surface.Count > 0 ? Path(map.Surface.Select(s => (s, true))) : null;
        _centre = Path(new[] { (map.Centerline, true) });
        var pit = PitLanes.Build(map);
        var lines = map.Pit.Where(s => !s.Filled).ToList();
        _pit = pit.Marks.Count > 0 ? Path(pit.Marks.Select(x => (x, true))) : null;
        _pitLanes = pit.Lanes.Count > 0 ? Path(pit.Lanes.Select(x => (x, false))) : null;
        _pitLaneWidth = pit.Width;
        _pitLines = lines.Count > 0 ? Path(lines.SelectMany(s => s.Figures).Select(fg => (fg.Points, fg.Closed))) : null;
        _pitWidth = lines.Count > 0 ? lines.Max(s => s.StrokeWidth) : 0;
    }

    private static GraphicsPath Path(IEnumerable<(PointF[] Points, bool Closed)> figures)
    {
        var path = new GraphicsPath(FillMode.Alternate);
        foreach (var (pts, closed) in figures)
        {
            if (pts.Length < 2) continue;
            path.StartFigure();
            path.AddLines(pts);
            if (closed) path.CloseFigure();
        }
        return path;
    }

    internal static RectangleF Extent(TrackMap map)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        void Add(PointF pt, float r = 0)
        {
            x0 = Math.Min(x0, pt.X - r); y0 = Math.Min(y0, pt.Y - r);
            x1 = Math.Max(x1, pt.X + r); y1 = Math.Max(y1, pt.Y + r);
        }
        foreach (var fig in map.Surface) foreach (var pt in fig) Add(pt);
        foreach (var pt in map.Centerline) Add(pt, map.Width / 2);
        foreach (var s in map.Pit) foreach (var fig in s.Figures) foreach (var pt in fig.Points) Add(pt, s.Filled ? 0 : s.StrokeWidth / 2);
        if (map.StartLine is { } sf) { Add(sf.A); Add(sf.B); }
        foreach (var t in map.Turns) Add(t.At);
        return x0 > x1 ? RectangleF.Empty : RectangleF.FromLTRB(x0, y0, x1, y1);
    }
}
