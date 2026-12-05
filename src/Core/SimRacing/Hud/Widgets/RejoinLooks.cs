using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class RejoinWidget
{
    private const double ReadySeconds = 2;
    private static readonly string[] LightParts = { "light", "info" };
    private static readonly string[] LaneParts = { "lane", "say" };
    private readonly float[] _laneLabelTop = new float[1];

    internal static int LightState(bool go, double wait) => go ? 2 : wait <= ReadySeconds ? 1 : 0;

    private static string GoIn(double wait) => PooledText.Number("GO IN ", wait, "0.0", Inv);

    private static string GoInSeconds(double wait) => PooledText.Number("Go in ", wait, "0.0", Inv, SecondsUnit);

    private void DrawLight(HudPainter p, HudView v, double needed)
    {
        float d = p.Density, gap = 10 * d;
        Header(p, "Rejoin");
        var area = p.HeaderBody();
        float lamp = 30 * d, lampGap = 6 * d, pad = 7 * d;
        float housingH = pad * 2 + lamp * 3 + lampGap * 2;
        p.NeedBelow(area, housingH);
        float scale = Math.Min(1, area.Height / housingH);
        lamp *= scale;
        lampGap *= scale;
        pad *= scale;
        housingH = pad * 2 + lamp * 3 + lampGap * 2;
        float housingW = lamp + pad * 2;
        int state = LightState(_plan.Go, _plan.Wait);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "rejoin.light", area, true, gap, LightParts, stackalloc float[] { housingW, 0 }, parts);
        var housing = new RectangleF(parts[0].X, area.Y + (area.Height - housingH) / 2, housingW, housingH);
        p.Fill(housing, p.Solid(p.Sunken(0.5), 245), p.CornerRadius(8));
        p.Outline(housing.Inflated(-0.5f, -0.5f), p.P.LineStrong, 1, p.CornerRadius(8));
        for (int i = 0; i < 3; i++)
        {
            var hue = i == 0 ? p.P.Danger : i == 1 ? p.P.Warn : p.P.Good;
            float cx = housing.X + housing.Width / 2, cy = housing.Y + pad + lamp / 2 + i * (lamp + lampGap);
            bool on = i == state;
            if (on && p.P.Dark && !p.ReducedGlow) p.Dot(cx, cy, lamp / 2 + 5 * d, HudPalette.Alpha(hue, 70));
            p.Dot(cx, cy, lamp / 2, on ? hue : HudPalette.Alpha(hue, p.P.Dark ? 46 : 60));
            if (on) p.Dot(cx - lamp * 0.14f, cy - lamp * 0.14f, lamp * 0.14f, HudPalette.Alpha(HudPalette.On(hue), 90));
        }
        var info = parts[1];
        if (info.Width < 60 * d) return;
        var stateInk = state == 2 ? p.P.GoodText : state == 1 ? p.P.WarnText : p.P.DangerText;
        string word = state == 2 ? "GO" : state == 1 ? "GET READY" : "WAIT";
        float wordPx = 30f, wordH = p.DisplaySize("0", wordPx).Height;
        float ww = p.DisplaySize(word, wordPx).Width;
        if (ww > info.Width && ww > 0) { wordPx *= info.Width / ww; wordH = p.DisplaySize("0", wordPx).Height; }
        bool goIn = v.Options.Bool("goIn") && !_plan.Go;
        var mid = p.Font(16f, true);
        float midH = goIn ? p.LineHeight(mid) + 4 * d : 0, nextH = p.LineHeight(p.Small) + 4 * d;
        float block = wordH + midH + 6 * d + nextH;
        float y = info.Y + Math.Max(0, (info.Height - block) / 2);
        p.Display(word, wordPx, stateInk, new RectangleF(info.X, y, info.Width, wordH), HAlign.Left, VAlign.Bottom);
        y += wordH + 4 * d;
        if (goIn)
        {
            p.Text(GoInSeconds(_plan.Wait), mid, p.P.Heading, new RectangleF(info.X, y, info.Width, p.LineHeight(mid)), HAlign.Left, VAlign.Center, false);
            y += midH;
        }
        y += 2 * d;
        _say.Clear();
        if (_count == 0) Part(NoneComing, p.Small, p.P.Muted);
        else
        {
            Part(_plan.Go ? "Next car" : "Next:", p.Small, p.P.Muted);
            Part(_rows[0].Number, p.SmallBold, p.P.Heading);
            Part("reaches you in", p.Small, p.P.Muted);
            Part(Seconds(_rows[0].Time), p.SmallBold, _rows[0].Time < needed ? p.P.WarnText : p.P.Heading);
        }
        Words(p, new RectangleF(info.X, y, info.Width, nextH));
    }

    private void Words(HudPainter p, RectangleF r)
    {
        float x = r.X, space = Math.Max(1, p.Measure("x x", p.Small) - p.Measure("xx", p.Small));
        for (int i = 0; i < _say.Count; i++)
        {
            var (text, font, color) = _say[i];
            float w = p.Measure(text, font), room = r.Right - x;
            if (room <= 2) break;
            p.Text(text, font, color, new RectangleF(x, r.Y, Math.Min(w + 2, room), r.Height), HAlign.Left, VAlign.Center, w > room);
            x += w + space;
        }
    }

    private void DrawLane(HudPainter p, HudView v, double needed)
    {
        float d = p.Density, gap = 6 * d;
        var area = p.Header("Coming up behind");
        if (_plan.Go) Chip(p, "Clear", p.P.GoodSoft, p.P.GoodText);
        else Chip(p, v.Options.Bool("goIn") ? GoInSeconds(_plan.Wait) : "Hold", p.P.WarnSoft, p.P.WarnText);
        float sayH = p.LineHeight(p.Small) + 10 * d, laneH = 150 * d;
        bool advice = v.Options.Bool("advice");
        p.NeedBelow(area, laneH + (advice ? gap + sayH : 0));
        bool say = advice && area.Height >= 90 * d + gap + sayH;
        laneH = say ? area.Height - gap - sayH : area.Height;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "rejoin.lane", area, false, gap, LaneParts, stackalloc float[] { Math.Max(laneH, float.Epsilon), say ? sayH : -1 }, parts);
        var box = new RectangleF(area.X, parts[0].Y, area.Width, laneH);
        float roadW = Math.Min(34 * d, box.Width * 0.2f), scaleW = v.Options.Bool("scaleLabels") ? 34 * d : 4 * d;
        var road = new RectangleF(box.X + scaleW, box.Y + 4 * d, roadW, box.Height - 8 * d);
        float youR = 7 * d, carR = 6 * d;
        float youY = road.Bottom - youR - 2 * d, farY = road.Y + carR + 2 * d;
        double span = 10;
        if (_count > 0) span = Math.Clamp(Math.Max(span, Math.Ceiling(_rows[Math.Min(_count, 4) - 1].Time / 2 + 0.5) * 2), 10, Lookahead);
        float Y(double t) => youY - (float)(Math.Min(t, span) / span) * (youY - farY);
        p.Fill(road, HudPalette.Alpha(p.P.LineStrong, 120), p.CornerRadius(4));
        float cx = road.X + road.Width / 2;
        for (float dy = road.Y + 4 * d; dy < road.Bottom - 8 * d; dy += 12 * d)
            p.Fill(new RectangleF(cx - d, dy, 2 * d, 6 * d), HudPalette.Alpha(p.P.Text, 40));
        float gy1 = Y(_plan.Wait), gy2 = _plan.ClearFor is { } cf ? Y(_plan.Wait + cf) : road.Y;
        if (_count == 0) gy2 = road.Y;
        var safe = RectangleF.FromLTRB(road.X - 3 * d, Math.Min(gy1, gy2), road.Right + 3 * d, Math.Max(gy1, gy2) - (_plan.Go ? youR + 3 * d : carR + 2 * d));
        if (safe.Height > 6 * d)
        {
            p.Fill(safe, HudPalette.Alpha(p.P.Good, 64), p.CornerRadius(3));
            string text = _plan.ClearFor is { } c2 ? PooledText.Concat(Seconds(c2), " gap") : _count == 0 ? "Clear" : "Gap";
            float lw = p.Measure(text, p.SmallBold) + 2, lh = p.LineHeight(p.SmallBold);
            float ly = Math.Clamp(safe.Y + safe.Height / 2 - lh / 2, box.Y, box.Bottom - lh);
            if (box.Right - lw - 4 * d > road.Right + 60 * d)
                p.Text(text, p.SmallBold, p.P.GoodText, new RectangleF(box.Right - lw - 2 * d, ly, lw, lh), HAlign.Right, VAlign.Center, false);
        }
        var tiny = p.Tiny;
        float th = p.LineHeight(tiny);
        if (v.Options.Bool("scaleLabels"))
        {
            double step = span <= 10 ? 2 : span <= 20 ? 5 : 10;
            for (double t = step; t <= span + 1e-6; t += step)
                p.Text(PooledText.Number("", t, "0", Inv, SecondsUnit), tiny, p.P.Faint, new RectangleF(box.X, Y(t) - th / 2, scaleW - 4 * d, th), HAlign.Right, VAlign.Center, false);
        }
        if (p.P.Dark) p.Dot(cx, youY, youR + 4 * d, HudPalette.Alpha(p.P.Player, 60));
        p.Dot(cx, youY, youR + 1.5f * d, p.P.Heading);
        p.Dot(cx, youY, youR, p.P.Player);
        float textX = road.Right + 10 * d, rowH = p.LineHeight(p.SmallBold);
        p.Text(p.LabelText("You"), p.Label, p.P.AccentText, new RectangleF(textX, youY - th / 2, Math.Max(0, box.Right - textX), th), HAlign.Left, VAlign.Center, false);
        _laneLabelTop[0] = youY - th / 2 - 2 * d;
        for (int i = 0; i < _count; i++)
        {
            ref var row = ref _rows[i];
            if (row.Time > span) break;
            float y = Y(row.Time);
            bool close = i == 0 && row.Time < needed / 2;
            if (row.Time < 2 && p.P.Dark) p.Dot(cx, y, carR + 5 * d, HudPalette.Alpha(row.Color, 70));
            p.Dot(cx, y, carR + 1.5f * d, p.P.Bg);
            p.Dot(cx, y, carR, row.Color);
            float top = Math.Min(y - rowH / 2, _laneLabelTop[0] - rowH);
            if (top < box.Y) continue;
            float x = textX;
            float pw = p.Measure(row.Class, p.SmallBold) + 12 * d, ph = rowH;
            if (x + pw > box.Right) continue;
            p.Pill(new RectangleF(x, top, pw, ph), row.Class, row.Color, p.SmallBold);
            x += pw + 6 * d;
            float nw = p.Measure(row.Number, p.SmallBold) + 2;
            if (x + nw <= box.Right)
            {
                p.Text(row.Number, p.SmallBold, p.P.Heading, new RectangleF(x, top, nw, rowH), HAlign.Left, VAlign.Center, false);
                x += nw + 6 * d;
            }
            string secs = Seconds(row.Time);
            float sw = p.Measure(secs, p.SmallBold) + 2;
            if (x + sw <= box.Right)
                p.Text(secs, p.SmallBold, close ? p.P.DangerText : TimeColor(p, i, needed), new RectangleF(box.Right - sw, top, sw, rowH), HAlign.Right, VAlign.Center, false);
            if (Math.Abs(top + rowH / 2 - y) > 2 * d) p.Line(road.Right + 2 * d, y, textX - 2 * d, top + rowH / 2, HudPalette.Alpha(row.Color, 140), d);
            _laneLabelTop[0] = top - 2 * d;
        }
        if (!say) return;
        var sayBox = parts[1];
        p.Line(area.X - 2 * d, MathF.Round(sayBox.Y) + 0.5f, area.Right + 2 * d, MathF.Round(sayBox.Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        Say(p, new RectangleF(sayBox.X + 2 * d, sayBox.Y + 2 * d, sayBox.Width - 2 * d, sayBox.Height - 2 * d), true);
    }
}
