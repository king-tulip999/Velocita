using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class OvertakeWidget
{
    private const float ChevronsH = 44, MirrorH = 112;
    private static readonly string[] ChevronEndParts = { "chevrons", "info" };
    private static readonly string[] MirrorParts = { "view", "info" };
    private readonly PointF[] _road = new PointF[4];

    private string Value(HudPainter p, OvertakeThreat t, bool mySide) => mySide ? p.LabelText("Side") : PooledText.Concat(GapText(t), " " + Units.S);

    private void DrawChevrons(HudPainter p, HudView v, OvertakeThreat? threat)
    {
        var f = v.Frame;
        float d = p.Density, h = ChevronsH * d;
        p.Need(p.Bounds.Width, h);
        p.NeedWidth(200 * d);
        var r = new RectangleF(p.Bounds.X, p.Bounds.Y, p.Bounds.Width, Math.Min(h, p.Bounds.Height));
        float endW = Math.Min(r.Width * 0.32f, 150 * d);
        var valueFont = p.Font(15f, true);
        float infoW = MathF.Ceiling(Math.Max(p.Measure("00.0 S", valueFont), p.Measure("#000", p.SmallBold)) + 4 * d);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "overtake.chevrons", new RectangleF(r.X + 6 * d, r.Y, endW - 6 * d, r.Height), true, 6 * d, ChevronEndParts, stackalloc float[] { 0, infoW }, parts);
        if (threat is not { } t)
        {
            var hint = HudPalette.Alpha(p.P.Faint, 90);
            p.Fill(new RectangleF(r.X, r.Y + 6 * d, 3 * d, r.Height - 12 * d), hint);
            p.Fill(new RectangleF(r.Right - 3 * d, r.Y + 6 * d, 3 * d, r.Height - 12 * d), hint);
            if (p.IsPreview) p.Text(WhenText(v), p.Small, p.P.Faint, r, HAlign.Center, VAlign.Center);
            return;
        }
        bool left = !t.Alongside || t.Side is OvertakeSide.Left or OvertakeSide.Both;
        bool right = !t.Alongside || t.Side is OvertakeSide.Right or OvertakeSide.Both;
        double within = Math.Max(0.1, v.Options.Number("within"));
        double k = t.Alongside ? 1 : Math.Clamp(1 - t.Behind / within, 0.15, 1);
        var color = t.Alongside ? p.P.Danger : p.P.Warn;
        string number = CarNumber(f, t.Car), value = Value(p, t, t.Alongside);
        string? speed = Closing(v, t) is { } c ? SpeedText("+", c, v.SpeedUnits) : null;
        if (left) ChevronEnd(p, v, r, endW, parts[0], parts[1], false, t, color, k, number, value, speed);
        if (right) ChevronEnd(p, v, r, endW, Mirrored(parts[0], r), Mirrored(parts[1], r), true, t, color, k, number, value, speed);
    }

    private static RectangleF Mirrored(RectangleF box, RectangleF r) => new(r.X + r.Right - box.Right, box.Y, box.Width, box.Height);

    private void ChevronEnd(HudPainter p, HudView v, RectangleF r, float endW, RectangleF marks, RectangleF info, bool right, OvertakeThreat t, Color color, double k, string number, string value, string? speed)
    {
        float d = p.Density;
        int glowA = (int)(255 * (0.25 + 0.6 * k));
        var glow = right ? new RectangleF(r.Right - endW, r.Y, endW, r.Height) : new RectangleF(r.X, r.Y, endW, r.Height);
        p.Gradient(glow, right ? HudPalette.Alpha(color, 0) : HudPalette.Alpha(color, glowA / 2), right ? HudPalette.Alpha(color, glowA / 2) : HudPalette.Alpha(color, 0));
        p.Fill(right ? new RectangleF(r.Right - 4 * d, r.Y, 4 * d, r.Height) : new RectangleF(r.X, r.Y, 4 * d, r.Height), color);
        float size = Math.Min(marks.Height * 0.62f, 22 * d), step = size * 0.8f, cy = marks.Y + marks.Height / 2;
        double phase = p.ReducedMotion ? 0 : v.Now * 2 % 1;
        int dir = t.Alongside ? right ? 1 : 2 : 0;
        int n = Math.Max(1, Math.Min(3, (int)(marks.Width / step)));
        for (int i = 0; i < n; i++)
        {
            float cx;
            double fade;
            if (t.Alongside)
            {
                float outer = right ? marks.Right - size / 2 : marks.X + size / 2;
                cx = right ? outer - i * step : outer + i * step;
                fade = 1 - i * 0.28;
            }
            else
            {
                float from = right ? marks.Right - size / 2 : marks.X + size / 2;
                cx = right ? from - i * step : from + i * step;
                fade = Math.Clamp(0.35 + 0.65 * (1 - Math.Abs(((i + phase) % n) / n - 0.5) * 2), 0.2, 1);
            }
            int alpha = (int)(255 * Math.Clamp(fade * (0.45 + 0.55 * k), 0.2, 1));
            Chevron(p, cx, cy, size, HudPalette.Alpha(color, alpha), dir);
        }
        if (info.Width < 30 * d) return;
        var valueFont = p.Font(15f, true);
        float nh = p.LineHeight(p.SmallBold), vh = p.LineHeight(valueFont), sh = speed is null ? 0 : p.LineHeight(p.Tiny);
        if (nh + vh + sh > info.Height) sh = 0;
        if (nh + vh > info.Height) nh = 0;
        float y = info.Y + (info.Height - nh - vh - sh) / 2;
        var align = right ? HAlign.Right : HAlign.Left;
        if (nh > 0) p.Text(number, p.SmallBold, p.P.Heading, new RectangleF(info.X, y, info.Width, nh), align, VAlign.Center, false);
        p.Text(value, valueFont, t.Alongside ? p.P.DangerText : p.P.WarnText, new RectangleF(info.X, y + nh, info.Width, vh), align, VAlign.Center, false);
        if (sh > 0) p.Text(speed!, p.Tiny, p.P.Muted, new RectangleF(info.X, y + nh + vh, info.Width, sh), align, VAlign.Center, false);
    }

    private void DrawMirror(HudPainter p, HudView v, OvertakeThreat? threat)
    {
        var f = v.Frame;
        float d = p.Density, h = MirrorH * d;
        p.Need(p.Bounds.Width, h);
        p.NeedWidth(220 * d);
        var box = new RectangleF(p.Bounds.X, p.Bounds.Y, p.Bounds.Width, Math.Min(h, p.Bounds.Height));
        float frame = 5 * d, radius = box.Height * 0.42f;
        bool mySide = threat is { Alongside: true };
        var alarm = mySide ? p.P.Danger : p.P.Warn;
        double phase = p.ReducedMotion ? 0 : v.Now * 2 % 1;
        double pulse = p.ReducedMotion || p.NoFlash ? 1 : 0.5 - 0.5 * Math.Cos(phase * Math.PI * 2);
        p.Fill(box, p.Solid(p.Raised(p.P.Dark ? 0.16 : 0.1), 240), radius);
        if (threat is not null) p.Outline(box.Inflated(-0.5f, -0.5f), HudPalette.Alpha(alarm, (int)((mySide ? 230 : 150) * (0.55 + 0.45 * pulse))), 2 * d, radius);
        var glass = box.Inflated(-frame, -frame);
        float inner = Math.Max(0, radius - frame);
        p.Fill(glass, p.Solid(p.Sunken(p.P.Dark ? 0.55 : 0.2), 245), inner);
        var clip = p.ClipEnds(glass, inner, true, true);
        float infoH = MathF.Ceiling(p.LineHeight(p.Bold) + 6 * d);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "overtake.mirror", glass.Inflated(-inner * 0.35f, -3 * d), false, 0, MirrorParts, stackalloc float[] { 0, infoH }, parts);
        var view = parts[0];
        float horizon = view.Y + view.Height * 0.3f, vx = view.X + view.Width / 2;
        var road = HudPalette.Alpha(p.P.LineStrong, 120);
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        p.Line(view.X - inner * 0.35f, horizon, view.Right + inner * 0.35f, horizon, HudPalette.Alpha(p.P.LineStrong, 70));
        _road[0] = new PointF(vx - view.Width * 0.06f, horizon);
        _road[1] = new PointF(vx + view.Width * 0.06f, horizon);
        _road[2] = new PointF(vx + view.Width * 0.62f, view.Bottom + 3 * d);
        _road[3] = new PointF(vx - view.Width * 0.62f, view.Bottom + 3 * d);
        g.FillPolygon(p.Brush(HudPalette.Alpha(p.P.Text, 14)), _road);
        g.DrawLine(p.Pen(road, 1.5f * d), _road[0], _road[3]);
        g.DrawLine(p.Pen(road, 1.5f * d), _road[1], _road[2]);
        if (threat is not { } t)
        {
            g.SmoothingMode = old;
            p.Unclip(clip);
            p.Text(WhenText(v), p.Small, p.P.Faint, parts[1], HAlign.Center, VAlign.Center);
            return;
        }
        double within = Math.Max(0.1, v.Options.Number("within"));
        double k = mySide ? 1 : Math.Clamp(1 - t.Behind / within, 0.1, 1);
        float carH = (float)(view.Height * (0.3 + 0.5 * k)), carW = carH * 1.9f;
        float shift = !mySide ? 0 : t.Side == OvertakeSide.Left ? -0.32f : t.Side == OvertakeSide.Right ? 0.32f : 0;
        float cx = vx + view.Width * shift, bottom = Math.Min(view.Bottom, horizon + (view.Bottom - horizon) * (float)(0.45 + 0.55 * k));
        var body = new RectangleF(cx - carW / 2, bottom - carH, carW, carH);
        f.Session.ByCar.TryGetValue(t.Car, out var driver);
        var paint = driver is not null ? p.ClassColor(f.Session, driver.ClassId) : p.P.Muted;
        if (p.P.Dark && !p.ReducedGlow) p.Fill(body.Inflated(4 * d, 3 * d), HudPalette.Alpha(alarm, (int)(30 + 50 * pulse)), carH * 0.4f);
        var cabin = new RectangleF(body.X + carW * 0.2f, body.Y, carW * 0.6f, carH * 0.5f);
        p.Fill(cabin, HudPalette.Mix(paint, p.P.Bg, 0.25), carH * 0.18f);
        p.Fill(new RectangleF(cabin.X + carW * 0.05f, cabin.Y + carH * 0.08f, cabin.Width - carW * 0.1f, carH * 0.32f), HudPalette.Alpha(p.P.Bg, 220), carH * 0.1f);
        var lower = new RectangleF(body.X, body.Y + carH * 0.42f, carW, carH * 0.58f);
        p.Fill(lower, paint, carH * 0.2f);
        float lamp = Math.Max(2 * d, carH * 0.1f);
        p.Dot(lower.X + carW * 0.17f, lower.Y + lower.Height * 0.42f, lamp, p.P.Heading);
        p.Dot(lower.Right - carW * 0.17f, lower.Y + lower.Height * 0.42f, lamp, p.P.Heading);
        g.SmoothingMode = old;
        p.Unclip(clip);
        var info = parts[1];
        string value = Value(p, t, mySide);
        var valueFont = p.Bold;
        float vw = MathF.Ceiling(p.Measure(value, valueFont) + 2);
        p.Text(value, valueFont, mySide ? p.P.DangerText : p.P.WarnText, new RectangleF(info.Right - vw, info.Y, vw, info.Height), HAlign.Right, VAlign.Center, false);
        float right = info.Right - vw - 10 * d;
        if (Closing(v, t) is { } c)
        {
            string speed = SpeedText("+", c, v.SpeedUnits);
            float sw = MathF.Ceiling(p.Measure(speed, p.SmallBold) + 2);
            if (right - info.X - sw >= 60 * d)
            {
                p.Text(speed, p.SmallBold, p.P.Muted, new RectangleF(right - sw, info.Y, sw, info.Height), HAlign.Right, VAlign.Center, false);
                right -= sw + 10 * d;
            }
        }
        if (right - info.X > 30 * d) DriverLine(p, f, t.Car, new RectangleF(info.X, info.Y, right - info.X, info.Height), p.Bold, false);
    }
}
