using System.Drawing;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal static class RadarClosing
{
    public static HudOption On { get; } = HudOption.Bool("closingArrows", "Arrows for cars closing fast", false, "An amber arrow in front of a car behind you that's gaining quickly");
    public static HudOption Speed { get; } = HudOption.Number("closingSpeed", "Closing faster than", 10, 2, 50, 1, Units.Kmh);

    public static double MetresPerSecond(HudOptions o) => o.Number("closingSpeed") / 3.6;

    public static bool Fast(double rate, double threshold) => rate > threshold;

    public static void Draw(HudPainter p, float x, float y, float degrees, float size, PointF[] into)
    {
        float rad = degrees * MathF.PI / 180, ux = MathF.Sin(rad), uy = -MathF.Cos(rad), nx = -uy, ny = ux;
        PointF At(float along, float across) => new(x + ux * along + nx * across, y + uy * along + ny * across);
        var edge = HudPalette.Alpha(p.P.Bg, 220);
        for (int k = 0; k < 2; k++)
        {
            float back = -k * size * 0.75f;
            into[0] = At(back + size * 0.6f, 0);
            into[1] = At(back - size * 0.4f, -size * 0.7f);
            into[2] = At(back - size * 0.1f, 0);
            into[3] = At(back - size * 0.4f, size * 0.7f);
            p.G.DrawPolygon(p.Pen(edge, Math.Max(1, p.Density)), into);
            p.G.FillPolygon(p.Brush(p.P.Warn), into);
        }
    }
}
