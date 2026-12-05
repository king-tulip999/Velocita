using System.Diagnostics;
using System.Drawing;
using Core.SimRacing.Race;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class MapWidget
{
    private const double RadarInSeconds = 0.45, RadarHoldSeconds = 1.5;

    private readonly RadarAround _around = new();
    private float _radarZoom, _radarTarget;
    private double _radarClearFor;
    private long _radarAt;

    private float RadarZoom(HudPainter p, HudView v, TrackMap map, RectangleF area, float margin)
    {
        if (!v.Options.Bool("radar"))
        {
            _radarZoom = _radarTarget = 0;
            return 0;
        }
        double range = v.Options.Number("radarRange"), at = v.Options.Number("radarAt");
        bool snap = p.ReducedMotion;
        _around.Build(v.Frame, map, Math.Max(range, at) * RadarAroundDraw.ArrowReach, true, true, v.Race.Radar.CarLength, v.Now, snap);
        long now = Stopwatch.GetTimestamp();
        double dt = _radarAt == 0 ? 0 : Math.Min(0.5, Stopwatch.GetElapsedTime(_radarAt, now).TotalSeconds);
        _radarAt = now;
        if (!_around.HasMap)
        {
            _radarZoom = _radarTarget = 0;
            return 0;
        }
        double nearest = double.MaxValue;
        foreach (var b in _around.Blips)
            nearest = Math.Min(nearest, b.Side != 0 ? 0 : TrackMap.Distance(b.World, _around.Me) * _around.MetresPerUnit);
        if (nearest <= at) { _radarTarget = 1; _radarClearFor = 0; }
        else if ((_radarClearFor += dt) >= RadarHoldSeconds) _radarTarget = 0;
        if (snap) _radarZoom = _radarTarget;
        else
        {
            float step = (float)(dt / RadarInSeconds);
            _radarZoom += Math.Clamp(_radarTarget - _radarZoom, -step, step);
        }
        float z = _radarZoom, e = z < 0.5f ? 2 * z * z : 1 - MathF.Pow(-2 * z + 2, 2) / 2;
        if (e <= 0) return 0;
        float radius = Math.Max(1, Math.Min(area.Width, area.Height) / 2 - margin);
        float scale = (float)(radius / (range / _around.MetresPerUnit));
        float target = MapView.UpAngle(_around.MeHeading);
        var centre = new PointF(_view.Centre.X + (_around.Me.X - _view.Centre.X) * e, _view.Centre.Y + (_around.Me.Y - _view.Centre.Y) * e);
        float blended = MathF.Exp(MathF.Log(_view.Scale) + (MathF.Log(scale) - MathF.Log(_view.Scale)) * e);
        _view = new MapView(_view.Screen, centre, blended, MapView.Wrap(_view.Angle + MapView.Wrap(target - _view.Angle) * e));
        return e;
    }

    private void RadarCars(HudPainter p, HudView v, float zoom, RectangleF area)
    {
        var f = v.Frame;
        float d = p.Density, ppm = (float)(_view.Scale / _around.MetresPerUnit);
        double range = v.Options.Number("radarRange");
        double length = v.Race.Radar.CarLength ?? RadarAround.DefaultCarLength;
        float carLen = Math.Max((float)(length * ppm), 9 * d), carWid = Math.Max((float)(length * RadarAroundDraw.CarWidthShare * ppm), 5 * d);
        var me = _view.ToScreen(_around.Me);
        if (v.Options.Bool("radarRings") && zoom > 0.9f) RadarAroundDraw.Rings(p, me.X, me.Y, ppm, range * 1.4, v.Units, RectangleF.Inflate(area, -2 * d, -2 * d));
        bool byClass = f.Session.NumCarClasses > 1 && v.Options.ColorOf("carColor") is null;
        var edge = RadarAroundDraw.Edge(p);
        foreach (var b in _around.Blips)
        {
            var at = _view.ToScreen(b.World);
            double dist = TrackMap.Distance(at, me) / ppm;
            var color = b.Side == 0 && f.Session.ByCar.TryGetValue(b.CarIdx, out var driver) && _colors.Rule(v, b.CarIdx, driver, f.CarLapDistPct[b.CarIdx], f.CarOnPitRoad[b.CarIdx]) is { } rule ? rule
                : v.Options.ColorOf("carColor") is { } picked && b.Side == 0 ? picked : RadarAroundDraw.CarColor(p, f, b.CarIdx, b.Side, dist, range, byClass);
            RadarAroundDraw.Car(p, at.X, at.Y, RadarAroundDraw.ScreenDegrees(b.Heading, _view.Angle), carLen, carWid, color, edge);
            Avoid(at.X, at.Y, carLen / 2, carLen / 2);
            if (b.OffTrack) RadarAroundDraw.OffRing(p, at.X, at.Y, Math.Max(carLen * 0.6f, 8 * d));
        }
        var mine = v.Options.ColorOf("myColor") ?? p.P.Player;
        RadarAroundDraw.Car(p, me.X, me.Y, RadarAroundDraw.ScreenDegrees(_around.MeHeading, _view.Angle), carLen, carWid, mine, edge);
        Avoid(me.X, me.Y, carLen / 2, carLen / 2);
    }
}
