using System.Drawing;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class WeatherWidget
{
    public const string IconsKey = "icons", IconsFilled = "filled", IconsLine = "line";

    private static bool LineIcons(HudView v) => v.Options.Choice(IconsKey) == IconsLine;

    private static void LineIcon(HudPainter p, RectangleF r, string sky, bool raining, double now)
    {
        float s = r.Height;
        bool clear = sky.Contains("clear", StringComparison.OrdinalIgnoreCase);
        bool sun = clear || sky.Contains("partly", StringComparison.OrdinalIgnoreCase);
        float stroke = Math.Max(1.4f, s * 0.075f);
        if (sun)
        {
            float sd = clear ? s * 0.5f : s * 0.4f;
            float cx = clear ? r.X + s * 0.55f : r.X + s * 0.78f, cy = clear ? r.Y + s * 0.5f : r.Y + s * 0.3f;
            var pen = p.Pen(p.P.WarnText, stroke);
            p.G.DrawEllipse(pen, cx - sd / 2, cy - sd / 2, sd, sd);
            if (clear)
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float c = (float)Math.Cos(a), n = (float)Math.Sin(a);
                    float inner = sd * 0.72f, outer = sd * 0.95f;
                    p.G.DrawLine(pen, cx + c * inner, cy + n * inner, cx + c * outer, cy + n * outer);
                }
        }
        if (clear) return;
        float drift = p.ReducedMotion ? 0 : (float)Math.Sin(now * 0.6) * s * 0.05f;
        var cloud = p.Pen(raining ? p.P.Muted : p.P.Heading, stroke);
        float ox = r.X + drift, half = stroke / 2;
        float l = s * 0.55f, m = s * 0.62f, rr = s * 0.52f;
        var left = new RectangleF(ox + half, r.Y + s * 0.42f + half, l - stroke, l - stroke);
        var top = new RectangleF(ox + s * 0.25f + half, r.Y + s * 0.22f + half, m - stroke, m - stroke);
        var right = new RectangleF(ox + s * 0.62f + half, r.Y + s * 0.45f + half, rr - stroke, rr - stroke);
        p.G.DrawArc(cloud, left, 90, 165);
        p.G.DrawArc(cloud, top, 195, 150);
        p.G.DrawArc(cloud, right, 285, 165);
        p.G.DrawLine(cloud, left.X + left.Width / 2, left.Bottom, right.X + right.Width / 2, right.Bottom);
        if (!raining) return;
        var rain = p.Pen(p.P.ClutchInput, Math.Max(1.2f, s * 0.08f));
        for (int k = 0; k < 3; k++)
        {
            float x = r.X + s * (0.3f + k * 0.25f);
            p.G.DrawLine(rain, x, r.Bottom + s * 0.02f, x - s * 0.08f, r.Bottom + s * 0.2f);
        }
    }

    private static void LineChipIcon(HudPainter p, HudView v, int i, float cx, float cy, float size, Color tint)
    {
        float d = p.Density, h = size / 2, stroke = Math.Max(1.2f, 1.3f * d);
        var pen = p.Pen(tint, stroke);
        switch (i)
        {
            case 0:
                p.G.DrawEllipse(pen, cx - h * 0.6f, cy - h * 0.6f, h * 1.2f, h * 1.2f);
                break;
            case 1:
                p.G.DrawRectangle(pen, cx - h * 0.8f, cy - h * 0.3f, h * 1.6f, h * 0.6f);
                break;
            case 3:
                p.G.DrawEllipse(pen, cx - h * 0.5f, cy - h * 0.25f, h, h);
                p.Line(cx - h * 0.45f, cy, cx, cy - h * 0.8f, tint, stroke);
                p.Line(cx + h * 0.45f, cy, cx, cy - h * 0.8f, tint, stroke);
                break;
            case 4:
                float w = size * 0.9f;
                p.G.DrawRectangle(pen, cx - w / 2, cy - h * 0.15f, w, h * 0.55f);
                if (v.Frame.TrackWetness is > 1) p.Line(cx - w / 2, cy - h * 0.15f, cx + w / 2, cy - h * 0.15f, p.P.ClutchInput, stroke * 1.4f);
                break;
            default:
                ChipIcon(p, v, i, cx, cy, size, tint);
                break;
        }
    }
}
