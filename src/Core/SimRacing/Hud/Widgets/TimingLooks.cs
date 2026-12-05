using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class TimingWidget
{
    private static readonly string[] ThermoParts = { "bar", "delta" };
    private static readonly string[] RingParts = { "ring", "times" };
    private static readonly string[] LineParts = { "graph", "foot" };
    private const double FlashLength = 4;

    private int _flashSeen = -1;
    private double _flashAt = double.NegativeInfinity, _lastNow;
    private (int From, int To, int Amount, string Text) _lostText = (-1, -1, 0, ""), _gainedText = (-1, -1, 0, "");

    public override bool Animating => _lastNow - _flashAt < FlashLength || _pbPulse.Animating || SectorFlashing;

    private static string MetresText(HudView v, double? d) =>
        WidgetMath.GapMetres(d, v.Frame.Speed) is { } m ? PooledText.Concat(RaceFormat.About(RaceFormat.Distance(Math.Round(Math.Abs(m)), v.Units)), m > 0 ? " behind" : " ahead") : "";

    private static string Ghost(string reference) => reference switch
    {
        "session" => "the session best",
        "optimal" => "your optimal lap",
        "lastlap" => "your last lap",
        "sessionOptimal" => "the session optimal",
        _ => "your best lap",
    };

    private static string HeaderRight(HudView v, double? d, string reference, string fallback) =>
        v.Options.Bool("metres") && MetresText(v, d) is { Length: > 0 } away ? PooledText.Concat(away, " ", Ghost(reference)) : fallback;

    private void Thermo(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        float k = p.Density, gap = 14 * k;
        var font = p.Font(30f, true);
        bool words = v.Options.Bool("words"), predicted = v.Options.Bool("predicted");
        string than = Than(reference), label = p.LabelText(DeltaTo(reference));
        string away = v.Options.Bool("metres") ? MetresText(v, d) : "";
        float lh = p.LineHeight(p.Label) + 2 * k, numH = p.LineHeight(font);
        float wordsH = words ? WordsHeight(p) : 0, awayH = away.Length > 0 ? p.LineHeight(p.SmallBold) : 0;
        float predH = predicted ? p.LineHeight(p.Label) + 1 + p.LineHeight(p.Big) : 0;
        float sideH = lh + numH + (words ? 2 * k + wordsH : 0) + (awayH > 0 ? 2 * k + awayH : 0) + (predicted ? 10 * k + predH : 0);
        float bodyH = Math.Max(150 * k, sideH);
        float tubeW = 46 * k;
        float sideW = Math.Max(Math.Max(p.Measure("+0.000", font), p.Measure(label, p.Label)), Math.Max(words ? WordsWidth(p, than) : 0, predicted ? p.Measure("0:00.000", p.Big) : 0));
        sideW = Math.Max(sideW, away.Length > 0 ? p.Measure("≈000 m behind", p.SmallBold) : 0) + 4 * k;
        var body = Framed(p, "Delta", To(reference), null, bodyH, Math.Max(240 * k, tubeW + gap + sideW + 16 * k));
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "thermo", body, true, gap, ThermoParts, stackalloc float[] { tubeW, 0 }, parts);
        p.Region("bar", parts[0]);
        Tube(p, parts[0], d, v.Options.Number("range"));
        var side = parts[1];
        p.Region("delta", side);
        var align = EdgeAlign(side, body) == HAlign.Right ? HAlign.Right : HAlign.Left;
        float y = side.Y + Math.Max(0, (side.Height - sideH) / 2);
        p.Text(label, p.Label, p.LabelColor, new RectangleF(side.X, y, side.Width, lh), align, VAlign.Top);
        y += lh;
        p.Text(RaceFormat.Delta(d), p.Fitting("+0.000", side.Width, numH, font, p.Big), Tone(p, d), new RectangleF(side.X, y, side.Width, numH), align, VAlign.Center, false);
        y += numH;
        if (words)
        {
            y += 2 * k;
            var wf = HeroWord(p);
            if (d is not null) p.Text(p.LabelText(Word(d)), wf, Tone(p, d), new RectangleF(side.X, y, side.Width, p.LineHeight(wf)), align, VAlign.Top);
            p.Text(than, p.Small, p.P.Text, new RectangleF(side.X, y + p.LineHeight(wf) - 2 * k, side.Width, p.LineHeight(p.Small)), align, VAlign.Top);
            y += wordsH;
        }
        if (awayH > 0)
        {
            y += 2 * k;
            p.Text(away, p.SmallBold, Tone(p, d), new RectangleF(side.X, y, side.Width, awayH), align, VAlign.Center);
            y += awayH;
        }
        if (predicted) LabelValue(p, new RectangleF(side.X, y + 10 * k, side.Width, predH), "Predicted lap", RaceFormat.LapTime(Predicted(d, refLap)), p.Big, Tone(p, d), align);
    }

    private static void Tube(HudPainter p, RectangleF box, double? d, double range)
    {
        float k = p.Density;
        float tubeW = 16 * k, labelW = box.Width - tubeW - 6 * k;
        var tube = new RectangleF(box.Right - tubeW, box.Y, tubeW, box.Height);
        float radius = p.Look.Corner > 0 ? tubeW / 2 : 0;
        p.Fill(tube, HudPalette.Alpha(p.P.LineStrong, 110), radius);
        float mid = p.Snap(tube.Y + tube.Height / 2), half = tube.Height / 2 - 3 * k;
        if (d is { } dv && double.IsFinite(dv) && range > 0)
        {
            float len = (float)Math.Clamp(Math.Abs(dv) / range, 0, 1) * half;
            var c = StateColor(p, d);
            var fill = dv < 0 ? RectangleF.FromLTRB(tube.X + 3 * k, mid - len, tube.Right - 3 * k, mid) : RectangleF.FromLTRB(tube.X + 3 * k, mid, tube.Right - 3 * k, mid + len);
            if (fill.Height > 0.5f)
            {
                p.Glow(fill, c, p.CornerRadius(4));
                p.LitFill(fill, c, p.CornerRadius(4));
            }
            if (Math.Abs(dv) > range)
            {
                float cy = dv < 0 ? tube.Y + 2 * k : tube.Bottom - 2 * k;
                p.Line(tube.X + 2 * k, cy, tube.Right - 2 * k, cy, p.P.Heading, 2 * k);
            }
        }
        var tick = HudPalette.Alpha(p.P.Heading, 150);
        float th = p.LineHeight(p.Tiny);
        for (int i = -2; i <= 2; i++)
        {
            float y = p.Snap(mid + i * half / 2);
            float w = i == 0 ? tubeW + 6 * k : 5 * k;
            p.Line(tube.X - (i == 0 ? 3 * k : 5 * k), y, tube.X - (i == 0 ? 3 * k : 5 * k) + w, y, i == 0 ? p.P.Heading : tick, i == 0 ? 1.5f * k : 1);
            if (labelW < 14 * k || i % 2 != 0) continue;
            string text = i == 0 ? "0" : PooledText.Number(i < 0 ? "−" : "+", range, "0.0#", Inv);
            p.Text(text, p.Tiny, p.LabelColor, new RectangleF(box.X, y - th / 2, labelW, th), HAlign.Right, VAlign.Center, false);
        }
    }

    private void DeltaRing(HudPainter p, HudView v, double? d, double? refLap, string reference)
    {
        float k = p.Density, gap = 12 * k;
        var valueFont = p.Font(17f, true);
        bool metres = v.Options.Bool("metres");
        float tileH = StatTileHeight(p, valueFont);
        int tiles = metres ? 3 : 2;
        float ringD = Math.Max(150 * k, tiles * tileH + (tiles - 1) * 6 * k);
        float tileW = Math.Max(Math.Max(p.Measure("0:00.000", valueFont), p.Measure(p.LabelText("Predicted lap"), p.Label)), metres ? p.Measure("≈000 m behind", valueFont) : 0) + 20 * k;
        var body = Framed(p, "Delta ring", To(reference), null, ringD, Math.Max(300 * k, ringD + gap + tileW + 16 * k));
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "ring", body, true, gap, RingParts, stackalloc float[] { Math.Min(ringD, body.Height), 0 }, parts);
        p.Region("ring", parts[0]);
        RingFace(p, v, parts[0], d);
        var col = parts[1];
        p.Region("times", col);
        float used = tiles * tileH + (tiles - 1) * 6 * k;
        float y = col.Y + Math.Max(0, (col.Height - used) / 2);
        StatTile(p, new RectangleF(col.X, y, col.Width, tileH), "Predicted lap", RaceFormat.LapTime(Predicted(d, refLap)), valueFont, Tone(p, d));
        y += tileH + 6 * k;
        StatTile(p, new RectangleF(col.X, y, col.Width, tileH), RefName(reference), RaceFormat.LapTime(refLap), valueFont, reference == "lastlap" ? p.P.Heading : BestText(p));
        if (!metres) return;
        y += tileH + 6 * k;
        string away = MetresText(v, d);
        StatTile(p, new RectangleF(col.X, y, col.Width, tileH), "Distance", away.Length > 0 ? away : RaceFormat.Missing, valueFont, Tone(p, d));
    }

    private void RingFace(HudPainter p, HudView v, RectangleF box, double? d)
    {
        float k = p.Density;
        float size = Math.Min(box.Width, box.Height), thick = Math.Max(7 * k, size * 0.075f);
        if (size < 40 * k) return;
        var r = new RectangleF(box.X + (box.Width - size) / 2 + thick / 2 + 2 * k, box.Y + (box.Height - size) / 2 + thick / 2 + 2 * k, size - thick - 4 * k, size - thick - 4 * k);
        p.G.DrawEllipse(p.Pen(HudPalette.Alpha(p.P.Text, 24), thick), r);
        float sweep = (float)WidgetMath.RingSweep(d, v.Options.Number("range"));
        if (sweep > 0.5f && d is { } dv)
        {
            var c = StateColor(p, d);
            float signed = dv < 0 ? sweep : -sweep;
            if (p.P.Dark && !p.ReducedGlow) p.G.DrawArc(p.Pen(HudPalette.Alpha(c, 45), thick + 5 * k), r, -90, signed);
            p.G.DrawArc(p.Pen(c, thick), r, -90, signed);
        }
        float cx = r.X + r.Width / 2;
        p.Line(cx, r.Y - thick / 2 - 2 * k, cx, r.Y + thick / 2 + 2 * k, p.P.Heading, 2 * k);
        var inner = r.Inflated(-thick / 2 - 8 * k, -thick / 2 - 8 * k);
        var timeFont = p.Fitting("0:00.0", inner.Width, inner.Height / 2, p.Font(24f, true), p.Big, p.Bold);
        float lh = p.LineHeight(p.Label), th = p.LineHeight(timeFont), dh = p.LineHeight(p.SmallBold);
        float y = inner.Y + (inner.Height - lh - th - dh) / 2;
        p.Text(p.LabelText("This lap"), p.Label, p.LabelColor, new RectangleF(inner.X, y, inner.Width, lh), HAlign.Center, VAlign.Center, false);
        p.Text(RaceFormat.LapTime(v.Frame.LapCurrent, 1), timeFont, p.P.Heading, new RectangleF(inner.X, y + lh, inner.Width, th), HAlign.Center, VAlign.Center, false);
        p.Text(RaceFormat.Delta(d), p.SmallBold, Tone(p, d), new RectangleF(inner.X, y + lh + th, inner.Width, dh), HAlign.Center, VAlign.Center, false);
    }

    private void DeltaLine(HudPainter p, HudView v, double? d, string reference)
    {
        float k = p.Density, gap = 6 * k;
        var trace = v.Race.Deltas.For(reference);
        FillSectors(p, v, reference, d, trace);
        float graphH = 100 * k, footH = p.LineHeight(p.SmallBold) + 6 * k;
        var body = Framed(p, "Delta over the lap", HeaderRight(v, d, reference, To(reference)), null, graphH + gap + footH, 400 * k);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "line", body, false, gap, LineParts, stackalloc float[] { 0, footH }, parts);
        var box = parts[0];
        p.Region("graph", box);
        var plot = RectangleF.FromLTRB(box.Left + 1, box.Top + 4 * k, box.Right - 1, box.Bottom - 4 * k);
        if (plot.Width < 10 || plot.Height < 8) return;
        float most = 0.3f;
        for (int i = 0; i <= trace.Filled; i++)
            if (trace.Current(i) is var c && float.IsFinite(c)) most = Math.Max(most, Math.Abs(c) * 1.15f);
        if (d is { } now) most = Math.Max(most, (float)Math.Abs(now) * 1.15f);
        most = Math.Min(10, MathF.Ceiling(most * 4) / 4);
        float mid = p.Snap(plot.Y + plot.Height / 2), half = plot.Height / 2;
        var lost = WidgetMath.Swing(trace, true);
        var gained = WidgetMath.Swing(trace, false);
        float X(int bin) => plot.X + (bin + 0.5f) / DeltaTrace.Bins * plot.Width;
        if (lost.From >= 0 && lost.Amount >= 0.02f) p.Fill(RectangleF.FromLTRB(X(lost.From), box.Top, X(lost.To), box.Bottom), HudPalette.Alpha(p.P.Danger, p.P.Dark ? 38 : 30));
        if (gained.From >= 0 && gained.Amount >= 0.02f) p.Fill(RectangleF.FromLTRB(X(gained.From), box.Top, X(gained.To), box.Bottom), HudPalette.Alpha(p.P.Good, p.P.Dark ? 38 : 30));
        var edge = HudPalette.Alpha(p.P.LineStrong, 90);
        for (int i = 1; i < _sectorCount; i++)
        {
            float x = p.Snap(plot.X + _sectors[i].Start * plot.Width);
            p.Line(x, box.Top, x, box.Bottom, edge, 1);
        }
        var dash = HudPalette.Alpha(p.P.Heading, 60);
        for (float x = plot.X; x < plot.Right; x += 6 * k) p.Line(x, mid, Math.Min(plot.Right, x + 3 * k), mid, dash, 1);
        float th = p.LineHeight(p.Tiny);
        p.Text(PooledText.Number("+", most, "0.0#", Inv, " " + Core.Services.CapsUnits.S), p.Tiny, p.LabelColor, new RectangleF(box.X, box.Y, box.Width - 3 * k, th), HAlign.Right, VAlign.Top, false);
        p.Text(PooledText.Number("−", most, "0.0#", Inv, " " + Core.Services.CapsUnits.S), p.Tiny, p.LabelColor, new RectangleF(box.X, box.Bottom - th, box.Width - 3 * k, th), HAlign.Right, VAlign.Bottom, false);
        if (trace.PreviousFilled > 0)
        {
            Build(trace, true, plot, mid, half, most, p.Terminal);
            p.G.DrawPath(p.Pen(HudPalette.Alpha(p.P.Faint, 100), 1.25f * k), _line);
        }
        float px = 0, py = 0;
        bool open = false;
        for (int i = 0; i <= trace.Filled; i++)
        {
            float value = trace.Current(i);
            if (!float.IsFinite(value)) { open = false; continue; }
            float x = X(i), y = mid - Math.Clamp(value / most, -1, 1) * half;
            if (open) p.Line(px, py, x, y, value + trace.Current(i - 1) <= 0 ? p.P.Good : p.P.Danger, 2 * k);
            px = x;
            py = y;
            open = true;
        }
        if (open)
        {
            var col = StateColor(p, d);
            if (p.P.Dark) p.Dot(px, py, 7 * k, HudPalette.Alpha(col, 55));
            p.Dot(px, py, 4 * k, col);
        }
        var foot = parts[1];
        p.Region("foot", foot);
        string lostText = SwingText(v, ref _lostText, lost, true);
        string gainedText = SwingText(v, ref _gainedText, gained, false);
        float gw = Math.Min(p.Measure(gainedText, p.SmallBold) + 2, (foot.Width - 12 * k) / 2);
        bool lostShown = lost.From >= 0 && lost.Amount >= 0.02f, gainedShown = gained.From >= 0 && gained.Amount >= 0.02f;
        p.Text(lostText, p.SmallBold, lostShown ? p.P.DangerText : p.P.Faint, new RectangleF(foot.X, foot.Y, foot.Width - gw - 12 * k, foot.Height), HAlign.Left, VAlign.Center);
        p.Text(gainedText, p.SmallBold, gainedShown ? p.P.GoodText : p.P.Faint, new RectangleF(foot.Right - gw, foot.Y, gw, foot.Height), HAlign.Right, VAlign.Center);
    }

    private static string SwingText(HudView v, ref (int From, int To, int Amount, string Text) cache, (int From, int To, float Amount) swing, bool loss)
    {
        if (swing.From < 0 || swing.Amount < 0.02f) return loss ? "No time lost yet" : "No time gained yet";
        int hundredths = (int)MathF.Round(swing.Amount * 100);
        if (cache.From == swing.From && cache.To == swing.To && cache.Amount == hundredths) return cache.Text;
        string where = v.Race.Turns.Where((swing.From + swing.To + 1) / 2.0 / DeltaTrace.Bins);
        string amount = PooledText.Number(loss ? "+" : "−", swing.Amount, "0.00", Inv, " " + Core.Services.CapsUnits.S);
        string text = PooledText.Concat(loss ? "Lost most at " : "Gained most at ", where, PooledText.Concat(" · ", amount));
        cache = (swing.From, swing.To, hundredths, text);
        return text;
    }

    private static float MiniBandHeight(HudPainter p) => 22 * p.Density;

    private void MiniBand(HudPainter p, HudView v, RectangleF band)
    {
        float k = p.Density;
        p.Panel(band);
        var row = band.Inflated(-8 * k, -6 * k);
        p.Region("mini", row);
        const int n = WidgetMath.MiniSectors;
        float g = Math.Max(1, 2 * k), w = (row.Width - g * (n - 1)) / n;
        var best = v.Race.Deltas.Best;
        var optimal = v.Race.Deltas.Optimal;
        for (int i = 0; i < n; i++)
        {
            var cell = new RectangleF(row.X + i * (w + g), row.Y, w, row.Height);
            var state = WidgetMath.Mini(best, optimal, i);
            switch (state)
            {
                case MiniState.Ahead: p.Fill(cell, HudPalette.Alpha(p.P.LineStrong, 90), p.CornerRadius(2)); break;
                case MiniState.Running:
                    p.Fill(cell, HudPalette.Alpha(p.P.Heading, 40), p.CornerRadius(2));
                    p.Outline(cell, p.P.Heading, 1, p.CornerRadius(2));
                    break;
                case MiniState.Unknown: p.Fill(cell, HudPalette.Alpha(p.P.Muted, 120), p.CornerRadius(2)); break;
                default:
                    var c = state == MiniState.Best ? _secBest : state == MiniState.Faster ? _secFaster : _miniSlower;
                    p.LitFill(cell, c, p.CornerRadius(2));
                    break;
            }
        }
    }

    private SizeF? _lookSize;

    private double? FlashAge(HudView v)
    {
        _lastNow = v.Now;
        var laps = v.Race.Laps.Laps;
        if (_flashSeen < 0 || laps.Count < _flashSeen) _flashSeen = laps.Count;
        else if (laps.Count > _flashSeen)
        {
            _flashSeen = laps.Count;
            _flashAt = v.Now;
        }
        double age = v.Now - _flashAt;
        return laps.Count > 0 && age >= 0 && age < FlashLength ? age : null;
    }

    internal const double PopSeconds = 0.4;

    internal static float Pop(double age)
    {
        if (age >= PopSeconds) return 1;
        double t = Math.Clamp(age / PopSeconds, 0, 1);
        const double s = 1.9;
        double x = t - 1;
        return (float)(0.7 + 0.3 * (1 + (s + 1) * x * x * x + s * x * x));
    }

    private void LapFlash(HudPainter p, HudView v, double age)
    {
        var laps = v.Race.Laps.Laps;
        float alpha = (float)Math.Min(Math.Min(1, age / 0.25), Math.Min(1, (FlashLength - age) / 0.6));
        var lap = laps[^1];
        var f = v.Frame;
        double? sessionBest = FieldOrder.FastestLap(f)?.Time;
        bool mine = lap.Clean && f.LapBest is { } pb && Math.Abs(lap.Time - pb) < 0.0005;
        bool session = mine && sessionBest is { } sb && lap.Time <= sb + 0.0005;
        var color = !lap.Clean ? p.P.WarnText : session ? p.P.Fastest : mine ? p.P.GoodText : p.P.Heading;
        var b = p.Bounds;
        float pop = v.Options.Bool("lapPop") && !p.ReducedMotion ? Pop(age) : 1;
        if (pop < 0.999f || pop > 1.001f)
        {
            float shrink = Math.Min(1, pop), pw = b.Width * shrink, ph = b.Height * shrink;
            b = new RectangleF(b.X + (b.Width - pw) / 2, b.Y + (b.Height - ph) / 2, pw, ph);
            alpha = Math.Min(alpha, (float)Math.Min(1, age / 0.12));
        }
        p.Panel(b);
        p.Fill(b, LapsWidget.Fade(HudPalette.Alpha(color, p.P.Dark ? 34 : 26), alpha), p.Look.Corner);
        p.Outline(b.Inflated(-1, -1), LapsWidget.Fade(color, alpha), 2, p.Look.Corner);
        float k = p.Density;
        var area = b.Inflated(-12 * k, -6 * k);
        string time = RaceFormat.LapTime(lap.Time);
        string top = PooledText.Number("Lap ", lap.Lap);
        string under = !lap.Clean ? "Not clean" : session ? "Session best" : mine ? "Your best" : f.LapBest is { } best ? PooledText.Concat(RaceFormat.Plus(lap.Time - best, 3), " to your best") : "";
        float lh = p.LineHeight(p.Label), uh = under.Length > 0 ? p.LineHeight(p.SmallBold) : 0;
        float px = Math.Clamp((area.Height - lh - uh - 4 * k) / k * 0.75f, 14, 64);
        var size = p.DisplaySize(time, px);
        if (size.Width > area.Width && size.Width > 0) px = Math.Max(10, px * area.Width / size.Width);
        if (pop > 1.001f) px *= pop;
        size = p.DisplaySize(time, px);
        float y = area.Y + Math.Max(0, (area.Height - lh - size.Height - uh - 4 * k) / 2);
        p.Text(p.LabelText(top), p.Label, LapsWidget.Fade(p.LabelColor, alpha), new RectangleF(area.X, y, area.Width, lh), HAlign.Center, VAlign.Center, false);
        p.Display(time, px, LapsWidget.Fade(color, alpha), new RectangleF(area.X, y + lh + 2 * k, area.Width, size.Height), HAlign.Center, VAlign.Top);
        if (uh > 0) p.Text(under, p.SmallBold, LapsWidget.Fade(color, alpha), new RectangleF(area.X, y + lh + 4 * k + size.Height, area.Width, uh), HAlign.Center, VAlign.Center, false);
    }
}
