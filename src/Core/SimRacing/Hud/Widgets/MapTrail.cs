using System.Drawing;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal static class MapTrail
{
    public const int Points = 24;
    private const double UnknownTrackShare = 0.04;
    private const int HeadAlpha = 220;

    public static HudOption On { get; } = HudOption.Bool("trail", "Trail behind my dot", false, "A fading line along the track where you just drove");
    public static HudOption Length { get; } = HudOption.Number("trailLength", "Trail length", 250, 50, 1000, 25, Units.M);
    public static HudOption Color { get; } = HudOption.Color("trailColor", "Trail color", "Until one is picked, your color, or the accent color");

    public static double Share(HudOptions o, double? trackKm) =>
        trackKm is > 0 and var km ? Math.Min(0.5, o.Number("trailLength") / (km * 1000)) : UnknownTrackShare;

    public static double At(double myPct, double share, int i) => myPct - share * (Points - 1 - i) / (Points - 1);

    public static System.Drawing.Color Ink(HudPainter p, HudOptions o) => p.P.Night ? p.P.Accent : o.ColorOf("trailColor") ?? o.ColorOf("myColor") ?? p.P.Accent;

    public static int Alpha(int i) => (int)(HeadAlpha * Math.Pow((double)i / (Points - 1), 1.6));

    public static void Draw(HudPainter p, PointF[] points, bool[] placed, System.Drawing.Color color, float width, float maxJump)
    {
        for (int i = 1; i < Points; i++)
        {
            if (!placed[i] || !placed[i - 1]) continue;
            var a = points[i - 1];
            var b = points[i];
            if (Math.Abs(b.X - a.X) > maxJump || Math.Abs(b.Y - a.Y) > maxJump) continue;
            int alpha = Alpha(i);
            if (alpha <= 0) continue;
            float w = Math.Max(1, width * (0.35f + 0.65f * i / (Points - 1)));
            p.Line(a.X, a.Y, b.X, b.Y, HudPalette.Alpha(color, alpha), w);
        }
    }
}
