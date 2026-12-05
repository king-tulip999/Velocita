using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class BurnZonesWidget : HudWidget
{
    public const string Map = "map", Bar = "bar", Gears = "gears";
    public const double W = 340, H = 250;
    private const int Pieces = BurnZones.Pieces, MapSamples = 240, PerPiece = MapSamples / Pieces, MaxSectorTiles = 6;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] MapParts = { "map", "legend", "tiles" }, MapTiles = { "perlap", "target", "save", "saved" };
    private static readonly string[] BarParts = { "strip", "legend", "sectors", "tip", "lifts", "saved" }, GearParts = { "head", "list", "foot" };

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Gears,
            new HudChoice(Map, "Track map", "The track colored from little fuel to the most, with where you are"),
            new HudChoice(Bar, "Lap bar", "The lap as a colored bar with fuel per sector and a tip saying where to lift"),
            new HudChoice(Gears, "Gear economy", "Time and share of fuel in each gear, with the rpm you shift at")),
        TitleRow,
        HudOption.Bool("target", "Fuel target tag", true, "How much to save a lap, or On target, in the title row"),
        HudOption.Bool("turns", "Turn names", true),
        HudOption.Bool("share", "Thirstiest stretch share", true, "The share of a lap's fuel used on the stretch that uses the most"),
        HudOption.Bool("legend", "Color legend", true),
        HudOption.Bool("tiles", "Per lap, target and save", true),
        HudOption.Bool("sectors", "Fuel per sector", true),
        HudOption.Bool("tip", "Lift tip", true),
        HudOption.Bool("liftList", "Lift tips list", false, "Up to three straights into a braking zone, ranked by where a lift saves the most"),
        HudOption.Bool("saved", "Saved this lap", false, "Fuel used so far this lap against your usual lap to the same point"),
        HudOption.Bool("rate", "Fuel per minute", true),
        HudOption.Bool("shift", "Shift at", true, "The average rpm you upshift at in each gear"),
        HudOption.Bool("foot", "Footnote", true),
    };

    private readonly double[] _fuel = new double[Pieces];
    private double _lo, _hi, _lap;
    private bool _even;
    private readonly HudMapSource _maps = new();
    private TrackMap? _builtFor;
    private RectangleF _builtIn;
    private float _builtDensity;
    private readonly PointF[] _centre = new PointF[MapSamples + 1], _normal = new PointF[MapSamples + 1];
    private readonly PointF[][] _piece = PieceLines();
    private readonly List<RectangleF> _labels = new();
    private readonly double[] _sectorFuel = new double[MaxSectorTiles];
    private readonly int[] _gearRows = new int[BurnZones.MaxGears];

    private static PointF[][] PieceLines()
    {
        var lines = new PointF[Pieces][];
        for (int i = 0; i < Pieces; i++) lines[i] = new PointF[PerPiece + 1];
        return lines;
    }

    public override void Draw(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Fuel burn zones")) return;
        Load(v);
        switch (v.Options.Choice("style"))
        {
            case Map: DrawMap(p, v); break;
            case Bar: DrawBar(p, v); break;
            default: DrawGears(p, v); break;
        }
    }

    private void Load(HudView v)
    {
        var burn = v.Race.Burn;
        _lap = burn.LapFuel;
        if (v.Frame.Simulated && burn.CleanLaps > 0 && BurnZones.Even(burn.Fuel))
        {
            double weight = 0;
            for (int i = 0; i < Pieces; i++) weight += 0.3 + burn.Throttle[i] * burn.Throttle[i];
            for (int i = 0; i < Pieces; i++) _fuel[i] = _lap * (0.3 + burn.Throttle[i] * burn.Throttle[i]) / weight;
        }
        else for (int i = 0; i < Pieces; i++) _fuel[i] = burn.Fuel[i];
        _lo = double.PositiveInfinity;
        _hi = double.NegativeInfinity;
        for (int i = 0; i < Pieces; i++)
        {
            _lo = Math.Min(_lo, _fuel[i]);
            _hi = Math.Max(_hi, _fuel[i]);
        }
        _even = BurnZones.Even(_fuel);
    }

    private double Heat(int piece) => _even ? 0.5 : (_fuel[piece] - _lo) / (_hi - _lo);

    private static Color Ramp(HudPainter p, double t)
    {
        const double knee = 0.62;
        t = Math.Clamp(t, 0, 1);
        if (t < knee) return HudPalette.Mix(HudPalette.Mix(p.P.Surface, p.P.Warn, 0.3), p.P.Warn, t / knee);
        return HudPalette.Mix(p.P.Warn, p.P.Danger, (t - knee) / (1 - knee));
    }

    private static string LapsText(HudView v) => v.Race.Burn.CleanLaps > 0 ? RaceFormat.Count(v.Race.Burn.CleanLaps, "clean lap") : "Learning";

    private static void Learning(HudPainter p, RectangleF r) =>
        p.Text("Shows after your first clean lap", p.Small, p.P.Faint, r, HAlign.Center, VAlign.Center);

    private static FuelSaveTarget? Target(HudView v)
    {
        double? least = null;
        var laps = v.Race.FuelData.Laps;
        for (int i = 0; i < laps.Count; i++)
            if (laps[i] is var l && l.IsEligible && l.FuelUsedLiters > 0 && (least is null || l.FuelUsedLiters < least)) least = l.FuelUsedLiters;
        return FuelSave.Target(v.Race.Fuel, v.Frame.Fuel ?? 0, v.Race.Tank, least);
    }

    private static string FuelText(double litres, HudView v) => RaceFormat.Fuel(litres, v.FuelUnits);

    private static string TargetText(HudView v, FuelSaveTarget? t, string fallback) =>
        t is { Spare: false } s ? PooledText.Concat("Need ", PooledText.Concat(RaceFormat.Signed(-RaceFormat.FuelValue(s.Save, v.FuelUnits), "0.00", Inv), PooledText.Concat(" ", PooledText.Concat(RaceFormat.FuelUnit(v.FuelUnits), "/lap"))))
        : t is { Spare: true } ? "On target" : fallback;

    private static Color TargetColor(HudPainter p, FuelSaveTarget? t) => t is null ? p.P.Muted : t.Value.Spare ? p.P.GoodText : p.P.WarnText;

    private static RectangleF TargetHeader(HudPainter p, HudView v, string title, FuelSaveTarget? t, string fallback, float body)
    {
        var area = p.Header(title, null, null, body);
        if (v.Options.Bool("target")) HudBits.HeaderTag(p, TargetText(v, t, fallback), TargetColor(p, t), t is not null);
        return area;
    }

    private static void Stat(HudPainter p, RectangleF r, string label, string value, Color color) => HudBits.Stat(p, r, label, value, color, p.Font(17f, true));

    private static float StatHeight(HudPainter p) => HudBits.StatHeight(p, p.Font(17f, true));

    private void DrawMap(HudPainter p, HudView v)
    {
        float d = p.Density;
        bool legendOn = v.Options.Bool("legend"), tilesOn = v.Options.Bool("tiles");
        float mapH = 160 * d, legendH = legendOn ? 18 * d : 0, tileH = tilesOn ? StatHeight(p) : 0, gap = tilesOn ? 6 * d : 0;
        float body = mapH + legendH + gap + tileH;
        float fourW = SavedTileWidth(p) * 4 + 18 * d;
        p.NeedWidth(tilesOn && v.Options.Bool("saved") ? Math.Max(220 * d, fourW + 32 * d) : 220 * d);
        p.NeedBelow(p.HeaderBody(), body);
        var area = p.Header("Fuel burn", LapsText(v), p.P.Muted, body);
        bool tiles = (legendOn || tilesOn) && area.Height >= 80 * d + legendH + gap + tileH;
        Span<RectangleF> boxes = stackalloc RectangleF[3];
        p.Arrange(v, "burn.map", area, false, 0, MapParts, stackalloc float[] { 0, tiles && legendOn ? legendH : -1, tiles && tilesOn ? gap + tileH : -1 }, boxes);
        var room = boxes[0];
        bool learned = v.Race.Burn.CleanLaps > 0;
        var map = _maps.Get(p, v.Frame);
        if (!learned) Learning(p, room);
        else if (map is null) Strip(p, v, new RectangleF(room.X, room.Y + room.Height / 2 - 14 * d, room.Width, 18 * d), v.Options.Bool("turns"));
        else HeatMap(p, v, map, room);
        if (!tiles) return;
        if (legendOn) Legend(p, boxes[1]);
        if (!tilesOn) return;
        var row = boxes[2];
        float y = row.Y <= area.Y ? row.Y : row.Bottom - tileH;
        bool savedOn = v.Options.Bool("saved") && row.Width >= fourW - 1;
        Span<RectangleF> cells = stackalloc RectangleF[4];
        p.Arrange(v, "burn.map.tiles", new RectangleF(row.X, y, row.Width, tileH), true, gap, MapTiles, stackalloc float[] { 0, 0, 0, savedOn ? 0 : -1 }, cells);
        if (savedOn) SavedTile(p, v, cells[3]);
        var t = Target(v);
        double? perLap = learned ? _lap : v.Race.Fuel?.PerLap;
        Stat(p, cells[0], "Per lap", perLap is { } pl ? FuelText(pl, v) : RaceFormat.Missing, p.P.Heading);
        Stat(p, cells[1], "Target", t is { } a ? FuelText(a.Target, v) : RaceFormat.Missing, t is { } b ? b.Spare || b.Proven ? p.P.GoodText : p.P.WarnText : p.P.Faint);
        string saveLabel = t is { Spare: true } ? "Spare a lap" : "Save a lap";
        Stat(p, cells[2], saveLabel, t is { } c ? FuelText(Math.Abs(c.Save), v) : RaceFormat.Missing, t is { } e ? e.Spare ? p.P.GoodText : p.P.WarnText : p.P.Faint);
    }

    private const string Less = "Uses less", More = "Uses more";

    private void Legend(HudPainter p, RectangleF r)
    {
        float d = p.Density;
        float lw = p.Measure(Less, p.Small) + 4 * d, mw = p.Measure(More, p.Small) + 4 * d;
        p.Text(Less, p.Small, p.P.Muted, new RectangleF(r.X, r.Y, lw, r.Height), HAlign.Left, VAlign.Center, false);
        p.Text(More, p.Small, p.P.Muted, new RectangleF(r.Right - mw, r.Y, mw, r.Height), HAlign.Right, VAlign.Center, false);
        var bar = RectangleF.FromLTRB(r.X + lw + 4 * d, r.Y + r.Height / 2 - 2.5f * d, r.Right - mw - 4 * d, r.Y + r.Height / 2 + 2.5f * d);
        if (bar.Width <= 0) return;
        float half = MathF.Floor(bar.Width * 0.62f);
        p.Gradient(new RectangleF(bar.X, bar.Y, half, bar.Height), Ramp(p, 0), Ramp(p, 0.62));
        p.Gradient(new RectangleF(bar.X + half, bar.Y, bar.Width - half, bar.Height), Ramp(p, 0.62), Ramp(p, 1));
    }

    private void BuildMap(HudPainter p, TrackMap map, RectangleF room)
    {
        if (ReferenceEquals(map, _builtFor) && room == _builtIn && p.Density == _builtDensity) return;
        _builtFor = map;
        _builtIn = room;
        _builtDensity = p.Density;
        float margin = 20 * p.Density;
        var extent = map.Bounds;
        float scale = MapView.FitScale(extent, new SizeF(Math.Max(10, room.Width - margin * 2), Math.Max(10, room.Height - margin * 2)), false);
        var view = new MapView(new PointF(room.X + room.Width / 2, room.Y + room.Height / 2), new PointF(extent.X + extent.Width / 2, extent.Y + extent.Height / 2), scale, 0);
        for (int i = 0; i <= MapSamples; i++) _centre[i] = view.ToScreen(map.At(i / (double)MapSamples));
        double area = 0;
        for (int i = 0; i < MapSamples; i++) area += _centre[i].X * _centre[i + 1].Y - _centre[i + 1].X * _centre[i].Y;
        float outside = area > 0 ? -1 : 1;
        for (int i = 0; i <= MapSamples; i++)
        {
            var a = i == 0 ? _centre[MapSamples - 1] : _centre[i - 1];
            var b = i == MapSamples ? _centre[1] : _centre[i + 1];
            float dx = b.X - a.X, dy = b.Y - a.Y, len = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
            _normal[i] = new PointF(-dy / len * outside, dx / len * outside);
        }
        for (int piece = 0; piece < Pieces; piece++)
            for (int j = 0; j <= PerPiece; j++) _piece[piece][j] = _centre[piece * PerPiece + j];
    }

    private PointF MapPoint(double pct, out PointF normal)
    {
        double x = (pct - Math.Floor(pct)) * MapSamples;
        int i = Math.Clamp((int)x, 0, MapSamples - 1);
        float u = (float)(x - i);
        normal = _normal[i];
        return new PointF(_centre[i].X + (_centre[i + 1].X - _centre[i].X) * u, _centre[i].Y + (_centre[i + 1].Y - _centre[i].Y) * u);
    }

    private void HeatMap(HudPainter p, HudView v, TrackMap map, RectangleF room)
    {
        float d = p.Density;
        BuildMap(p, map, room);
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawLines(p.Pen(p.P.MapEdge ?? HudPalette.Mix(p.P.Surface, p.P.Bg, 0.6), 13 * d), _centre);
        if (p.P.Dark && !p.ReducedGlow)
            for (int i = 0; i < Pieces; i++)
                if (Heat(i) > 0.7) g.DrawLines(p.Pen(HudPalette.Alpha(Ramp(p, Heat(i)), 70), 15 * d), _piece[i]);
        for (int i = 0; i < Pieces; i++) g.DrawLines(p.Pen(Ramp(p, Heat(i)), 8 * d), _piece[i]);
        var start = MapPoint(0, out var sn);
        p.Line(start.X - sn.X * 9 * d, start.Y - sn.Y * 9 * d, start.X + sn.X * 9 * d, start.Y + sn.Y * 9 * d, p.P.Heading, 2.5f * d);
        _labels.Clear();
        if (v.Options.Bool("share") && BurnZones.Hottest(_fuel) is var (first, len, fuel) && _lap > 0)
        {
            var at = MapPoint((first + len / 2.0) / Pieces, out var nrm);
            string share = PooledText.Number("", fuel / _lap * 100, "0", Inv, "%");
            var font = p.Font(13f, true);
            float tw = p.Measure(share, font) + 2, th = p.LineHeight(font), reach = 20 * d;
            var label = new RectangleF(at.X - nrm.X * reach - tw / 2, at.Y - nrm.Y * reach - th / 2, tw, th);
            label.X = Math.Clamp(label.X, room.X, room.Right - tw);
            label.Y = Math.Clamp(label.Y, room.Y, room.Bottom - th);
            _labels.Add(label);
            p.Text(share, font, p.P.DangerText, label, HAlign.Center, VAlign.Center, false);
        }
        var turns = v.Race.Turns.All;
        int named = room.Height >= 110 * d && v.Options.Bool("turns") ? turns.Count : 0;
        for (int i = 0; i < named; i++)
        {
            var (pct, name) = turns[i];
            var at = MapPoint(pct, out var nrm);
            float tw = p.Measure(name, p.Tiny) + 2, th = p.LineHeight(p.Tiny), reach = 15 * d;
            var label = new RectangleF(at.X + nrm.X * reach - tw / 2, at.Y + nrm.Y * reach - th / 2, tw, th);
            label.X = Math.Clamp(label.X, room.X, room.Right - tw);
            label.Y = Math.Clamp(label.Y, room.Y, room.Bottom - th);
            bool clash = false;
            foreach (var l in _labels) if (l.IntersectsWith(label)) { clash = true; break; }
            if (clash) continue;
            _labels.Add(label);
            p.Text(name, p.Tiny, p.P.Faint, label, HAlign.Center, VAlign.Center, false);
        }
        int me = v.Frame.PlayerCarIdx;
        if ((uint)me < Telemetry.TelemetryFrame.MaxCars && v.Frame.CarLapDistPct[me] >= 0)
        {
            var at = MapPoint(v.Frame.CarLapDistPct[me], out _);
            if (p.P.Dark && !p.ReducedGlow) p.Dot(at.X, at.Y, 10 * d, HudPalette.Alpha(p.P.Accent, 70));
            p.Dot(at.X, at.Y, 7 * d, p.P.Heading);
            p.Dot(at.X, at.Y, 5 * d, p.P.Accent);
        }
        g.SmoothingMode = old;
    }

    private const double SweepPeriod = 4;

    private void Strip(HudPainter p, HudView v, RectangleF r, bool turns)
    {
        float d = p.Density, gap = Math.Max(1, d);
        float w = (r.Width - gap * (Pieces - 1)) / Pieces;
        bool sweep = p.IsPreview && v.Frame.Simulated && !p.ReducedMotion;
        double band = sweep ? v.Now % SweepPeriod / SweepPeriod * 1.4 - 0.2 : 0;
        for (int i = 0; i < Pieces; i++)
        {
            var c = Ramp(p, Heat(i));
            if (sweep)
            {
                double near = 1 - Math.Abs((i + 0.5) / Pieces - band) / 0.12;
                if (near > 0) c = HudPalette.Mix(c, p.P.Heading, 0.35 * near);
            }
            p.Fill(new RectangleF(r.X + i * (w + gap), r.Y, w, r.Height), c, p.CornerRadius(2));
        }
        float me = v.Frame.LapDistPct is { } pct ? r.X + (float)(pct - Math.Floor(pct)) * r.Width : float.NaN;
        if (float.IsFinite(me))
        {
            var mark = new RectangleF(me - 1.5f * d, r.Y - 4 * d, 3 * d, r.Height + 8 * d);
            p.Glow(mark, p.P.Heading, 1.5f * d);
            p.Fill(mark, p.P.Heading, 1.5f * d);
        }
        if (!turns) return;
        float th = p.LineHeight(p.Tiny), right = float.NegativeInfinity;
        var all = v.Race.Turns.All;
        for (int i = 0; i < all.Count; i++)
        {
            var (at, name) = all[i];
            float tw = p.Measure(name, p.Tiny) + 2;
            float x = Math.Clamp(r.X + (float)at * r.Width - tw / 2, r.X, r.Right - tw);
            if (x < right + 4 * d) continue;
            right = x + tw;
            p.Text(name, p.Tiny, p.P.Faint, new RectangleF(x, r.Bottom + 3 * d, tw, th), HAlign.Center, VAlign.Top, false);
        }
    }

    private void DrawBar(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 8 * d;
        var o = v.Options;
        bool turnsOn = o.Bool("turns"), legendOn = o.Bool("legend"), sectorsOn = o.Bool("sectors"), tipOn = o.Bool("tip");
        float barH = 30 * d, turnsH = turnsOn ? p.LineHeight(p.Tiny) + 4 * d : 4 * d, legendH = legendOn ? 18 * d : 0, tileH = StatHeight(p);
        float footH = p.LineHeight(p.Bold) + p.LineHeight(p.Small) + 14 * d;
        float stripH = 6 * d + barH + turnsH;
        float sectorsH = sectorsOn ? gap + tileH : 0, tipH = tipOn ? gap + footH : 0;
        float liftsH = o.Bool("liftList") ? gap + LiftsHeight(p) : 0, savedH = o.Bool("saved") ? gap + SavedHeight(p) : 0;
        float body = stripH + legendH + sectorsH + tipH + liftsH + savedH;
        p.NeedWidth(260 * d);
        p.NeedBelow(p.HeaderBody(), body);
        var t = Target(v);
        bool learned = v.Race.Burn.CleanLaps > 0;
        var area = TargetHeader(p, v, "Fuel by stretch", t, LapsText(v), body);
        if (!learned)
        {
            Learning(p, new RectangleF(area.X, area.Y + 4 * d, area.Width, body - 4 * d));
            return;
        }
        bool legend = legendOn && area.Height >= stripH + legendH + sectorsH + tipH + liftsH + savedH - 1;
        Span<RectangleF> boxes = stackalloc RectangleF[6];
        p.Arrange(v, "burn.bar", area, false, 0, BarParts, stackalloc float[] { stripH, legend ? legendH : -1, sectorsOn ? sectorsH : -1, tipOn ? tipH : -1, liftsH > 0 ? liftsH : -1, savedH > 0 ? savedH : -1 }, boxes);
        Strip(p, v, new RectangleF(area.X, boxes[0].Y + 6 * d, area.Width, barH), turnsOn);
        if (legend) Legend(p, boxes[1]);
        if (sectorsOn && boxes[2].Height > 0) Sectors(p, v, new RectangleF(area.X, boxes[2].Y + gap / 2, area.Width, tileH));
        if (tipOn && boxes[3].Height > 0) Tip(p, v, t, new RectangleF(area.X, boxes[3].Y + gap / 2, area.Width, footH));
        if (liftsH > 0 && boxes[4].Height > 0) Lifts(p, v, new RectangleF(area.X, boxes[4].Y + gap / 2, area.Width, liftsH - gap));
        if (savedH > 0 && boxes[5].Height > 0) SavedRow(p, v, new RectangleF(area.X, boxes[5].Y + gap / 2, area.Width, savedH - gap));
    }

    private void Sectors(HudPainter p, HudView v, RectangleF r)
    {
        float d = p.Density, gap = 6 * d;
        var sectors = v.Frame.Session.Sectors;
        int n = sectors.Count is > 0 and <= MaxSectorTiles ? sectors.Count : 3;
        float tw = (r.Width - gap * (n - 1)) / n;
        if (tw < 52 * d) return;
        int hot = 0, cool = 0;
        for (int i = 0; i < n; i++)
        {
            double from = sectors.Count == n ? sectors[i].StartPct : i / (double)n;
            double to = i + 1 < n ? sectors.Count == n ? sectors[i + 1].StartPct : (i + 1) / (double)n : 1;
            _sectorFuel[i] = BurnZones.Between(_fuel, from, to);
            if (_sectorFuel[i] > _sectorFuel[hot]) hot = i;
            if (_sectorFuel[i] < _sectorFuel[cool]) cool = i;
        }
        for (int i = 0; i < n; i++)
        {
            var box = new RectangleF(r.X + i * (tw + gap), r.Y, tw, r.Height);
            bool tone = n >= 2 && !_even;
            Stat(p, box, PooledText.Number("Sector ", i + 1), FuelText(_sectorFuel[i], v), tone && i == hot ? p.P.WarnText : p.P.Heading);
            if (!tone) continue;
            var mark = i == hot ? p.P.Danger : i == cool ? p.P.Good : p.P.Warn;
            p.Fill(new RectangleF(box.X + 6 * d, box.Bottom - 3 * d, box.Width - 12 * d, 2 * d), mark, d);
        }
    }

    private static void TipBox(HudPainter p, RectangleF r, string head, string under, Color color)
    {
        float d = p.Density;
        p.Tile(r);
        p.Fill(new RectangleF(r.X, r.Y, 3 * d, r.Height), color, p.CornerRadius(2));
        float bh = p.LineHeight(p.Bold), sh = p.LineHeight(p.Small), top = r.Y + (r.Height - bh - sh) / 2;
        var text = new RectangleF(r.X + 12 * d, top, r.Width - 20 * d, bh);
        p.Text(head, p.Bold, color == p.P.Good ? p.P.GoodText : color == p.P.Warn ? p.P.WarnText : p.P.Heading, text, HAlign.Left, VAlign.Center);
        if (under.Length > 0) p.Text(under, p.Small, p.P.Muted, new RectangleF(text.X, top + bh, text.Width, sh), HAlign.Left, VAlign.Center);
    }

    private void Tip(HudPainter p, HudView v, FuelSaveTarget? target, RectangleF r)
    {
        if (target is not { } t)
        {
            TipBox(p, r, "No tip yet", "A lift tip shows when the fuel plan comes up short", p.P.Muted);
            return;
        }
        if (t.Spare || t.Save <= 0)
        {
            TipBox(p, r, "No lift needed", "The fuel plan reaches the flag at your pace", p.P.Good);
            return;
        }
        var burn = v.Race.Burn;
        if (BurnZones.Lift(_fuel, burn.Throttle, burn.Brake, t.Save) is not { } tip)
        {
            TipBox(p, r, "No place to lift found", "No full-throttle straight into a braking zone", p.P.Warn);
            return;
        }
        string turn = v.Race.Turns.Where((tip.BrakePiece + 0.5) / Pieces);
        string distance = v.Frame.Session.TrackLengthKm is { } km
            ? RaceFormat.Distance(Math.Round(tip.LiftPct * km * 1000 / 10) * 10, v.Units)
            : PooledText.Number("", tip.LiftPct * 100, "0", Inv, "% of the lap");
        string head = tip.Enough ? PooledText.Concat("Lift ", PooledText.Concat(distance, PooledText.Concat(" earlier into ", turn)))
            : PooledText.Concat("Coast the whole straight into ", turn);
        string saves = PooledText.Concat(RaceFormat.About(RaceFormat.Fuel(tip.Saves, v.FuelUnits)), PooledText.Concat(" a lap of ", PooledText.Concat(RaceFormat.Fuel(t.Save, v.FuelUnits), " needed")));
        TipBox(p, r, head, saves, p.P.Warn);
    }

    private static readonly string[] GearHeads = { "Gear", "Time", "Share of fuel", "Fuel", "Shift at" };
    private const string FootLeft = "Highlighted row = the gear you're in now", FootRight = "Shift at = average upshift rpm";

    private void DrawGears(HudPainter p, HudView v)
    {
        float d = p.Density;
        var burn = v.Race.Burn;
        int gears = Math.Clamp(Math.Max(burn.TopGear, v.Frame.Session.ForwardGears ?? 0), 1, BurnZones.MaxGears);
        float headH = p.LineHeight(p.Label) + 6 * d, rowH = p.LineHeight(p.Bold) + 7 * d, footH = p.LineHeight(p.Small) + 8 * d;
        float body = headH + rowH * gears + 2 * d;
        p.NeedWidth(250 * d);
        p.NeedBelow(p.HeaderBody(), body);
        bool foot = v.Options.Bool("foot") && burn.GearTimeTotal > 0 && p.HeaderBody().Height >= body + footH;
        if (foot) body += footH;
        var t = burn.GearTimeTotal > 0 ? Target(v) : null;
        var area = TargetHeader(p, v, "Gear economy", t, "This session", body);
        if (burn.GearTimeTotal <= 0)
        {
            p.Text("Shows once you're driving", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
            return;
        }
        float gearW = 44 * d, timeW = 44 * d, rateW = 52 * d, shareW = 46 * d, shiftW = 58 * d, gap = 8 * d;
        bool rateOn = v.Options.Bool("rate");
        float rateRoom = rateOn ? rateW + gap : 0;
        bool shift = v.Options.Bool("shift") && area.Width - gearW - timeW - rateRoom - shareW - shiftW - gap * 4 >= 70 * d;
        bool rateCol = rateOn && area.Width - gearW - timeW - rateW - shareW - gap * 4 >= 60 * d;
        float right = area.Right;
        float shiftX = right - (shift ? shiftW : 0);
        float shareX = shiftX - (shift ? gap : 0) - shareW;
        float rateX = shareX - gap - (rateCol ? rateW : 0);
        float barX = area.X + gearW + timeW + gap, barRight = rateX - gap;
        Span<RectangleF> boxes = stackalloc RectangleF[3];
        p.Arrange(v, "burn.gears", area, false, 2 * d, GearParts, stackalloc float[] { headH, 0, foot ? footH : -1 }, boxes);
        float y = boxes[0].Y;
        var head = new RectangleF(area.X, y, area.Width, headH);
        string rateHead = PooledText.Concat(RaceFormat.FuelUnit(v.FuelUnits), "/MIN");
        p.Text(p.LabelText(GearHeads[0]), p.Label, p.LabelColor, new RectangleF(area.X + 8 * d, y, gearW, headH), HAlign.Left, VAlign.Center, false);
        p.Text(p.LabelText(GearHeads[1]), p.Label, p.LabelColor, new RectangleF(area.X + gearW, y, timeW, headH), HAlign.Right, VAlign.Center, false);
        p.Text(p.LabelText(GearHeads[2]), p.Label, p.LabelColor, new RectangleF(barX, y, Math.Max(0, barRight - barX), headH), HAlign.Left, VAlign.Center);
        if (rateCol) p.Text(rateHead, p.Label, p.LabelColor, new RectangleF(rateX, y, rateW, headH), HAlign.Right, VAlign.Center, false);
        p.Text(p.LabelText(GearHeads[3]), p.Label, p.LabelColor, new RectangleF(shareX, y, shareW, headH), HAlign.Right, VAlign.Center, false);
        if (shift) p.Text(p.LabelText(GearHeads[4]), p.Label, p.LabelColor, new RectangleF(shiftX, y, shiftW, headH), HAlign.Right, VAlign.Center, false);
        p.Line(head.X, MathF.Round(head.Bottom) - 0.5f, head.Right, MathF.Round(head.Bottom) - 0.5f, p.P.Line, 1);
        var listBox = boxes[1];
        y = listBox.Y;
        int fit = Math.Clamp((int)((listBox.Height + 1) / rowH), 0, gears);
        int shown = Rows(burn, gears, fit);
        for (int k = 0; k < shown; k++)
        {
            int g = _gearRows[k];
            var row = new RectangleF(area.X, y, area.Width, rowH);
            bool now = burn.Gear == g;
            double time = burn.GearTime(g), fuel = burn.GearFuel(g);
            double timeShare = time / burn.GearTimeTotal;
            bool used = timeShare >= 0.005;
            if (now)
            {
                p.YouRow(new RectangleF(row.X - 8 * d, row.Y, row.Width + 16 * d, row.Height));
                p.Fill(new RectangleF(row.X - 8 * d, row.Y, 3 * d, row.Height), p.P.Player);
            }
            else if (k > 0) p.Line(row.X - 8 * d, MathF.Round(row.Y) + 0.5f, row.Right + 8 * d, MathF.Round(row.Y) + 0.5f, p.P.Line, 1);
            var dim = used ? p.P.Muted : p.P.Faint;
            p.Text(RaceFormat.Gear(g), p.Bold, now ? p.P.PlayerText : used ? p.P.Heading : p.P.Faint, new RectangleF(row.X + 8 * d, row.Y, gearW - 8 * d, rowH), HAlign.Left, VAlign.Center, false);
            p.Text(time > 0 ? Percent(timeShare) : RaceFormat.Missing, p.Body, now ? p.P.Text : dim, new RectangleF(row.X + gearW, row.Y, timeW, rowH), HAlign.Right, VAlign.Center, false);
            double share = burn.GearFuelTotal > 0 && used ? fuel / burn.GearFuelTotal : 0;
            var track = RectangleF.FromLTRB(barX, row.Y + rowH / 2 - 3 * d, barRight, row.Y + rowH / 2 + 3 * d);
            if (track.Width > 8 * d) p.Bar(track, share, p.P.Warn, HudPalette.Alpha(p.P.LineStrong, 70));
            if (rateCol)
            {
                double rate = time > 0 ? fuel / time : 0;
                string rateText = used ? PooledText.Number("", RaceFormat.FuelValue(rate * 60, v.FuelUnits), "0.00", Inv) : RaceFormat.Missing;
                p.Text(rateText, p.Body, now ? p.P.Heading : used ? p.P.Text : p.P.Faint, new RectangleF(rateX, row.Y, rateW, rowH), HAlign.Right, VAlign.Center, false);
            }
            p.Text(used && burn.GearFuelTotal > 0 ? Percent(share) : RaceFormat.Missing, p.Bold, now ? p.P.PlayerText : used ? p.P.Heading : p.P.Faint, new RectangleF(shareX, row.Y, shareW, rowH), HAlign.Right, VAlign.Center, false);
            if (shift)
            {
                string rpm = burn.UpshiftRpm(g) is { } r ? PooledText.Number("", r, "#,0", Inv) : RaceFormat.Missing;
                p.Text(rpm, p.Body, now ? p.P.Text : dim, new RectangleF(shiftX, row.Y, shiftW, rowH), HAlign.Right, VAlign.Center, false);
            }
            y += rowH;
        }
        if (!foot) return;
        var fb = boxes[2];
        float rw = shift ? p.Measure(FootRight, p.Small) + 2 : 0;
        p.Text(FootLeft, p.Small, p.P.Faint, new RectangleF(fb.X, fb.Y, Math.Max(0, fb.Width - rw - 10 * d), fb.Height), HAlign.Left, VAlign.Center);
        if (shift && p.Measure(FootLeft, p.Small) + rw + 10 * d <= fb.Width) p.Text(FootRight, p.Small, p.P.Faint, new RectangleF(fb.Right - rw, fb.Y, rw, fb.Height), HAlign.Right, VAlign.Center, false);
    }

    private static string Percent(double share) => share > 0 && share < 0.005 ? "<1%" : PooledText.Number("", share * 100, "0", Inv, "%");

    private int Rows(BurnZones burn, int gears, int fit)
    {
        int n = 0;
        for (int g = 1; g <= gears; g++) _gearRows[n++] = g;
        while (n > fit)
        {
            int drop = 0;
            for (int k = 1; k < n; k++) if (burn.GearTime(_gearRows[k]) < burn.GearTime(_gearRows[drop])) drop = k;
            for (int k = drop; k < n - 1; k++) _gearRows[k] = _gearRows[k + 1];
            n--;
        }
        return n;
    }
}
