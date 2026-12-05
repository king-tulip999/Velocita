using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal static class WheelShape
{
    public const string Mark = "mark", Round = "round", Gt = "gt", Yoke = "yoke", Formula = "formula";

    public static readonly HudChoice[] Shapes =
    {
        new(Round, "Round", "A round wheel with three spokes"),
        new(Gt, "GT", "A round wheel with a flat bottom"),
        new(Yoke, "Yoke", "Two grips with an open top"),
        new(Formula, "Formula", "A small wheel with side grips and a screen"),
    };

    public readonly record struct Ink(Color Rim, Color Spoke, Color Mark, Color Body, float RimWidth, float HubRadius);

    public static void Draw(HudPainter p, PointF[] buf, float cx, float cy, float radius, float angle, string shape, in Ink ink)
    {
        switch (shape)
        {
            case Gt: DrawGt(p, cx, cy, radius, angle, ink); break;
            case Yoke: DrawYoke(p, cx, cy, radius, angle, ink); break;
            case Formula: DrawFormula(p, buf, cx, cy, radius, angle, ink); break;
            default: DrawRound(p, cx, cy, radius, angle, ink); break;
        }
    }

    private static PointF At(float cx, float cy, float x, float y, float angle)
    {
        double a = angle * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new PointF(cx + (float)(x * c - y * s), cy + (float)(x * s + y * c));
    }

    private static PointF Polar(float cx, float cy, float radius, double deg) => new(cx + radius * (float)Math.Cos(deg * Math.PI / 180), cy + radius * (float)Math.Sin(deg * Math.PI / 180));

    private static RectangleF Circle(float cx, float cy, float radius) => new(cx - radius, cy - radius, radius * 2, radius * 2);

    private static void Spokes(HudPainter p, float cx, float cy, float from, float to, float angle, in Ink ink, float a1, float a2, float a3)
    {
        var pen = p.FlatPen(ink.Spoke, Math.Max(1.5f, ink.RimWidth * 0.8f));
        p.G.DrawLine(pen, Polar(cx, cy, from, a1 + angle), Polar(cx, cy, to, a1 + angle));
        p.G.DrawLine(pen, Polar(cx, cy, from, a2 + angle), Polar(cx, cy, to, a2 + angle));
        if (!float.IsNaN(a3)) p.G.DrawLine(pen, Polar(cx, cy, from, a3 + angle), Polar(cx, cy, to, a3 + angle));
    }

    private static void Hub(HudPainter p, float cx, float cy, in Ink ink)
    {
        if (ink.HubRadius > 0) p.G.FillEllipse(p.Brush(ink.Body), cx - ink.HubRadius, cy - ink.HubRadius, ink.HubRadius * 2, ink.HubRadius * 2);
    }

    private static void DrawRound(HudPainter p, float cx, float cy, float radius, float angle, in Ink ink)
    {
        float rr = radius - ink.RimWidth / 2;
        var rim = Circle(cx, cy, rr);
        p.G.DrawEllipse(p.FlatPen(ink.Rim, ink.RimWidth), rim);
        Spokes(p, cx, cy, ink.HubRadius, rr, angle, ink, 180, 0, 90);
        Hub(p, cx, cy, ink);
        Tach.Curve(p, p.FlatPen(ink.Mark, ink.RimWidth), rim, -90 + angle - 12, 24);
    }

    private static void DrawGt(HudPainter p, float cx, float cy, float radius, float angle, in Ink ink)
    {
        float rr = radius - ink.RimWidth / 2;
        var rim = Circle(cx, cy, rr);
        const float open = 38;
        Tach.Curve(p, p.FlatPen(ink.Rim, ink.RimWidth), rim, 90 + open + angle, 360 - open * 2);
        p.G.DrawLine(p.Pen(ink.Rim, ink.RimWidth), Polar(cx, cy, rr, 90 - open + angle), Polar(cx, cy, rr, 90 + open + angle));
        var grip = p.FlatPen(ink.Rim, ink.RimWidth * 1.45f);
        Tach.Curve(p, grip, rim, 150 + angle, 50);
        Tach.Curve(p, grip, rim, -20 + angle, 50);
        float flat = rr * (float)Math.Cos(open * Math.PI / 180);
        Spokes(p, cx, cy, ink.HubRadius, rr, angle, ink, 180, 0, float.NaN);
        var pen = p.FlatPen(ink.Spoke, Math.Max(1.5f, ink.RimWidth * 0.8f));
        p.G.DrawLine(pen, At(cx, cy, -ink.HubRadius * 0.5f, 0, angle), At(cx, cy, -flat * 0.35f, flat, angle));
        p.G.DrawLine(pen, At(cx, cy, ink.HubRadius * 0.5f, 0, angle), At(cx, cy, flat * 0.35f, flat, angle));
        Hub(p, cx, cy, ink);
        Tach.Curve(p, p.FlatPen(ink.Mark, ink.RimWidth), rim, -90 + angle - 10, 20);
    }

    private static void DrawYoke(HudPainter p, float cx, float cy, float radius, float angle, in Ink ink)
    {
        float rr = radius - ink.RimWidth * 0.75f;
        var rim = Circle(cx, cy, rr);
        var grip = p.FlatPen(ink.Rim, ink.RimWidth * 1.5f);
        Tach.Curve(p, grip, rim, 135 + angle, 95);
        Tach.Curve(p, grip, rim, -50 + angle, 95);
        p.G.DrawLine(p.Pen(ink.Rim, ink.RimWidth * 1.2f), Polar(cx, cy, rr, 45 + angle), Polar(cx, cy, rr, 135 + angle));
        Spokes(p, cx, cy, ink.HubRadius, rr, angle, ink, 180, 0, float.NaN);
        Hub(p, cx, cy, ink);
        p.G.DrawLine(p.FlatPen(ink.Mark, ink.RimWidth), At(cx, cy, 0, -rr * 0.42f, angle), At(cx, cy, 0, -rr * 0.7f, angle));
    }

    private static void DrawFormula(HudPainter p, PointF[] buf, float cx, float cy, float radius, float angle, in Ink ink)
    {
        float w = radius * 0.62f, h = radius * 0.4f, c = radius * 0.14f;
        buf[0] = At(cx, cy, -w + c, -h, angle);
        buf[1] = At(cx, cy, w - c, -h, angle);
        buf[2] = At(cx, cy, w, -h + c, angle);
        buf[3] = At(cx, cy, w, h - c, angle);
        buf[4] = At(cx, cy, w - c, h, angle);
        buf[5] = At(cx, cy, -w + c, h, angle);
        buf[6] = At(cx, cy, -w, h - c, angle);
        buf[7] = At(cx, cy, -w, -h + c, angle);
        p.G.FillPolygon(p.Brush(ink.Body), buf);
        p.G.DrawPolygon(p.Pen(ink.Rim, Math.Max(1, ink.RimWidth * 0.5f)), buf);
        float gx = radius * 0.8f, gw = Math.Max(2, radius * 0.24f);
        var grip = p.Pen(ink.Rim, gw);
        p.G.DrawLine(grip, At(cx, cy, -gx, -radius * 0.5f, angle), At(cx, cy, -gx, radius * 0.48f, angle));
        p.G.DrawLine(grip, At(cx, cy, gx, -radius * 0.5f, angle), At(cx, cy, gx, radius * 0.48f, angle));
        var screen = p.Pen(HudPalette.Mix(ink.Body, p.P.Bg, 0.65), Math.Max(1.5f, h * 0.55f));
        p.G.DrawLine(screen, At(cx, cy, -w * 0.42f, -h * 0.18f, angle), At(cx, cy, w * 0.42f, -h * 0.18f, angle));
        p.G.DrawLine(p.FlatPen(ink.Mark, Math.Max(1.5f, ink.RimWidth * 0.8f)), At(cx, cy, -w * 0.16f, -h, angle), At(cx, cy, w * 0.16f, -h, angle));
    }
}
