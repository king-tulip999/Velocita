using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class MapWidget
{
    public const string FlatTrack = "flat", NeonTrack = "neon", ArrowDots = "arrow";
    private const int HeatLevels = 20, HeatSegments = 600, ZoomSteps = 60;
    private const double ZoomReachMetres = 130, ZoomApproachMetres = 60;

    private readonly BestLapSpeed _speeds = new();
    private float[]? _heat;
    private int _heatVersion;
    private (TrackMap? Map, float[]? Heat) _heatFor;
    private GraphicsPath?[] _heatPaths = new GraphicsPath?[HeatLevels];
    private readonly Pen?[] _heatPens = new Pen?[HeatLevels];
    private (float Width, int Slow, int Fast) _heatPenKey;
    private readonly PointF[] _arrow = new PointF[4];
    private readonly PointF[] _zoom = new PointF[ZoomSteps + 1];
    private readonly MapMarker _zoomMarker = new();

    internal static Color HeatColor(HudPalette p, float share)
    {
        share = Math.Clamp(share, 0, 1);
        if (share < 1 / 3f) return HudPalette.Mix(p.Lapped, p.Good, share * 3);
        if (share < 2 / 3f) return HudPalette.Mix(p.Good, p.Warn, (share - 1 / 3f) * 3);
        return HudPalette.Mix(p.Warn, p.Danger, (share - 2 / 3f) * 3);
    }

    internal static int HeatLevel(float share) => Math.Clamp((int)(share * HeatLevels), 0, HeatLevels - 1);

    private void UpdateHeat(HudPainter p, HudView v, TrackMap map)
    {
        _heat = v.Options.Bool("speedHeat") ? _speeds.Get(p, v.Frame, map) : null;
        if (_heat is null || ReferenceEquals(_heatFor.Map, map) && ReferenceEquals(_heatFor.Heat, _heat)) return;
        _heatFor = (map, _heat);
        _heatVersion++;
        foreach (var old in _heatPaths) old?.Dispose();
        _heatPaths = new GraphicsPath?[HeatLevels];
        int run = -1, from = 0;
        var points = new PointF[HeatSegments + 1];
        for (int i = 0; i <= HeatSegments; i++) points[i] = map.At((double)i / HeatSegments);
        for (int i = 0; i <= HeatSegments; i++)
        {
            int level = i < HeatSegments ? HeatLevel(SpeedProfile.At(_heat, (i + 0.5) / HeatSegments)) : -2;
            if (level == run) continue;
            if (run >= 0)
            {
                var path = _heatPaths[run] ??= new GraphicsPath();
                path.StartFigure();
                path.AddLines(points[from..(i + 1)]);
            }
            run = level;
            from = i;
        }
    }

    private void HeatPens(HudPainter p, float width)
    {
        var key = (width, p.P.Lapped.ToArgb(), p.P.Danger.ToArgb() ^ p.P.Good.ToArgb() ^ p.P.Warn.ToArgb());
        if (_heatPens[0] is not null && key == _heatPenKey) return;
        _heatPenKey = key;
        for (int i = 0; i < HeatLevels; i++)
        {
            _heatPens[i]?.Dispose();
            _heatPens[i] = new Pen(HeatColor(p.P, (i + 0.5f) / HeatLevels), width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }
    }

    private void DrawHeat(Graphics g, HudPainter p, TrackMap map, TrackLook look)
    {
        if (look.Heat == 0 || _heat is null) return;
        float width = Math.Max(2.5f * p.Density / _view.Scale, map.Width * look.Width * (look.Neon ? 0.5f : 0.6f));
        HeatPens(p, width);
        for (int i = 0; i < HeatLevels; i++)
            if (_heatPaths[i] is { } path && _heatPens[i] is { } pen) g.DrawPath(pen, path);
    }

    private void DrawNeon(Graphics g, HudPainter p, TrackMap map, TrackLook look)
    {
        if (_centre is null) return;
        float k = _view.Scale, w = Math.Max(3 * p.Density / k, map.Width * look.Width);
        var c = look.Track;
        bool glow = !p.ReducedGlow && !p.Terminal;
        if (glow)
        {
            g.DrawPath(p.Pen(HudPalette.Alpha(c, p.P.Dark ? 18 : 26), w * 3.4f), _centre);
            g.DrawPath(p.Pen(HudPalette.Alpha(c, p.P.Dark ? 34 : 44), w * 2.3f), _centre);
            g.DrawPath(p.Pen(HudPalette.Alpha(c, p.P.Dark ? 80 : 96), w * 1.55f), _centre);
        }
        g.DrawPath(p.Pen(c, w), _centre);
        if (look.Heat == 0) g.DrawPath(p.Pen(HudPalette.Mix(c, p.P.Heading, 0.7), Math.Max(1.2f * p.Density / k, w * 0.3f)), _centre);
    }

    private PointF CarHeading(TrackMap map, double pct)
    {
        var h = map.Heading(pct);
        float cos = MathF.Cos(_view.Angle), sin = MathF.Sin(_view.Angle);
        return new PointF(cos * h.X - sin * h.Y, sin * h.X + cos * h.Y);
    }

    private void ArrowCar(HudPainter p, float x, float y, float r, PointF dir, Color fill, Color edge, float outline)
    {
        float d = p.Density;
        if (outline > 0)
        {
            ArrowShape(x, y, r + Math.Max(1.2f, 1.4f * d) * outline, dir);
            p.G.FillPolygon(p.Brush(edge), _arrow);
        }
        ArrowShape(x, y, r, dir);
        p.G.FillPolygon(p.Brush(fill), _arrow);
    }

    private void ArrowShape(float x, float y, float r, PointF dir)
    {
        float ux = dir.X, uy = dir.Y, nx = -uy, ny = ux;
        _arrow[0] = new PointF(x + ux * r * 1.5f, y + uy * r * 1.5f);
        _arrow[1] = new PointF(x - ux * r + nx * r * 1.1f, y - uy * r + ny * r * 1.1f);
        _arrow[2] = new PointF(x - ux * r * 0.45f, y - uy * r * 0.45f);
        _arrow[3] = new PointF(x - ux * r - nx * r * 1.1f, y - uy * r - ny * r * 1.1f);
    }

    private RectangleF _zoomBox;
    private double _zoomTurn;
    private string _zoomName = "";

    private bool InZoom(float x, float y, float r) => !_zoomBox.IsEmpty && _zoomBox.IntersectsWith(new RectangleF(x - r, y - r, r * 2, r * 2));

    private RectangleF ZoomBox(HudPainter p, HudView v, TrackMap map, RectangleF area)
    {
        var f = v.Frame;
        float d = p.Density;
        if (Math.Min(area.Width, area.Height) < 150 * d || f.Session.TrackLengthKm is not > 0 || map.Length <= 0) return RectangleF.Empty;
        var turns = v.Race.Turns.All;
        int me = f.PlayerCarIdx;
        if (turns.Count == 0 || me < 0 || me >= TelemetryFrame.MaxCars || f.CarLapDistPct[me] < 0) return RectangleF.Empty;
        double my = f.CarLapDistPct[me];
        (_zoomTurn, _zoomName) = turns[0];
        foreach (var t in turns)
            if (t.Pct > my + 0.002) { (_zoomTurn, _zoomName) = t; break; }
        float side = Math.Clamp(Math.Min(area.Width, area.Height) * 0.38f, 70 * d, 132 * d);
        return new RectangleF(area.Right - side - 4 * d, area.Bottom - side - 4 * d, side, side);
    }

    private void CornerZoom(HudPainter p, HudView v, TrackMap map, RectangleF area, RectangleF box, Color track, Color edge, float widthScale, float edgePx)
    {
        var f = v.Frame;
        float d = p.Density, side = box.Width;
        double km = f.Session.TrackLengthKm ?? 1, metres = km * 1000, perUnit = metres / map.Length;
        int me = f.PlayerCarIdx;
        double my = f.CarLapDistPct[me], turnPct = _zoomTurn;
        p.Fill(box, p.Solid(p.Sunken(0.3), 235));
        var approach = Heading(map, turnPct - ZoomApproachMetres / metres, km);
        float scale = (float)(side * 0.86 / (ZoomReachMetres * 2 / perUnit));
        var zv = new MapView(new PointF(box.X + side / 2, box.Y + side / 2 + side * 0.08f), map.At(turnPct), scale, MapView.UpAngle(approach));
        double span = ZoomReachMetres * 1.4 / metres;
        for (int i = 0; i <= ZoomSteps; i++) _zoom[i] = zv.ToScreen(map.At(turnPct - span + span * 2 * i / ZoomSteps));
        var g = p.G;
        g.SetClip(box);
        float tw = Math.Max(5 * d, map.Width * widthScale * scale);
        if (edgePx > 0) g.DrawLines(p.Pen(edge, tw + edgePx * 2), _zoom);
        g.DrawLines(p.Pen(track, tw), _zoom);
        if (_heat is not null)
        {
            for (int i = 0; i < ZoomSteps; i++)
            {
                double pct = turnPct - span + span * 2 * (i + 0.5) / ZoomSteps;
                g.DrawLine(p.Pen(HeatColor(p.P, (HeatLevel(SpeedProfile.At(_heat, pct)) + 0.5f) / HeatLevels), tw * 0.6f), _zoom[i], _zoom[i + 1]);
            }
        }
        float dot = Math.Max(3.5f * d, tw * 0.32f);
        var s = f.Session;
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            double pct = f.CarLapDistPct[car];
            if (car == me || pct < 0 || f.CarOnPitRoad[car] || !s.ByCar.TryGetValue(car, out var driver) || !driver.Races || !v.ClassShown(car)) continue;
            if (Math.Abs(FieldOrder.Wrap(pct, turnPct)) > span) continue;
            var at = zv.ToScreen(map.At(pct));
            var color = s.NumCarClasses > 1 ? p.ClassColor(s, driver.ClassId) : v.Options.ColorOf("carColor") ?? p.P.MapCars ?? HudPalette.Mix(p.P.Surface, p.P.Text, 0.8);
            if (MapDotOutline.Shown(v.Options)) p.Dot(at.X, at.Y, dot + d * MapDotOutline.Scale(v.Options), MapDotOutline.Ink(p, v.Options));
            p.Dot(at.X, at.Y, dot, color);
        }
        if (Math.Abs(FieldOrder.Wrap(my, turnPct)) <= span)
        {
            var at = zv.ToScreen(map.At(my));
            var h = map.Heading(my);
            float cos = MathF.Cos(zv.Angle), sin = MathF.Sin(zv.Angle);
            _zoomMarker.Draw(p, at.X, at.Y, dot, cos * h.X - sin * h.Y, sin * h.X + cos * h.Y, v.Options.ColorOf("myColor") ?? p.P.Player);
        }
        g.SetClip(area);
        p.Outline(box, HudPalette.Alpha(p.P.LineStrong, 200));
        string label = _zoomName;
        var font = MapMarks.TagFont(p);
        float lw = Math.Min(side - 8 * d, p.Measure(label, font) + 2);
        p.Text(label, font, p.P.Heading, new RectangleF(box.X + 5 * d, box.Y + 3 * d, lw, p.LineHeight(font)), HAlign.Left, VAlign.Center);
    }
}
