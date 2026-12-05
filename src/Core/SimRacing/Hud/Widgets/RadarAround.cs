using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.TrackMaps;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class RadarWidget
{
    public const string Lanes = "lanes", TrackStyle = "track", HaloStyle = "halo", SidesStyle = "sides", ArcStyle = "arc";
    private const int HaloSectors = 16;

    private readonly RadarAround _around = new();
    private readonly HudMapSource _maps = new();
    private readonly PointF[] _chevron = new PointF[4];
    private readonly double[] _heat = new double[HaloSectors];
    private readonly Matrix _world = new();
    private GraphicsPath? _line, _clip;
    private TrackMap? _lineFor;
    private RectangleF _clipFor;

    public static bool Round(HudOptions o) => o.Choice("style") is TrackStyle or HaloStyle;

    private void DrawAround(HudPainter p, HudView v, string style)
    {
        var f = v.Frame;
        float d = p.Density;
        double range = v.Options.Number("range");
        var map = style == TrackStyle ? _maps.Get(p, f) : null;
        _around.Build(f, map, range * RadarAroundDraw.ArrowReach, v.Options.Bool("sideLanes"), v.Options.Bool("offTrack"), v.Race.Radar.CarLength, v.Now, p.ReducedMotion);
        bool onMap = style == TrackStyle && _around.HasMap;
        if (!onMap && p.IsPreview && !p.ReducedMotion)
        {
            double at = SampleOffset(p, v.Now), carLength = v.Race.Radar.CarLength ?? RadarAround.DefaultCarLength;
            bool alongside = Math.Abs(at) < carLength;
            _around.AddSample(new RadarBlip { CarIdx = SampleCar, Offset = at, Side = alongside ? -1 : 0, Lateral = -RadarAround.LaneMetres }, alongside ? Telemetry.CarSides.Left : _around.Sides);
        }

        var parts = WordParts(p, v, "radar.round", p.Bounds);
        var b = parts.Radar;
        float cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2, radius = Math.Min(b.Width, b.Height) / 2 - 2 * d;
        if (radius < 10 * d) return;
        if (p.PanelAlpha > 0) p.Dot(cx, cy, radius, HudPalette.Alpha(p.PanelColor, p.PanelAlpha));
        var g = p.G;
        var state = g.Save();
        g.SetClip(Clip(cx, cy, radius - 1));
        float ppm = (float)(radius / range);
        double length = v.Race.Radar.CarLength ?? RadarAround.DefaultCarLength;
        float carLen = Math.Max((float)(length * ppm), 9 * d), carWid = Math.Max((float)(length * RadarAroundDraw.CarWidthShare * ppm), 5 * d);
        var view = new MapView(new PointF(cx, cy), _around.Me, (float)(ppm * _around.MetresPerUnit), MapView.UpAngle(_around.MeHeading));

        if (onMap) TrackRibbon(p, map!, view);
        else HaloLanes(p, cx, cy, radius, ppm);
        if (v.Options.Bool("rings")) RadarAroundDraw.Rings(p, cx, cy, ppm, range, v.Units, p.Bounds, radius - 16 * d, v.Options.Int("ringCount"), RadarRingLook.Alpha(v.Options));

        bool byClass = v.Options.Choice("carColors") == "class", steps = RadarSteps.On(v.Options), glow = v.Options.Bool("glow"), arrows = v.Options.Bool("arrows");
        var edge = RadarAroundDraw.Edge(p);
        int body = Body(v);
        bool closing = v.Options.Bool("closingArrows");
        double closingAt = RadarClosing.MetresPerSecond(v.Options), now = v.Now;
        bool sampled = false;
        Array.Clear(_heat);
        foreach (var blip in _around.Blips)
        {
            PointF at;
            float degrees = 0;
            if (onMap)
            {
                at = view.ToScreen(blip.World);
                degrees = RadarAroundDraw.ScreenDegrees(blip.Heading, view.Angle);
            }
            else at = new PointF(cx + (float)(blip.Lateral * ppm), cy - (float)(blip.Offset * ppm));
            float dx = at.X - cx, dy = at.Y - cy;
            double dist = Math.Sqrt(dx * dx + dy * dy) / ppm;
            float angle = MathF.Atan2(dy, dx);
            var color = steps ? RadarSteps.For(p, v.Options, blip.Side != 0 ? 0 : Math.Max(0, dist - length)) : RadarAroundDraw.CarColor(p, f, blip.CarIdx, blip.Side, dist, range, byClass);
            bool fast = closing && blip.Offset < 0 && blip.Side == 0 && (p.IsPreview ? !sampled : RadarClosing.Fast(Rate(blip.CarIdx, blip.Offset, now), closingAt));
            sampled |= fast;
            if (dist <= range * 1.3)
            {
                RadarAroundDraw.Shape(p, at.X, at.Y, degrees, carLen, carWid, color, edge, null, body);
                if (blip.OffTrack) RadarAroundDraw.OffRing(p, at.X, at.Y, Math.Max(carLen * 0.6f, 8 * d));
                if (fast)
                {
                    float rad = degrees * MathF.PI / 180, size = Math.Clamp(carWid * 0.6f, 4 * d, 8 * d), ahead = carLen / 2 + size;
                    RadarClosing.Draw(p, at.X + MathF.Sin(rad) * ahead, at.Y - MathF.Cos(rad) * ahead, degrees, size, _chevron);
                }
            }
            if (dist <= range)
            {
                double closeness = blip.Side != 0 ? 1 : 1 - dist / range;
                if (!onMap)
                {
                    int sector = (int)Math.Round((angle + 2 * Math.PI) % (2 * Math.PI) / (2 * Math.PI) * HaloSectors) % HaloSectors;
                    _heat[sector] = Math.Max(_heat[sector], closeness);
                }
                else if (glow) RadarAroundDraw.Glow(p, cx, cy, radius - 4 * d, angle, closeness, color);
            }
            else if (arrows && dist <= range * RadarAroundDraw.ArrowReach)
                RadarAroundDraw.Arrow(p, cx, cy, radius - 9 * d, angle, 1 - (dist - range) / (range * (RadarAroundDraw.ArrowReach - 1)), _chevron, fast ? p.P.Warn : null);
        }
        if (!onMap && glow) HaloRing(p, v, cx, cy, radius, range, steps ? length : -1);
        if (p.P.Dark) RadarAroundDraw.Shape(p, cx, cy, 0, carLen + 4 * d, carWid + 4 * d, HudPalette.Alpha(p.P.Player, 60), HudPalette.Alpha(p.P.Player, 0));
        RadarAroundDraw.Shape(p, cx, cy, 0, carLen, carWid, p.P.Heading, edge, p.P.Player, body);
        g.Restore(state);
        g.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.LineStrong, 160), 1), cx - radius, cy - radius, radius * 2, radius * 2);
        if (v.Options.Bool("sideMarks")) SideArcs(p, _around.Sides, cx, cy, radius - 5 * d);
        Word(p, parts.Word, _around.Sides, false, v.Options.Bool("overlap") ? Overlap(v, v.Race.Radar.Gather(f, range), v.Race.Radar.CarLength) : null);
    }

    private static void SideArcs(HudPainter p, Telemetry.CarSides sides, float cx, float cy, float r)
    {
        bool left = sides is Telemetry.CarSides.Left or Telemetry.CarSides.LeftRight or Telemetry.CarSides.TwoLeft;
        bool right = sides is Telemetry.CarSides.Right or Telemetry.CarSides.LeftRight or Telemetry.CarSides.TwoRight;
        if (!left && !right) return;
        float d = p.Density;
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var glow = p.Pen(HudPalette.Alpha(p.P.Danger, 70), 10 * d);
        var pen = p.Pen(p.P.Danger, 5 * d);
        if (left)
        {
            if (p.P.Dark) g.DrawArc(glow, cx - r, cy - r, r * 2, r * 2, 144, 72);
            g.DrawArc(pen, cx - r, cy - r, r * 2, r * 2, 144, 72);
        }
        if (right)
        {
            if (p.P.Dark) g.DrawArc(glow, cx - r, cy - r, r * 2, r * 2, -36, 72);
            g.DrawArc(pen, cx - r, cy - r, r * 2, r * 2, -36, 72);
        }
        g.SmoothingMode = old;
    }

    private GraphicsPath Clip(float cx, float cy, float radius)
    {
        var box = new RectangleF(cx - radius, cy - radius, radius * 2, radius * 2);
        if (_clip is not null && _clipFor == box) return _clip;
        _clip?.Dispose();
        _clip = new GraphicsPath();
        _clip.AddEllipse(box);
        _clipFor = box;
        return _clip;
    }

    private void TrackRibbon(HudPainter p, TrackMap map, MapView view)
    {
        if (!ReferenceEquals(map, _lineFor))
        {
            _line?.Dispose();
            _line = RadarAroundDraw.Line(map.Centerline);
            _lineFor = map;
        }
        var g = p.G;
        var state = g.Save();
        _world.Reset();
        _world.Translate(view.Screen.X, view.Screen.Y);
        _world.Rotate(view.Angle * 180 / MathF.PI);
        _world.Scale(view.Scale, view.Scale);
        _world.Translate(-view.Centre.X, -view.Centre.Y);
        g.MultiplyTransform(_world);
        float width = Math.Max(map.Width, 2 / view.Scale), border = 1.5f * p.Density / view.Scale;
        g.DrawPath(p.Pen(HudPalette.Mix(p.P.Surface, p.P.Text, 0.32f), width + 2 * border), _line!);
        g.DrawPath(p.Pen(HudPalette.Mix(p.P.Surface, p.P.Bg, 0.5f), width), _line!);
        g.Restore(state);
    }

    private void HaloLanes(HudPainter p, float cx, float cy, float radius, float ppm)
    {
        float lane = (float)(RadarAround.LaneMetres * ppm);
        var guide = p.Pen(HudPalette.Alpha(p.P.LineStrong, 90), 1);
        p.G.DrawLine(guide, cx - lane / 2, cy - radius, cx - lane / 2, cy + radius);
        p.G.DrawLine(guide, cx + lane / 2, cy - radius, cx + lane / 2, cy + radius);
        var sides = _around.Sides;
        var wash = HudPalette.Alpha(p.P.Danger, 41);
        if (sides is Telemetry.CarSides.Left or Telemetry.CarSides.LeftRight or Telemetry.CarSides.TwoLeft) p.Fill(new RectangleF(cx - lane * 1.5f, cy - radius, lane, radius * 2), wash);
        if (sides is Telemetry.CarSides.Right or Telemetry.CarSides.LeftRight or Telemetry.CarSides.TwoRight) p.Fill(new RectangleF(cx + lane * 0.5f, cy - radius, lane, radius * 2), wash);
    }

    private void HaloRing(HudPainter p, HudView v, float cx, float cy, float radius, double range, double stepsLength)
    {
        float d = p.Density, r = radius - 5 * d, gap = 2f;
        float sweep = 360f / HaloSectors;
        for (int i = 0; i < HaloSectors; i++)
        {
            double t = Math.Round(_heat[i] * 8) / 8;
            var hue = stepsLength >= 0 ? RadarSteps.For(p, v.Options, Math.Max(0, (1 - t) * range - stepsLength)) : RadarAroundDraw.CarColor(p, v.Frame, -1, 0, (1 - t) * range, range, false);
            var color = t > 0 ? HudPalette.Alpha(hue, (int)(255 * (0.35 + 0.6 * t))) : HudPalette.Alpha(p.P.LineStrong, 60);
            p.G.DrawArc(p.Pen(color, 6 * d), cx - r, cy - r, r * 2, r * 2, (i - 0.5f) * sweep + gap / 2, sweep - gap);
        }
    }

    public override void Dispose()
    {
        _line?.Dispose();
        _clip?.Dispose();
        _world.Dispose();
        (_line, _clip, _lineFor) = (null, null, null);
        base.Dispose();
    }
}
