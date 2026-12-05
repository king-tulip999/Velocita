using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class SessionWidget
{
    public const string RingStyle = "ring", TrackStyle = "track", FlipStyle = "flip";
    private const int MostTicks = 60;
    private static readonly string[] RingParts = { "ring", "rows" };
    private static readonly string[] TrackParts = { "hero", "track", "rows" };
    private static readonly string[] FlipParts = { "hero", "rows" };
    private static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
    private readonly Dictionary<char, string> _chars = new();

    private static (string Label, string Value) PitWindow(HudView v)
    {
        var plan = v.Race.Fuel;
        if (plan is null || plan.Stops is null) return ("Pit window", RaceFormat.Missing);
        if (plan.Stops == 0) return ("Pit window", "No stop");
        double? lap = LapMath.Stats(v.Race.Laps.Laps, 5)?.Average;
        if (plan.WindowOpensIn is > 0 and var opens) return ("Window opens in", LapsAndTime(opens, lap));
        return ("Window closes in", LapsAndTime(plan.LapsOfFuel, lap));
    }

    private static string LapsAndTime(double laps, double? lapTime)
    {
        int whole = Math.Max(0, (int)Math.Floor(laps));
        string count = RaceFormat.Count(whole, "lap");
        return lapTime is > 0 and var t ? PooledText.Concat(count, " · ", RaceFormat.Clock(laps * t)) : count;
    }

    private string CharText(char c)
    {
        if (char.IsAsciiDigit(c)) return Digits[c - '0'];
        if (_chars.TryGetValue(c, out var s)) return s;
        if (_chars.Count > 64) _chars.Clear();
        return _chars[c] = c.ToString();
    }

    private void RestFrom(int first)
    {
        _rest.Clear();
        for (int i = first; i < _cells.Count; i++) _rest.Add(i);
    }

    private float ListHeight(HudPainter p) => _rest.Count == 0 ? -1 : _rest.Count * (Cap(p.Label) + 6 * p.Density + Cap(p.Font(17, true))) + (_rest.Count - 1) * 10 * p.Density;

    private void DrawList(HudPainter p, RectangleF area)
    {
        float d = p.Density;
        var vf = p.Font(17, true);
        float lcap = Cap(p.Label), vcap = Cap(vf), rowH = lcap + 6 * d + vcap, gap = 10 * d;
        float used = _rest.Count * rowH + Math.Max(0, _rest.Count - 1) * gap;
        float y = area.Y + Math.Max(0, (area.Height - used) / 2);
        foreach (int i in _rest)
        {
            var (id, label, value) = _cells[i];
            Label(p, label, area.X, y, area.Width);
            Ink(p, value, vf, _tones[i], area.X, y + lcap + 6 * d, area.Width, HAlign.Left);
            p.Item("fields", id, new RectangleF(area.X, y, area.Width, rowH));
            y += rowH + gap;
        }
    }

    private void DrawRing(HudPainter p, HudView v, string title, string track, double? done)
    {
        const float HeroPx = 30;
        float d = p.Density, split = 16 * d;
        RestFrom(1);
        float ringD = 150 * d;
        float listW = 0;
        var vf = p.Font(17, true);
        foreach (int i in _rest) listW = Math.Max(listW, Math.Max(LabelWidth(p, _cells[i].Label), ValueWidth(p, _cells[i].Id, _cells[i].Value, vf)));
        float listH = ListHeight(p);
        float bodyH = Math.Max(ringD, listH) + 4 * d;
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        p.Need(Math.Max(300 * d, 16 * d + ringD + (listH > 0 ? split + listW + 8 * d : 0)), top + bodyH + 12 * d);
        var body = p.Header(title, _status.Length > 0 && _status != "Racing" ? _status : track, _status.Length > 0 && _status != "Racing" ? _statusColor : null, bodyH);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "session.ring", body, true, split, RingParts, stackalloc float[] { Math.Min(ringD, body.Height), listH > 0 ? 0 : -1 }, parts);
        var box = parts[0];
        float size = Math.Min(box.Width, box.Height), thick = Math.Max(7 * d, size * 0.075f);
        var r = new RectangleF(box.X + (box.Width - size) / 2 + thick / 2 + 2 * d, box.Y + (box.Height - size) / 2 + thick / 2 + 2 * d, size - thick - 4 * d, size - thick - 4 * d);
        p.Region("progress", box);
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Text, 24), thick), r);
        float left = (float)(1 - Math.Clamp(done ?? 0, 0, 1));
        var c = left < 0.1f ? p.P.Warn : p.P.Accent;
        if (left * 360 > 0.5f)
        {
            if (p.P.Dark && !p.ReducedGlow) p.G.DrawArc(p.Pen(HudPalette.Alpha(c, 45), thick + 5 * d), r, -90, -left * 360);
            p.G.DrawArc(p.Pen(c, thick), r, -90, -left * 360);
        }
        if (_cells.Count > 0)
        {
            var (id, label, value) = _cells[0];
            var inner = r.Inflated(-thick / 2 - 8 * d, -thick / 2 - 8 * d);
            float px = HeroPx;
            float vw = p.DisplaySize(Widest(value), px).Width;
            if (vw > inner.Width && vw > 0) px = Math.Max(12, px * inner.Width / vw);
            float hcap = DisplayCap(p, px), lcap = Cap(p.Label);
            float y = inner.Y + (inner.Height - lcap - 8 * d - hcap) / 2;
            Label(p, label, inner.X, y, inner.Width, HAlign.Center);
            p.Display(value, px, _tones[0], new RectangleF(inner.X, y + lcap + 8 * d, inner.Width, hcap), HAlign.Center, VAlign.Bottom);
            p.Item("fields", id, box);
        }
        if (listH > 0) DrawList(p, parts[1]);
    }

    private void DrawTrack(HudPainter p, HudView v, string title, string track, double? done)
    {
        const float HeroPx = 34, SidePx = 24;
        float d = p.Density, gap = 10 * d, inlineGap = 18 * d;
        var cells = _cells;
        bool pair = cells.Count >= 2;
        RestFrom(pair ? 2 : 1);
        float lcap = Cap(p.Label), hcap = DisplayCap(p, HeroPx);
        float heroW = cells.Count > 0 ? Math.Max(DisplayWidth(p, cells[0].Id, cells[0].Value, HeroPx), LabelWidth(p, cells[0].Label)) : 0;
        float sideW = pair ? Math.Max(DisplayWidth(p, cells[1].Id, cells[1].Value, SidePx), LabelWidth(p, cells[1].Label)) : 0;
        float w = MathF.Ceiling(Math.Max(380 * d, heroW + (pair ? 24 * d + sideW : 0) + 24 * d));
        int lines = InlineRows(p, w - 16 * d, true, inlineGap);
        float lineH = p.LineHeight(p.SmallBold) + 4 * d;
        float heroH = cells.Count > 0 ? lcap + 8 * d + hcap : -1;
        float trackH = 30 * d + p.LineHeight(p.Tiny);
        float rowsH = lines > 0 ? lines * lineH : -1;
        float bodyH = 4 * d + Math.Max(0, heroH) + gap + trackH + (lines > 0 ? gap + rowsH : 0);
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        p.Need(w, top + bodyH + 12 * d);
        var body = p.Header(title, track, null, bodyH);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "session.track", RectangleF.FromLTRB(body.X, body.Y + 4 * d, body.Right, body.Bottom), false, gap, TrackParts, stackalloc float[] { heroH, trackH, rowsH }, parts);
        if (cells.Count > 0)
        {
            var hb = parts[0];
            var (id, label, value) = cells[0];
            Label(p, label, hb.X, hb.Y, hb.Width - sideW);
            p.Display(value, HeroPx, _tones[0], new RectangleF(hb.X, hb.Y + lcap + 8 * d, hb.Width - sideW, hcap), HAlign.Left, VAlign.Bottom);
            p.Item("fields", id, new RectangleF(hb.X, hb.Y, heroW, heroH));
            if (pair)
            {
                var (sid, slabel, svalue) = cells[1];
                float sx = hb.Right - sideW;
                Label(p, slabel, sx, hb.Y, sideW, HAlign.Right);
                p.Display(svalue, SidePx, _tones[1], new RectangleF(sx, hb.Y + lcap + 8 * d, sideW, hcap), HAlign.Right, VAlign.Bottom);
                p.Item("fields", sid, new RectangleF(sx, hb.Y, sideW, heroH));
            }
        }
        RaceLine(p, v, parts[1], done);
        if (lines > 0) DrawInlineRows(p, parts[2], true, false, inlineGap, "");
    }

    private static void RaceLine(HudPainter p, HudView v, RectangleF box, double? done)
    {
        float d = p.Density;
        p.Region("progress", box);
        float flagW = 16 * d, lineY = box.Y + 12 * d;
        var line = RectangleF.FromLTRB(box.X + 4 * d, lineY - 2 * d, box.Right - flagW - 6 * d, lineY + 2 * d);
        p.Fill(line, HudPalette.Alpha(p.P.LineStrong, 140), p.CornerRadius(2));
        float frac = (float)Math.Clamp(done ?? 0, 0, 1);
        float mx = line.X + frac * line.Width;
        if (frac > 0)
        {
            var lit = RectangleF.FromLTRB(line.X, line.Y, mx, line.Bottom);
            p.Glow(lit, p.P.Accent, p.CornerRadius(2));
            p.Fill(lit, p.P.Accent, p.CornerRadius(2));
        }
        p.Line(line.X, lineY - 8 * d, line.X, lineY + 8 * d, p.P.Heading, 2 * d);
        var flag = new RectangleF(box.Right - flagW, lineY - 8 * d, flagW, 16 * d);
        p.Checker(flag, p.P.Heading, 4 * d);
        p.Outline(flag, HudPalette.Alpha(p.P.Heading, 160), 1);
        var f = v.Frame;
        if (f.CurrentSession?.Laps is > 1 and <= MostTicks and var laps)
        {
            var tick = HudPalette.Alpha(p.P.Heading, 70);
            for (int i = 1; i < laps; i++)
            {
                float x = p.Snap(line.X + line.Width * i / laps);
                p.Line(x, lineY + 3 * d, x, lineY + 6 * d, tick, 1);
            }
        }
        if (done is not null)
        {
            if (p.P.Dark && !p.ReducedGlow) p.Dot(mx, lineY, 10 * d, HudPalette.Alpha(p.P.Accent, 60));
            p.Dot(mx, lineY, 7 * d, p.P.Heading);
            p.Dot(mx, lineY, 5 * d, p.P.Accent);
        }
        string pct = done is { } part ? PooledText.Number("", Math.Clamp(part, 0, 1) * 100, "0", System.Globalization.CultureInfo.InvariantCulture, "% done") : RaceFormat.Missing;
        float th = p.LineHeight(p.Tiny), tw = p.Measure(pct, p.Tiny) + 2;
        float tx = Math.Clamp(mx - tw / 2, box.X, line.Right - tw);
        p.Text(pct, p.Tiny, p.LabelColor, new RectangleF(tx, lineY + 10 * d, tw, th), HAlign.Center, VAlign.Top, false);
    }

    private void DrawFlip(HudPainter p, HudView v, string title, string track, bool bar, double? done)
    {
        const float DigitPx = 40;
        float d = p.Density, gap = 10 * d, inlineGap = 18 * d, barH = 5 * d;
        RestFrom(1);
        string value = _cells.Count > 0 ? _cells[0].Value : RaceFormat.Missing;
        float digitW = p.DisplaySize("8", DigitPx).Width, digitH = DisplayCap(p, DigitPx);
        float cardW = digitW + 12 * d, cardH = digitH + 20 * d, sepW = 12 * d, cardGap = 4 * d;
        float flipW = FlipWidth(value, cardW, sepW, cardGap);
        if (_cells.Count > 0) flipW = Math.Max(flipW, FlipWidth(LongestOf(_cells[0].Id, value), cardW, sepW, cardGap));
        float lcap = Cap(p.Label);
        float heroH = lcap + 8 * d + cardH + (bar ? gap + barH : 0);
        float w = MathF.Ceiling(Math.Max(320 * d, flipW + 24 * d));
        int lines = InlineRows(p, w - 16 * d, true, inlineGap);
        float lineH = p.LineHeight(p.SmallBold) + 4 * d;
        float rowsH = lines > 0 ? lines * lineH : -1;
        float bodyH = 4 * d + heroH + (lines > 0 ? gap + rowsH : 0) + 2 * d;
        float top = p.TitleRowShown ? p.PillHeight + 1 : 0;
        p.Need(w, top + bodyH + 12 * d);
        var body = p.Header(title, track, null, bodyH);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "session.flip", RectangleF.FromLTRB(body.X, body.Y + 4 * d, body.Right, body.Bottom - 2 * d), false, gap, FlipParts, stackalloc float[] { heroH, rowsH }, parts);
        var hb = parts[0];
        if (_cells.Count > 0)
        {
            Label(p, _cells[0].Label, hb.X, hb.Y, hb.Width);
            p.Item("fields", _cells[0].Id, new RectangleF(hb.X, hb.Y, Math.Min(hb.Width, flipW), lcap + 8 * d + cardH));
        }
        float x = hb.X, cy = hb.Y + lcap + 8 * d;
        var cardColor = p.Solid(p.Raised(0.1), 230);
        var seam = HudPalette.Alpha(p.P.Bg, 200);
        var ink = _cells.Count > 0 ? _tones[0] : p.P.Muted;
        for (int i = 0; i < value.Length && x < hb.Right; i++)
        {
            char c = value[i];
            if (!char.IsAsciiDigit(c) && c != '–')
            {
                p.Display(CharText(c), DigitPx * 0.8f, HudPalette.Alpha(ink, 200), new RectangleF(x, cy, sepW, cardH), HAlign.Center, VAlign.Center);
                x += sepW + cardGap;
                continue;
            }
            var card = new RectangleF(x, cy, cardW, cardH);
            p.Fill(card, cardColor, p.CornerRadius(5));
            p.Fill(new RectangleF(card.X, card.Y + card.Height / 2, card.Width, card.Height / 2), HudPalette.Alpha(p.P.Bg, 40), p.CornerRadius(5));
            p.Display(CharText(c), DigitPx, ink, card, HAlign.Center, VAlign.Center);
            float my = p.Snap(card.Y + card.Height / 2);
            p.Line(card.X, my, card.Right, my, seam, 1.5f * d);
            p.Dot(card.X + 1.5f * d, my, 1.5f * d, seam);
            p.Dot(card.Right - 1.5f * d, my, 1.5f * d, seam);
            x += cardW + cardGap;
        }
        if (bar) Progress(p, new RectangleF(hb.X, hb.Bottom - barH, Math.Min(hb.Width, Math.Max(flipW, 120 * d)), barH), done);
        if (lines > 0) DrawInlineRows(p, parts[1], true, false, inlineGap, "");
    }

    private static float FlipWidth(string text, float cardW, float sepW, float gap)
    {
        float w = 0;
        foreach (char c in text) w += (char.IsAsciiDigit(c) || c == '–' ? cardW : sepW) + gap;
        return Math.Max(0, w - gap);
    }
}
