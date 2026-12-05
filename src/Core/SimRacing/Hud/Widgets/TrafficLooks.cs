using System.Drawing;
using System.Drawing.Drawing2D;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class TrafficWidget
{
    private static readonly string[] RearParts = { "strip", "next" };
    private static readonly string[] ChevronBlocks = { "hero", "list" };
    private static readonly string[] ChevronParts = { "mark", "name", "when" };
    private readonly PointF[] _chev = new PointF[3];

    private string? CornerAt(HudView v, double seconds, double? myLap)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (!v.Race.Turns.HasTurns || myLap is not { } lap || seconds > lap || (uint)me >= TelemetryFrame.MaxCars) return null;
        double est = f.HasCarEstTime ? f.CarEstTime[me] : 0;
        return Overtake.CatchPct(f.CarLapDistPct[me], est, lap, seconds, v.Race.Profile) is { } pct ? v.Race.Turns.Where(pct, true) : null;
    }

    private static float RearStripHeight(HudPainter p, bool corner) =>
        MathF.Ceiling(16 * p.Density + 6 * p.Density + 10 * p.Density + 4 * p.Density + p.LineHeight(p.SmallBold) + (corner ? p.LineHeight(p.Tiny) : 0) + 2 * p.Density);

    private static float RearLineHeight(HudPainter p) => MathF.Ceiling(p.LineHeight(p.Small) + 8 * p.Density);

    private static float RearHeight(HudPainter p, HudView v) =>
        RearStripHeight(p, v.Options.Bool("corner")) + (v.Options.Bool("hero") ? RearLineHeight(p) : 0);

    private void DrawRear(HudPainter p, HudView v, TelemetryFrame f, RectangleF area, double window, int? next)
    {
        float d = p.Density;
        bool corner = v.Options.Bool("corner");
        foreach (var (car, _) in _shown) _motion.Show(car, 0);
        _motion.End();
        float stripH = RearStripHeight(p, corner), lineH = RearLineHeight(p);
        bool line = v.Options.Bool("hero") && area.Height >= stripH + lineH - 1;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "traffic.rear", area, false, 0, RearParts, stackalloc float[] { stripH, line ? lineH : -1 }, parts);
        var strip = parts[0];
        double most = 0;
        int behind = 0, first = -1;
        foreach (var (car, gap) in _shown)
        {
            if (gap >= 0) continue;
            behind++;
            if (first < 0 || Key(car, gap) < Key(first, _gap[first])) first = car;
            if (_meet[car] is { } t && t < MeetWithin) most = Math.Max(most, t);
        }
        double span = most <= 20 ? 20 : most <= 40 ? 40 : most <= 60 ? 60 : MeetWithin;
        float ay = strip.Y + 16 * d + 6 * d + 5 * d, left = strip.X + 4 * d, youX = strip.Right - 10 * d, end = youX - 18 * d;
        p.Gradient(new RectangleF(left, ay - 2 * d, youX - left, 4 * d), HudPalette.Alpha(p.P.LineStrong, 70), HudPalette.Alpha(p.P.Warn, 110), 2 * d);
        for (int k = 1; k < 4; k++)
        {
            float x = At(span * k / 4, span, left, end);
            p.Fill(new RectangleF(x, ay + 3 * d, 1, 4 * d), p.P.LineStrong);
        }
        if (p.P.Dark) p.Dot(youX, ay, 9 * d, HudPalette.Alpha(p.P.Player, 60));
        p.Dot(youX, ay, 6.5f * d, p.P.Heading);
        p.Dot(youX, ay, 5 * d, p.P.Player);
        _placed.Clear();
        var pillFont = p.Font(10, true);
        float secsY = ay + 5 * d + 4 * d, secsH = p.LineHeight(p.SmallBold), tinyH = p.LineHeight(p.Tiny);
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            if (!_motion.Visible(car, out _, out float a) || _gap[car] >= 0) continue;
            float x;
            if (IsNow(car)) x = youX - 13 * d;
            else if (_meet[car] is { } t && t < MeetWithin) x = At(t, span, left, end);
            else continue;
            var color = ClassColor(p, f, car);
            bool hot = IsNow(car) || _meet[car] is < 6;
            if (hot && p.P.Dark) p.Dot(x, ay, 9 * d, Faded(HudPalette.Alpha(color, 70), a));
            Arrowhead(p, x, ay, 7 * d, Faded(color, a));
            string label = f.Session.ByCar.GetValueOrDefault(car)?.ClassLabel ?? "";
            string secs = IsNow(car) ? p.LabelText("Now") : PooledText.Concat(Secs(_meet[car]!.Value), Seconds);
            float pw = p.Measure(label, pillFont) + 10 * d, sw = p.Measure(secs, p.SmallBold) + 2;
            float wide = Math.Max(pw, sw);
            var slot = new RectangleF(x - wide / 2, strip.Y, wide, strip.Height);
            bool free = true;
            foreach (var taken in _placed) if (taken.IntersectsWith(slot.Inflated(2 * d, 0))) free = false;
            if (!free) continue;
            _placed.Add(slot);
            if (label.Length > 0) p.Pill(new RectangleF(x - pw / 2, strip.Y, pw, 16 * d), label, Faded(color, a), pillFont, Faded(HudPalette.On(color), a));
            p.Text(secs, p.SmallBold, Faded(hot ? p.P.WarnText : p.P.Heading, a), new RectangleF(x - sw / 2, secsY, sw, secsH), HAlign.Center, VAlign.Center, false);
            if (corner && _corner[car] is { } turn)
            {
                float tw = p.Measure(turn, p.Tiny) + 2;
                p.Text(turn, p.Tiny, Faded(p.P.Muted, a), new RectangleF(x - tw / 2, secsY + secsH, tw, tinyH), HAlign.Center, VAlign.Center, false);
            }
        }
        if (behind == 0) p.Text(PooledText.Number("Nothing closing behind within ", window, "0.#", Inv, Seconds), p.Small, p.P.Faint, new RectangleF(left, strip.Y, end - left, 16 * d), HAlign.Center);
        if (!line) return;
        var say = parts[1];
        p.Line(area.X - 4 * d, MathF.Round(say.Y) + 0.5f, area.Right + 4 * d, MathF.Round(say.Y) + 0.5f, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        var text = RectangleF.FromLTRB(say.X, say.Y + 2 * d, say.Right, say.Bottom);
        if (first < 0)
        {
            p.Text(PooledText.Number("Clear behind for ", window, "0.#", Inv, Seconds), p.Small, p.P.Muted, text);
            return;
        }
        var pill = PillBox(text.X, text.Y, text.Height, d);
        ClassPill(p, f, pill, first, 1);
        string when = IsNow(first) ? "passing you now"
            : _meet[first] is { } m && m < MeetWithin ? PooledText.Concat("reaches you in ", Secs(m), Seconds) : "closing";
        if (_corner[first] is { } at && !IsNow(first)) when = PooledText.Concat(when, " · at ", at);
        float nx = pill.Right + 6 * d;
        string name = NameOf(f, first);
        float nw = Math.Min(p.Measure(name, p.SmallBold) + 2, Math.Max(0, (text.Right - nx) * 0.45f));
        p.Text(name, p.SmallBold, p.P.Heading, new RectangleF(nx, text.Y, nw, text.Height));
        p.Text(when, p.Small, first == next ? p.P.WarnText : p.P.Muted, RectangleF.FromLTRB(nx + nw + 6 * d, text.Y, text.Right, text.Bottom));
    }

    private void Arrowhead(HudPainter p, float x, float y, float size, Color c)
    {
        _chev[0] = new PointF(x - size * 0.6f, y - size * 0.75f);
        _chev[1] = new PointF(x + size * 0.6f, y);
        _chev[2] = new PointF(x - size * 0.6f, y + size * 0.75f);
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPolygon(p.Brush(c), _chev);
        g.SmoothingMode = old;
    }

    private static float ChevronRowHeight(HudPainter p) => MathF.Ceiling(32 * p.Density);

    private static float ChevronsHeight(HudPainter p, HudView v) =>
        (v.Options.Bool("hero") ? HeroHeight(p) : 0) + ChevronRowHeight(p) * v.Options.Int("max") + 4 * p.Density;

    private void Chevron(HudPainter p, float cx, float cy, float w, float h, bool up, Color c, float stroke)
    {
        float k = up ? -1 : 1;
        _chev[0] = new PointF(cx - w / 2, cy - k * h / 2);
        _chev[1] = new PointF(cx, cy + k * h / 2);
        _chev[2] = new PointF(cx + w / 2, cy - k * h / 2);
        p.G.DrawLines(p.Pen(c, stroke), _chev);
    }

    private void DrawChevrons(HudPainter p, HudView v, TelemetryFrame f, RectangleF area, double window, int? next)
    {
        float d = p.Density, rowH = ChevronRowHeight(p), heroH = v.Options.Bool("hero") ? HeroHeight(p) : 0;
        bool hero = heroH > 0 && area.Height >= heroH + rowH;
        Span<RectangleF> blocks = stackalloc RectangleF[2];
        p.Arrange(v, "traffic.chevrons.parts", area, false, 0, ChevronBlocks, stackalloc float[] { hero ? heroH : -1, 0 }, blocks);
        if (hero)
        {
            DrawHero(p, f, blocks[0], window, next);
            float sy = MathF.Round(blocks[0].Y > blocks[1].Y ? blocks[0].Y : blocks[0].Bottom) + 0.5f;
            p.Line(area.X - 4 * d, sy, area.Right + 4 * d, sy, HudPalette.Alpha(p.P.LineStrong, 140), 1);
        }
        var list = hero ? blocks[1] : area;
        int fits = Math.Max(1, (int)((list.Height + 2 * d) / rowH));
        if (_shown.Count > fits) _shown.RemoveRange(fits, _shown.Count - fits);
        float top = list.Y + 2 * d;
        for (int i = 0; i < _shown.Count; i++) _motion.Show(_shown[i].Car, top + i * rowH);
        _motion.End();
        bool corner = v.Options.Bool("corner"), highlight = v.Options.Bool("highlight");
        Span<RectangleF> cols = stackalloc RectangleF[3];
        p.Arrange(v, "traffic.chevrons", RectangleF.FromLTRB(list.X, list.Y, list.Right - 2 * d, list.Bottom), true, 8 * d, ChevronParts, stackalloc float[] { 34 * d, 0, (corner ? 110 : 70) * d }, cols);
        if (_shown.Count == 0)
        {
            p.Text(PooledText.Number("Clear for ", window, "0.#", Inv, Seconds), p.Small, p.P.Muted, new RectangleF(list.X, top, list.Width, rowH), HAlign.Center);
            return;
        }
        var g = p.G;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float h = rowH - 2 * d;
        for (int car = 0; car < TelemetryFrame.MaxCars; car++)
        {
            if (!_motion.Visible(car, out float y, out float a)) continue;
            var band = new RectangleF(list.X - 4 * d, y, list.Width + 8 * d, h);
            bool isNext = highlight && car == next;
            if (isNext)
            {
                p.Gradient(band, Faded(HudPalette.Alpha(p.P.Warn, 46), a), Faded(HudPalette.Alpha(p.P.Warn, 0), a));
                p.Fill(new RectangleF(band.X, y, 3 * d, h), Faded(p.P.Warn, a));
            }
            var color = ClassColor(p, f, car);
            bool now = IsNow(car);
            double? meet = _meet[car];
            int count = now || meet is < 5 ? 3 : meet is < 15 ? 2 : 1;
            bool up = _gapText[car] > 0;
            float cx = cols[0].X + cols[0].Width / 2, cy = y + h / 2, cw = 18 * d, ch = 6 * d, step = 6 * d;
            float first = cy - (count - 1) * step / 2;
            for (int k = 0; k < count; k++)
            {
                int alpha = (int)(255 * (up ? 1 - k * 0.28 : 0.44 + k * 0.28));
                Chevron(p, cx, first + k * step, cw, ch, up, Faded(HudPalette.Alpha(color, alpha), a), 3 * d);
            }
            ClassPill(p, f, PillBox(cols[1].X, y, h, d), car, a);
            p.Text(NameOf(f, car), p.Body, Faded(p.P.Text, a), RectangleF.FromLTRB(cols[1].X + 46 * d, y, cols[1].Right, y + h));
            string when = now ? p.LabelText("Now") : !_closing[car] ? PooledText.Number(_gapText[car] > 0 ? "+" : "−", Math.Abs(_gapText[car]), "0.0", Inv)
                : meet is { } t && t < MeetWithin ? corner && _corner[car] is { } turn ? PooledText.Concat(turn, " · ", PooledText.Concat(Secs(t), Seconds)) : PooledText.Concat(Secs(t), Seconds)
                : "closing";
            p.Text(when, p.Font(15f, true), Faded(now || isNext ? p.P.WarnText : _closing[car] ? p.P.Heading : p.P.Muted, a), RectangleF.FromLTRB(cols[2].X, y, cols[2].Right - 4 * d, y + h), HAlign.Right);
        }
        g.SmoothingMode = old;
    }
}
