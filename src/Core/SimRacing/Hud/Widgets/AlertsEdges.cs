using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class AlertsWidget
{
    private static readonly string[] BannerParts = { "top", "others" };
    private static readonly string[] IconParts = { "icons", "caption" };
    private static readonly string[] GlowParts = { "title", "detail" };
    private const int GlowSteps = 8;

    private int RepeatCount(HudAlert a)
    {
        int at = _merged.IndexOf(a);
        return at >= 0 ? _repeats[at] : 1;
    }

    private float BannerHeight(HudPainter p) => MathF.Ceiling(Math.Max(26 * p.Density, p.LineHeight(p.Font(15f, true))) + 12 * p.Density + _bar * p.Density);

    private float TagWidth(HudPainter p, HudAlert a, Font font)
    {
        float d = p.Density;
        string title = Repeats(a) is { } more ? PooledText.Concat(a.Title, " ", more) : a.Title;
        return 9 * d + 6 * d + 6 * d + p.Measure(title, font) + 9 * d;
    }

    private float OthersWidth(HudPainter p, IReadOnlyList<HudAlert> list, int max, float limit)
    {
        var font = p.Font(11.5f, true);
        float w = 0, gap = 5 * p.Density;
        for (int i = 1; i < list.Count && i < max; i++)
        {
            float cw = TagWidth(p, list[i], font) + (w > 0 ? gap : 0);
            if (w + cw > limit) break;
            w += cw;
        }
        return w;
    }

    private void DrawBanner(HudPainter p, HudView v, IReadOnlyList<HudAlert> list, int max)
    {
        float d = p.Density, h = BannerHeight(p);
        p.Need(p.Bounds.Width, h);
        p.NeedWidth(220 * d);
        if (list.Count == 0 && !p.IsPreview) return;
        var strip = new RectangleF(0, 0, p.Bounds.Width, Math.Min(h, p.Bounds.Height));
        p.Panel(strip);
        float bar = _bar * d;
        var body = new RectangleF(strip.X, strip.Y, strip.Width, strip.Height - bar);
        if (list.Count == 0)
        {
            p.Text("Alerts show here", DetailFont(p), p.P.Faint, body.Inflated(-14 * d, 0), HAlign.Left, VAlign.Center);
            return;
        }
        var top = list[0];
        var (edge, text) = Level(p, top);
        _fade = Entrance(p, v, top);
        p.Gradient(new RectangleF(body.X, body.Y, body.Width * 0.6f, body.Height), F(HudPalette.Alpha(edge, p.P.Night ? 30 : 64)), F(HudPalette.Alpha(edge, 0)));
        Stripe(p, body, edge, 5 * d, top.Sticky ? Pulse(p, v, top) : 1);
        var inner = RectangleF.FromLTRB(body.X + 15 * d, body.Y, body.Right - 10 * d, body.Bottom);
        float othersW = max > 1 ? OthersWidth(p, list, max, inner.Width * 0.45f) : 0;
        int hidden = Math.Min(list.Count, max) - 1;
        var countFont = p.Font(11.5f, true);
        string count = hidden > 0 ? PooledText.Number("+", hidden) : "";
        bool counted = othersW <= 0 && hidden > 0;
        if (counted) othersW = p.Measure(count, countFont) + 16 * d;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "alerts.banner", inner, true, 12 * d, BannerParts, stackalloc float[] { 0, othersW > 0 ? othersW : -1 }, parts);
        BannerTop(p, parts[0], top, edge, text);
        if (counted) BannerCount(p, parts[1], list[1], count, countFont);
        else if (othersW > 0) DrawTags(p, v, parts[1], list, max);
        if (_timeLeft)
        {
            _fade = Entrance(p, v, top);
            var tb = new RectangleF(strip.X, body.Bottom, strip.Width, bar);
            p.Fill(tb, F(HudPalette.Alpha(p.P.Heading, 18)));
            if (Remaining(v, top) is { } left) p.Fill(new RectangleF(tb.X, tb.Y, tb.Width * (float)left, tb.Height), F(edge));
            else p.Fill(tb, F(HudPalette.Alpha(edge, 150)));
        }
        _fade = 1;
    }

    private void BannerCount(HudPainter p, RectangleF r, HudAlert next, string count, Font font)
    {
        float d = p.Density, ch = 22 * d;
        var (c, _) = Level(p, next);
        var box = new RectangleF(r.Right - (p.Measure(count, font) + 16 * d), r.Y + (r.Height - ch) / 2, p.Measure(count, font) + 16 * d, ch);
        p.Fill(box, F(HudPalette.Alpha(c, p.P.Dark ? 46 : 38)), Round(p, 5));
        p.Text(count, font, F(HudPalette.Mix(c, p.P.Heading, 0.45)), box, HAlign.Center, VAlign.Center, false);
    }

    private void BannerTop(HudPainter p, RectangleF r, HudAlert a, Color edge, Color text)
    {
        float d = p.Density, icon = 18 * d;
        if (r.Width < icon + 40 * d) return;
        AlertIcons.Group(p, a, new RectangleF(r.X, r.Y + (r.Height - icon) / 2, icon, icon), F(edge), 2.2f);
        float x = r.X + icon + 9 * d, right = r.Right;
        if (Repeats(a) is { } times)
        {
            float tw = p.Measure(times, p.Bold) + 2;
            if (right - tw - 8 * d - x >= 60 * d)
            {
                p.Text(times, p.Bold, F(text), new RectangleF(right - tw, r.Y, tw, r.Height), HAlign.Right, VAlign.Center, false);
                right -= tw + 8 * d;
            }
        }
        var title = p.Font(15f, true);
        float titleW = Math.Min(Math.Max(0, right - x), p.Measure(a.Title, title) + 2);
        p.Text(a.Title, title, F(p.P.Heading), new RectangleF(x, r.Y, titleW, r.Height), HAlign.Left, VAlign.Center);
        x += titleW + 10 * d;
        if (a.Detail is { Length: > 0 } detail && right - x >= 60 * d)
            p.Text(detail, DetailFont(p), F(p.P.Muted), new RectangleF(x, r.Y, right - x, r.Height), HAlign.Left, VAlign.Center);
    }

    private void DrawGlow(HudPainter p, HudView v, IReadOnlyList<HudAlert> list)
    {
        float d = p.Density;
        p.Need(p.Bounds.Width, Math.Max((float)v.Config.H, (float)v.Def.MinH));
        var r = new RectangleF(0, 0, p.Bounds.Width, p.Bounds.Height);
        HudAlert? big = null;
        int more = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Level is not (AlertLevel.Critical or AlertLevel.Warning)) continue;
            if (big is null) big = list[i];
            else more++;
        }
        if (big is null && p.IsPreview && list.Count > 0) big = list[0];
        if (big is null)
        {
            if (!p.IsPreview) return;
            AlertIcons.Dashed(p, r.Inflated(-1, -1), p.P.LineStrong, Round(p, 6));
            p.Text("Edges glow for warnings and critical alerts", p.Small, p.P.Faint, r, HAlign.Center, VAlign.Center);
            return;
        }
        var (edge, _) = Level(p, big);
        _fade = Entrance(p, v, big) * (big.Sticky ? Pulse(p, v, big) : 1);
        float k = big.Level == AlertLevel.Critical ? 1f : 0.72f;
        float band = Math.Max(4 * d, Math.Min(28 * d, Math.Min(r.Width, r.Height) / 4)), step = band / GlowSteps;
        for (int i = 0; i < GlowSteps; i++)
        {
            float t = 1 - i / (float)GlowSteps, inset = i * step + step / 2;
            int alpha = (int)(255 * k * t * t * (p.P.Night ? 0.6f : 0.9f));
            p.Outline(r.Inflated(-inset, -inset), F(HudPalette.Alpha(edge, alpha)), step + 0.5f);
        }
        var font = p.Font(11.5f, true);
        string title = more > 0 ? PooledText.Number(PooledText.Concat(big.Title, " +"), more) : big.Title;
        string detail = big.Detail is { Length: > 0 } dt ? dt : "";
        float tw = p.Measure(title, font) + 16 * d, mw = detail.Length > 0 ? p.Measure(detail, font) + 14 * d : -1, th = MathF.Ceiling(p.LineHeight(font) + 4 * d);
        float gap = 4 * d, room = r.Width - band * 2;
        if (mw > 0 && tw + gap + mw > room) mw = -1;
        float total = tw + (mw > 0 ? mw + gap : 0);
        if (total <= room)
        {
            Span<RectangleF> parts = stackalloc RectangleF[2];
            p.Arrange(v, "alerts.glow", new RectangleF(r.X + (r.Width - total) / 2, r.Y, total, th), true, gap, GlowParts, stackalloc float[] { tw, mw }, parts);
            p.Fill(parts[0], F(edge), Round(p, 4));
            p.Text(title, font, F(HudPalette.On(edge)), parts[0], HAlign.Center, VAlign.Center, false);
            if (mw > 0)
            {
                p.Fill(parts[1], F(p.Solid(p.PanelColor, 230)), Round(p, 4));
                p.Text(detail, font, F(HudPalette.Mix(edge, p.P.Heading, 0.4)), parts[1], HAlign.Center, VAlign.Center, false);
            }
        }
        _fade = 1;
    }

    private void DrawIcons(HudPainter p, HudView v, IReadOnlyList<HudAlert> list, int max)
    {
        float d = p.Density, tile = 36 * d, gap = 9 * d, pad = 6 * d, lift = 6 * d;
        var capFont = p.Font(12.5f, true);
        float capH = MathF.Ceiling(p.LineHeight(capFont) + 4 * d), rowH = tile + lift;
        float natural = pad * 2 + rowH + capH;
        p.Need(p.Bounds.Width, natural);
        if (list.Count == 0 && !p.IsPreview) return;
        p.Panel(new RectangleF(0, 0, p.Bounds.Width, Math.Min(p.Bounds.Height, natural)));
        var area = new RectangleF(pad, pad, p.Bounds.Width - 2 * pad, Math.Min(p.Bounds.Height, natural) - 2 * pad);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "alerts.icons", area, false, 0, IconParts, stackalloc float[] { rowH, capH }, parts);
        var row = parts[0];
        if (list.Count == 0)
        {
            for (int i = 0; i < 3; i++)
            {
                float qx = row.X + i * (tile + gap) + tile / 2, qy = row.Y + lift + tile / 2;
                p.G.DrawEllipse(p.Pen(p.P.LineStrong, 1), qx - tile / 2 + 1, qy - tile / 2 + 1, tile - 2, tile - 2);
            }
            p.Text("Alerts show here", p.Small, p.P.Faint, parts[1], HAlign.Left, VAlign.Center);
            return;
        }
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = row.X, cy = row.Y + lift + tile / 2;
        var badgeFont = p.Font(10.5f, true);
        for (int i = 0; i < list.Count && i < max; i++)
        {
            if (x + tile > row.Right + 0.5f) break;
            var a = list[i];
            var (edge, _) = Level(p, a);
            _fade = Entrance(p, v, a);
            float cx = x + tile / 2, rad = tile / 2;
            p.Dot(cx, cy, rad, F(Tint(p, edge, TintOf(p, a.Level) + 0.1)));
            float ring = 2.5f * d;
            var ringBox = new RectangleF(cx - rad + ring / 2, cy - rad + ring / 2, tile - ring, tile - ring);
            if (_timeLeft && Remaining(v, a) is { } left)
            {
                g.DrawEllipse(p.Pen(F(HudPalette.Alpha(edge, 60)), ring), ringBox);
                if (left > 0.01) g.DrawArc(p.Pen(F(edge), ring), ringBox, -90, (float)(360 * left));
            }
            else g.DrawEllipse(p.Pen(F(HudPalette.Alpha(edge, (int)(255 * (a.Sticky ? Pulse(p, v, a) : 1)))), ring), ringBox);
            float icon = tile * 0.54f;
            AlertIcons.Group(p, a, new RectangleF(cx - icon / 2, cy - icon / 2, icon, icon), F(edge), 2.2f);
            int count = _repeatCount ? RepeatCount(a) : 1;
            if (count > 1)
            {
                string n = PooledText.Number("", count);
                float bh = MathF.Ceiling(p.LineHeight(badgeFont) + 1 * d), bw = Math.Max(bh, p.Measure(n, badgeFont) + 8 * d);
                var badge = new RectangleF(cx + rad * 0.72f - bw / 2, cy - rad - lift + 1, bw, bh);
                p.Fill(badge, F(p.P.Bg), bh / 2 + 1);
                p.Fill(badge.Inflated(-1, -1), F(edge), bh / 2);
                p.Text(n, badgeFont, F(HudPalette.On(edge)), badge, HAlign.Center, VAlign.Center, false);
            }
            x += tile + gap;
        }
        g.SmoothingMode = old;
        var top = list[0];
        _fade = Entrance(p, v, top);
        var cap = parts[1];
        float titleW = Math.Min(cap.Width, p.Measure(top.Title, capFont) + 2);
        p.Text(top.Title, capFont, F(p.P.Heading), new RectangleF(cap.X, cap.Y, titleW, cap.Height), HAlign.Left, VAlign.Center);
        if (top.Detail is { Length: > 0 } detail && cap.Width - titleW - 8 * d >= 50 * d)
            p.Text(detail, p.Small, F(p.P.Muted), RectangleF.FromLTRB(cap.X + titleW + 8 * d, cap.Y, cap.Right, cap.Bottom), HAlign.Left, VAlign.Center);
        _fade = 1;
    }
}

internal static partial class AlertIcons
{
    private static readonly PointF[] Drop = { new(12, 3), new(16.5f, 10), new(18.5f, 14.5f), new(17, 18.5f), new(12, 21), new(7, 18.5f), new(5.5f, 14.5f), new(7.5f, 10) };
    private static readonly PointF[] FlagCloth = { new(6.5f, 4), new(18.5f, 4), new(15.5f, 8.5f), new(18.5f, 13), new(6.5f, 13) };
    private static readonly PointF[] ChevronTop = { new(6, 12.5f), new(12, 6.5f), new(18, 12.5f) };
    private static readonly PointF[] ChevronLow = { new(6, 18.5f), new(12, 12.5f), new(18, 18.5f) };
    private static readonly PointF[] Cloud = { new(7, 18), new(4.5f, 16), new(4.5f, 13), new(7, 11), new(9.5f, 7.5f), new(13.5f, 6.5f), new(17, 8.5f), new(18, 11.5f), new(20, 13), new(20, 16.5f), new(18, 18) };

    public static void Group(HudPainter p, HudAlert a, RectangleF box, Color c, float stroke)
    {
        string id = a.Id;
        int kind = id.StartsWith("fuel.", StringComparison.Ordinal) || id == "weather.rain" ? 1
            : id.StartsWith("pit.", StringComparison.Ordinal) || id == "stint.limit" ? 2
            : id.StartsWith("traffic.", StringComparison.Ordinal) || id == "side.car" ? 3
            : id.StartsWith("flag.", StringComparison.Ordinal) || id.StartsWith("incident", StringComparison.Ordinal) ? 4
            : id.StartsWith("lap.", StringComparison.Ordinal) || id is "pace.drop" or "position.change" or "track.limits" ? 5
            : id.StartsWith("weather.", StringComparison.Ordinal) ? 6
            : 0;
        if (kind == 0)
        {
            Level(p, a.Level, box, c, stroke);
            return;
        }
        var g = p.G;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 24f, box.Height / 24f);
        var pen = p.Pen(c, stroke);
        switch (kind)
        {
            case 1:
                g.DrawPolygon(pen, Drop);
                break;
            case 2:
                g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                g.DrawLine(pen, 12, 12, 12, 7.5f);
                g.DrawLine(pen, 12, 12, 15.5f, 14);
                break;
            case 3:
                g.DrawLines(pen, ChevronTop);
                g.DrawLines(pen, ChevronLow);
                break;
            case 4:
                g.DrawLine(pen, 6.5f, 3, 6.5f, 21);
                g.DrawPolygon(pen, FlagCloth);
                break;
            case 5:
                g.DrawEllipse(pen, 4.5f, 6, 15, 15);
                g.DrawLine(pen, 10, 3, 14, 3);
                g.DrawLine(pen, 12, 3, 12, 6);
                g.DrawLine(pen, 12, 13.5f, 12, 9.5f);
                break;
            default:
                g.DrawPolygon(pen, Cloud);
                break;
        }
        g.Restore(state);
    }
}
