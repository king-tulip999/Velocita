using System.Drawing;
using System.Drawing.Drawing2D;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class MapBackdrop : IDisposable
{
    public const string None = "none", Rounded = "rounded", Circle = "circle";
    private const int LeastAlpha = 210;
    private const float Corner = 12;

    public static HudOption Shape { get; } = HudOption.Choice("mapBack", "Shape", None,
        new HudChoice(None, "None", "Only the Style tab's background"),
        new HudChoice(Rounded, "Rounded panel", "Square when the overlay look has square corners"),
        new HudChoice(Circle, "Circle", "The map is cut to a circle"));

    private GraphicsPath? _clip;
    private RectangleF _clipFor;

    public static bool IsCircle(HudOptions o) => o.Choice("mapBack") == Circle;

    public static RectangleF Disc(RectangleF area)
    {
        float side = Math.Min(area.Width, area.Height);
        return new RectangleF(area.X + (area.Width - side) / 2, area.Y + (area.Height - side) / 2, side, side);
    }

    public static float Reach(TrackMaps.TrackMap map, RectangleF extent, float grow)
    {
        float cx = extent.X + extent.Width / 2, cy = extent.Y + extent.Height / 2, far = 0;
        void Add(PointF pt, float r)
        {
            float dx = pt.X - cx, dy = pt.Y - cy;
            far = Math.Max(far, MathF.Sqrt(dx * dx + dy * dy) + r);
        }
        foreach (var fig in map.Surface) foreach (var pt in fig) Add(pt, 0);
        foreach (var pt in map.Centerline) Add(pt, map.Width / 2);
        foreach (var s in map.Pit) foreach (var fig in s.Figures) foreach (var pt in fig.Points) Add(pt, s.Filled ? 0 : s.StrokeWidth / 2);
        return far + grow;
    }

    public static float FitScale(float reach, RectangleF area, float margin)
    {
        double half = reach;
        float radius = Math.Max(1, Math.Min(area.Width, area.Height) / 2 - margin);
        return half <= 0 ? 1 : (float)(radius / half);
    }

    public static bool Inside(RectangleF disc, RectangleF box)
    {
        float r = disc.Width / 2, cx = disc.X + r, cy = disc.Y + r;
        float x = Math.Max(Math.Abs(box.Left - cx), Math.Abs(box.Right - cx)), y = Math.Max(Math.Abs(box.Top - cy), Math.Abs(box.Bottom - cy));
        return x * x + y * y <= r * r;
    }

    public static void Draw(HudPainter p, string shape, RectangleF area)
    {
        if (shape == None) return;
        var color = HudPalette.Alpha(p.PanelColor, Math.Max(p.PanelAlpha, LeastAlpha));
        if (shape == Circle)
        {
            var disc = Disc(area);
            p.Dot(disc.X + disc.Width / 2, disc.Y + disc.Height / 2, disc.Width / 2, color);
            p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.LineStrong, 160), 1), disc);
            return;
        }
        float radius = Math.Min(Corner * p.Density, Math.Min(area.Width, area.Height) / 2);
        p.Fill(area, color, radius);
        p.Outline(area, HudPalette.Alpha(p.P.LineStrong, 160), 1, radius);
    }

    public void Clip(HudPainter p, string shape, RectangleF area)
    {
        if (shape != Circle)
        {
            p.G.SetClip(area);
            return;
        }
        var disc = Disc(area);
        if (_clip is null || _clipFor != disc)
        {
            _clip?.Dispose();
            _clip = new GraphicsPath();
            _clip.AddEllipse(disc);
            _clipFor = disc;
        }
        p.G.SetClip(_clip);
    }

    public void Dispose()
    {
        _clip?.Dispose();
        _clip = null;
    }
}
