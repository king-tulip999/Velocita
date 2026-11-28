using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class MapMarker
{
    public const float TipReach = 1.45f;

    private readonly PointF[] _tip = new PointF[3];

    public static float Ring(float density) => Math.Max(1.5f, 2 * density);

    public static float Halo(float density) => Math.Max(1, 1.5f * density);

    public static float Outer(float r, float density) => r + Ring(density) + Halo(density);

    public void Draw(HudPainter p, float x, float y, float r, float dx, float dy, Color fill, Color? ring = null)
    {
        float d = p.Density;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        bool point = len > 0.0001f && float.IsFinite(len);
        if (point)
        {
            dx /= len;
            dy /= len;
        }
        float inner = r + Ring(d);
        Shape(p, x, y, inner + Halo(d), dx, dy, point, p.P.Bg);
        Shape(p, x, y, inner, dx, dy, point, ring ?? p.P.Heading);
        p.Dot(x, y, r, fill);
    }

    private void Shape(HudPainter p, float x, float y, float radius, float dx, float dy, bool point, Color c)
    {
        p.Dot(x, y, radius, c);
        if (!point) return;
        float cos = 1 / TipReach, sin = MathF.Sqrt(1 - cos * cos);
        float bx = dx * cos * radius, by = dy * cos * radius, px = -dy * sin * radius, py = dx * sin * radius;
        _tip[0] = new PointF(x + dx * radius * TipReach, y + dy * radius * TipReach);
        _tip[1] = new PointF(x + bx + px, y + by + py);
        _tip[2] = new PointF(x + bx - px, y + by - py);
        p.G.FillPolygon(p.Brush(c), _tip);
    }
}
