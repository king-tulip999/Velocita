using System.Drawing;
using Core.Config;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class NotesWidget : HudWidget
{
    public const string Countdown = "countdown", Ticker = "ticker", Strip = "strip", List = "list", Bubble = "bubble", Subtitle = "subtitle";
    private const float K = 0.9f;
    internal const double StripSpan = 1200;
    internal const int ListRows = 3;

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Countdown,
            new HudChoice(Countdown, "Countdown", "The next corner large with its distance and a bar closing in, the corner after it underneath"),
            new HudChoice(Ticker, "Ticker", "One slim row: the next corner, its note and its distance"),
            new HudChoice(Strip, "Approach strip", "The corners ahead sliding toward you along a line, the next note under it"),
            new HudChoice(List, "Distance list", "The next three corners with their distances, further ones fading"),
            new HudChoice(Bubble, "Speech bubble", "The next corner's note in a speech bubble pointing at its turn number"),
            new HudChoice(Subtitle, "Subtitle", "The next note as a subtitle line, centered on a dark band")),
        TitleRow,
        HudOption.Int("ahead", "Corner notes from", 300, 50, 2000, Services.CapsUnits.M, "How far before the corner its note lights up"),
        HudOption.Bool("general", "Notes for the whole track", true),
        HudOption.Bool("onlyNext", "Only the next corner's note", false),
        HudOption.Bool("tag", "Title tag", true, "Coming up or Next note (Countdown), the next corner and its distance (Approach strip), the track (Distance list)"),
        HudOption.Bool("progress", "Closing-in bar", true, "Fills as the next corner comes closer"),
        HudOption.Bool("icons", "Note icons", true, "Braking, lift, kerb, bump or gear change beside a note, when the note has a type. Pick the type where you write the note."),
    };

    public static bool Bare(string style) => style is Ticker or Bubble or Subtitle;

    public static bool Moves(HudOptions o) => o.Choice("style") != List;

    private static readonly List<TrackNote> Samples = new()
    {
        new TrackNote { Pct = 0.08, Turn = "T1", Text = "Brake at the 100 board, trail into the apex", Tag = TrackNote.Brake },
        new TrackNote { Pct = 0.42, Turn = "T5", Text = "Stay off the exit curb: it counts as off", Tag = TrackNote.Kerb },
        new TrackNote { Pct = 0.71, Turn = "T9", Text = "Wait for the rear to rotate before throttle", Tag = TrackNote.Lift },
        new TrackNote { Text = "Bias 52.5 once the fuel is down" },
    };

    private readonly List<(TrackNote Note, double Metres)> _corners = new();
    private readonly List<TrackNote> _general = new();
    private readonly Dictionary<(string, int, Font), (string Head, string Tail)> _splits = new();
    private (string? Turn, string? Distance, string Text) _stripRight = (null, null, "");

    internal const double PassM = 60;

    internal static double Rounded(double metres) => Math.Max(0, Math.Round(metres / 10) * 10);

    internal static float Closing(double metres, double ahead) => ahead <= 0 ? 0 : (float)Math.Clamp(1 - metres / (ahead * 2), 0, 1);

    internal static float Closed(double metres, double ahead) => ahead <= 0 || metres > ahead ? 0 : (float)Math.Clamp(1 - metres / ahead, 0, 1);

    internal static int ListAlpha(double metres, double ahead, bool lit) => lit ? 255 : (int)Math.Round(255 * Math.Max(0.45, 1 - Math.Max(0, metres - ahead) / 2400));

    internal static int StripAlpha(double metres) => (int)Math.Round(255 * Math.Max(0.35, 1 - metres / StripSpan * 0.65));

    internal static (string Head, string Tail) Split(string text, float width, Func<string, float> measure)
    {
        if (measure(text) <= width) return (text, "");
        int cut = -1;
        for (int i = text.IndexOf(' '); i > 0; i = text.IndexOf(' ', i + 1))
        {
            if (measure(text[..i]) > width) break;
            cut = i;
        }
        return cut <= 0 ? (text, "") : (text[..cut], text[(cut + 1)..].TrimStart());
    }

    private void Collect(HudView v)
    {
        _corners.Clear();
        _general.Clear();
        var f = v.Frame;
        var me = f.Session.Player;
        double length = (f.Session.TrackLengthKm ?? 0) * 1000;
        double at = f.LapDistPct is { } p && double.IsFinite(p) ? p : 0;
        var notes = v.Settings.NotesFor(f.Session.TrackDisplayName, f.Session.TrackConfig, me is null ? "" : me.CarName.Length > 0 ? me.CarName : me.CarShortName).ToList();
        if (notes.Count == 0 && f.Simulated) notes = Samples;
        foreach (var n in notes)
        {
            if (n.Pct is { } pct)
            {
                double metres = ((pct - at) % 1 + 1) % 1 * length;
                _corners.Add((n, length > PassM * 4 && metres > length - PassM ? 0 : metres));
            }
            else if (v.Options.Bool("general")) _general.Add(n);
        }
        _corners.Sort(static (a, b) => a.Metres.CompareTo(b.Metres));
    }

    public override bool HasContent(HudView v)
    {
        if (v.Frame.Status != SimStatus.Connected) return false;
        Collect(v);
        if (_corners.Count == 0) return _general.Count > 0;
        return _corners[0].Metres <= v.Options.Int("ahead");
    }

    public override void Draw(HudPainter p, HudView v)
    {
        string style = v.Options.Choice("style");
        if (DrawWaiting(p, v, Bare(style) ? null : "Notes")) return;
        Collect(v);
        _icons = v.Options.Bool("icons");
        if (_corners.Count == 0 && _general.Count == 0)
        {
            DrawEmpty(p, style);
            return;
        }
        if (style == Subtitle)
        {
            DrawSubtitle(p, v);
            return;
        }
        if (style == Bubble)
        {
            if (p.Bounds.Height >= 40 * K * p.Density) { DrawBubble(p, v); return; }
            style = Ticker;
        }
        if (style != Ticker && _corners.Count > 0 && p.Bounds.Height < p.PillHeight + 56 * K * p.Density)
        {
            DrawTicker(p, v, true);
            return;
        }
        switch (style)
        {
            case Ticker: DrawTicker(p, v, false); break;
            case Strip: DrawStrip(p, v); break;
            case List: DrawList(p, v); break;
            default: DrawCountdown(p, v); break;
        }
    }

    private static string Turn(TrackNote note, HudView v) => note.Turn ?? v.Race.Turns.Where(note.Pct!.Value, caps: true);

    private static string Distance(double metres, HudView v) => metres <= 0 ? NowText : RaceFormat.Distance(Rounded(metres), v.Units);

    private const string NowText = "Now";

    private int Shown(HudView v, int most) => Math.Min(v.Options.Bool("onlyNext") ? 1 : most, _corners.Count);

    private static void DrawEmpty(HudPainter p, string style)
    {
        float s = K * p.Density;
        RectangleF area;
        if (Bare(style))
        {
            p.Panel();
            area = p.Bounds.Inflated(-12 * s, 0);
        }
        else area = p.Header("Notes");
        p.Text("No notes for this track yet", p.Small, p.P.Faint, area, HAlign.Center, VAlign.Center);
        p.NeedBelow(area, 40 * s);
    }

    private (string Head, string Tail) Lines(HudPainter p, string text, Font font, float width)
    {
        var key = (text, (int)width, font);
        if (_splits.TryGetValue(key, out var done)) return done;
        if (_splits.Count >= 64) _splits.Clear();
        return _splits[key] = Split(text, width, t => p.Measure(t, font));
    }

    private float TwoLines(HudPainter p, string text, Font font, Color color, RectangleF box, float lineH, bool centered)
    {
        var (first, rest) = Lines(p, text, font, box.Width);
        int count = rest.Length > 0 ? 2 : 1;
        float top = centered ? box.Y + (box.Height - count * lineH) / 2 : box.Y;
        p.Text(first, font, color, new RectangleF(box.X, top, box.Width, lineH), HAlign.Left);
        if (count == 2) p.Text(rest, font, color, new RectangleF(box.X, top + lineH, box.Width, lineH), HAlign.Left);
        return count * lineH;
    }

    private static void Rule(HudPainter p, float x1, float x2, float y) => p.Fill(new RectangleF(x1, MathF.Round(y), x2 - x1, 1), HudPalette.Alpha(p.P.Accent, 115));

    private static readonly string[] CountdownParts = { "next", "bar", "after", "general" };
    private static readonly string[] TickerParts = { "next", "general" };
    private static readonly string[] StripParts = { "strip", "note", "general" };
    private static readonly string[] ListParts = { "rows", "general" };
    private static readonly string[] RowParts = { "turn", "text", "distance" };

    private static float Total(ReadOnlySpan<float> sizes, float gap)
    {
        float total = 0;
        int shown = 0;
        foreach (float size in sizes)
        {
            if (size < 0) continue;
            total += size;
            shown++;
        }
        return shown > 0 ? total + gap * (shown - 1) : 0;
    }

    private static bool Leads(ReadOnlySpan<RectangleF> boxes, int index)
    {
        for (int i = 0; i < boxes.Length; i++)
            if (i != index && boxes[i].Height > 0 && boxes[i].Y < boxes[index].Y) return false;
        return true;
    }

    private float GeneralHeight(float s, bool rule) =>
        _general.Count == 0 ? 0 : (rule ? 1 + 10 * s : 0) + _general.Count * 18 * s + (_general.Count - 1) * 6 * s;

    private void DrawGeneral(HudPainter p, RectangleF inner, RectangleF box, float s, bool rule, bool ruleBelow)
    {
        float y = box.Y;
        if (rule && !ruleBelow)
        {
            Rule(p, inner.X, inner.Right, y);
            y += 1 + 10 * s;
        }
        float lineH = 18 * s;
        for (int i = 0; i < _general.Count; i++)
        {
            if (i > 0) y += 6 * s;
            GeneralLine(p, _general[i], new RectangleF(inner.X, y, inner.Width, lineH));
            y += lineH;
        }
        if (rule && ruleBelow) Rule(p, inner.X, inner.Right, box.Bottom - 1);
    }

    private void GeneralLine(HudPainter p, TrackNote note, RectangleF r)
    {
        float s = K * p.Density, dot = 3 * s;
        if (Tagged(note))
        {
            p.Text(note.Text, p.Small, p.P.Muted, IconBefore(p, note, r, 13 * s), HAlign.Left);
            return;
        }
        if (p.P.Dark && !p.ReducedGlow) p.Dot(r.X + dot, r.Y + r.Height / 2, dot + 2 * s, HudPalette.Alpha(p.P.Warn, 50));
        p.Dot(r.X + dot, r.Y + r.Height / 2, dot, p.P.Warn);
        float tx = r.X + dot * 2 + 8 * s;
        p.Text(note.Text, p.Small, p.P.Muted, new RectangleF(tx, r.Y, Math.Max(0, r.Right - tx), r.Height), HAlign.Left);
    }

    private bool _icons;
    private readonly PointF[] _tri = new PointF[3];

    private bool Tagged(TrackNote note) => _icons && note.Tag is not null;

    private RectangleF IconBefore(HudPainter p, TrackNote note, RectangleF box, float size, int alpha = 255)
    {
        if (!Tagged(note) || box.Width < size * 3) return box;
        float s = K * p.Density;
        NoteIcon(p, note.Tag!, box.X + size / 2, box.Y + box.Height / 2, size, alpha, _tri);
        float used = size + 7 * s;
        return new RectangleF(box.X + used, box.Y, Math.Max(0, box.Width - used), box.Height);
    }

    internal static void NoteIcon(HudPainter p, string tag, float cx, float cy, float size, int alpha, PointF[] tri)
    {
        float h = size / 2, stroke = Math.Max(1.2f, size * 0.13f);
        switch (tag)
        {
            case TrackNote.Brake:
            {
                var c = HudPalette.Alpha(p.P.DangerText, alpha);
                float r = h * 0.78f;
                p.G.DrawEllipse(p.Pen(c, stroke), cx - r, cy - r, r * 2, r * 2);
                p.Dot(cx, cy, h * 0.24f, c);
                p.G.DrawArc(p.Pen(c, stroke * 1.9f), cx - r - stroke * 0.9f, cy - r - stroke * 0.9f, (r + stroke * 0.9f) * 2, (r + stroke * 0.9f) * 2, 200, 60);
                break;
            }
            case TrackNote.Lift:
            {
                var c = HudPalette.Alpha(p.P.WarnText, alpha);
                p.Line(cx, cy + h * 0.85f, cx, cy - h * 0.35f, c, stroke);
                tri[0] = new PointF(cx - h * 0.62f, cy - h * 0.15f);
                tri[1] = new PointF(cx + h * 0.62f, cy - h * 0.15f);
                tri[2] = new PointF(cx, cy - h * 0.9f);
                p.G.FillPolygon(p.Brush(c), tri);
                break;
            }
            case TrackNote.Kerb:
            {
                float w = size, kh = size * 0.42f, cell = w / 4, top = cy - kh / 2;
                for (int i = 0; i < 4; i++)
                    p.Fill(new RectangleF(cx - w / 2 + i * cell, top, cell, kh), HudPalette.Alpha(i % 2 == 0 ? p.P.Danger : p.P.Heading, alpha));
                break;
            }
            case TrackNote.Bump:
            {
                var c = HudPalette.Alpha(p.P.Heading, alpha);
                float baseY = cy + h * 0.45f;
                p.Line(cx - h, baseY, cx - h * 0.55f, baseY, c, stroke);
                p.Line(cx + h * 0.55f, baseY, cx + h, baseY, c, stroke);
                p.G.DrawArc(p.Pen(c, stroke), cx - h * 0.55f, baseY - h * 1.1f, h * 1.1f, h * 2.2f, 180, 180);
                break;
            }
            default:
            {
                var c = HudPalette.Alpha(p.P.AccentText, alpha);
                float x0 = cx - h * 0.7f, x1 = cx + h * 0.7f, y0 = cy - h * 0.8f, y1 = cy + h * 0.8f;
                p.Line(x0, y0, x0, y1, c, stroke);
                p.Line(cx, y0, cx, y1, c, stroke);
                p.Line(x1, y0, x1, y1, c, stroke);
                p.Line(x0, cy, x1, cy, c, stroke);
                p.Dot(x0, y0, stroke * 1.4f, c);
                break;
            }
        }
    }

    private static void Badge(HudPainter p, RectangleF box, string turn, bool lit, float px)
    {
        float s = K * p.Density, radius = Math.Min(6 * s, box.Height / 2);
        if (lit)
        {
            p.Glow(box, p.P.Accent, radius);
            p.Fill(box, p.P.Accent, radius);
        }
        else p.Fill(box, HudPalette.Alpha(p.P.Muted, 50), radius);
        var ink = lit ? p.P.OnAccent : p.P.Muted;
        if (p.DisplaySize(turn, px).Width <= box.Width - 6 * s) p.Display(turn, px, ink, box, HAlign.Center, VAlign.Center);
        else p.Text(turn, p.SmallBold, ink, box.Inflated(-2 * s, 0), HAlign.Center);
    }

    private void DrawCountdown(HudPainter p, HudView v)
    {
        float s = K * p.Density;
        int ahead = v.Options.Int("ahead");
        bool any = _corners.Count > 0, general = _general.Count > 0;
        float gap = 10 * s, tile = 44 * s, barH = 5 * s, lineH = 18 * s;
        Span<float> sizes = stackalloc float[4];
        sizes[0] = any ? tile : -1;
        sizes[1] = any && v.Options.Bool("progress") ? barH : -1;
        sizes[2] = any && Shown(v, 2) > 1 ? lineH : -1;
        sizes[3] = general ? GeneralHeight(s, any) : -1;
        float total = Total(sizes, gap), bodyH = total + 24 * s - 12 * p.Density;
        p.NeedBelow(p.HeaderBody(), bodyH);
        bool near = any && _corners[0].Metres <= ahead;
        var body = p.Header("Notes", any && v.Options.Bool("tag") ? near ? "Coming up" : "Next note" : null, near ? p.P.AccentText : p.P.Muted, bodyH).Inflated(8 * p.Density, 6 * p.Density);
        var inner = body.Inflated(-12 * s, -12 * s);
        Span<RectangleF> parts = stackalloc RectangleF[4];
        p.Arrange(v, "notes.countdown", new RectangleF(inner.X, inner.Y, inner.Width, total), false, gap, CountdownParts, sizes, parts);
        if (any)
        {
            var (note, metres) = _corners[0];
            bool lit = metres <= ahead;
            string turn = Turn(note, v);
            string dist = Distance(metres, v);
            var distFont = p.Font(20f, true);
            float distW = Math.Max(62 * s, p.Measure(dist, distFont));
            Span<RectangleF> cells = stackalloc RectangleF[3];
            p.Arrange(v, "notes.countdown.next", parts[0], true, 12 * s, RowParts, stackalloc float[] { tile, 0, distW }, cells);
            var tileBox = cells[0];
            float badgeH = Math.Min(tileBox.Height, 32 * s);
            Badge(p, new RectangleF(tileBox.X, tileBox.Y + (tileBox.Height - badgeH) / 2, tileBox.Width, badgeH), turn, lit, 18);
            float dh = p.LineHeight(distFont), ch = p.LineHeight(p.Label), dy = cells[2].Y + (cells[2].Height - dh - ch) / 2;
            p.Text(dist, distFont, lit ? p.P.Heading : p.P.Text, new RectangleF(cells[2].X, dy, cells[2].Width, dh), HAlign.Right);
            p.Text(p.LabelText("To go"), p.Label, p.P.Muted, new RectangleF(cells[2].X, dy + dh, cells[2].Width, ch), HAlign.Right);
            TwoLines(p, note.Text, lit ? p.Bold : p.Body, lit ? p.P.Heading : p.P.Text, IconBefore(p, note, cells[1], 18 * s), 18.75f * s, true);
            if (sizes[1] > 0) p.Bar(parts[1], Closing(metres, ahead), lit ? p.P.AccentText : HudPalette.Alpha(p.P.Muted, 160));
            if (sizes[2] > 0)
            {
                var (next, nextMetres) = _corners[1];
                float y = parts[2].Y;
                string nextDist = Distance(nextMetres, v);
                float nextW = p.Measure(nextDist, p.Small) + 2;
                string nextTurn = Turn(next, v);
                float turnW = Math.Max(tile, p.Measure(nextTurn, p.SmallBold) + 2);
                p.Text(p.LabelText("Then"), p.Label, p.P.Faint, new RectangleF(inner.X, y, tile, lineH), HAlign.Left);
                float nx = inner.X + tile + 12 * s;
                p.Text(nextTurn, p.SmallBold, p.P.Muted, new RectangleF(nx, y, turnW, lineH), HAlign.Left);
                nx += Math.Min(turnW, p.Measure(nextTurn, p.SmallBold) + 2) + 8 * s;
                p.Text(next.Text, p.Small, p.P.Muted, IconBefore(p, next, new RectangleF(nx, y, Math.Max(0, inner.Right - nextW - 8 * s - nx), lineH), 13 * s, 170), HAlign.Left);
                p.Text(nextDist, p.Small, p.P.Muted, new RectangleF(inner.Right - nextW, y, nextW, lineH), HAlign.Right);
            }
        }
        if (general) DrawGeneral(p, inner, parts[3], s, any, Leads(parts, 3));
    }

    private void DrawTicker(HudPainter p, HudView v, bool squeezed)
    {
        float s = K * p.Density, w = p.Bounds.Width, gap = 8 * s, noteH = 32 * s;
        int ahead = v.Options.Int("ahead");
        int count = squeezed ? 0 : _general.Count;
        Span<float> sizes = stackalloc float[2];
        sizes[0] = _corners.Count > 0 ? squeezed ? Math.Min(40 * s, p.Bounds.Height) : 40 * s : -1;
        sizes[1] = count > 0 ? count * noteH + (count - 1) * gap : -1;
        float total = Total(sizes, gap);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "notes.ticker", new RectangleF(0, 0, w, total), false, gap, TickerParts, sizes, parts);
        if (_corners.Count > 0)
        {
            var (note, metres) = _corners[0];
            bool lit = metres <= ahead;
            var row = parts[0];
            p.Panel(row);
            string turn = Turn(note, v);
            float chipH = 24 * s, chipW = Math.Max(34 * s, p.Measure(turn, p.SmallBold) + 18 * s);
            string dist = Distance(metres, v);
            var distFont = p.Font(12.5f, true);
            float distW = p.Measure(dist, distFont) + 2;
            Span<RectangleF> cells = stackalloc RectangleF[3];
            p.Arrange(v, "notes.ticker.next", RectangleF.FromLTRB(row.X + 8 * s, row.Y, row.Right - 12 * s, row.Bottom), true, 10 * s, RowParts, stackalloc float[] { chipW, 0, distW }, cells);
            var chip = new RectangleF(cells[0].X, row.Y + (row.Height - chipH) / 2, cells[0].Width, chipH);
            Badge(p, chip, turn, lit, 13);
            p.Text(dist, distFont, p.P.AccentText, cells[2], HAlign.Right);
            p.Text(note.Text, p.Font(12.5f, lit), lit ? p.P.Heading : p.P.Text, IconBefore(p, note, cells[1], 15 * s), HAlign.Left);
            float done = v.Options.Bool("progress") ? Closed(metres, ahead) : 0;
            if (done > 0)
            {
                var clip = p.ClipEnds(row, p.Look.Corner, false, true);
                var fill = new RectangleF(row.X, row.Bottom - 2 * s, w * done, 2 * s);
                p.Glow(fill, p.P.Accent);
                p.Fill(fill, p.P.AccentText);
                p.Unclip(clip);
            }
        }
        float y = parts[1].Y;
        for (int i = 0; i < count; i++)
        {
            var row = new RectangleF(0, y, w, noteH);
            p.Panel(row);
            GeneralLine(p, _general[i], new RectangleF(12 * s, row.Y, Math.Max(0, w - 24 * s), row.Height));
            y = row.Bottom + gap;
        }
        if (!squeezed) p.Need(w, total);
    }

    private void DrawStrip(HudPainter p, HudView v)
    {
        float s = K * p.Density;
        int ahead = v.Options.Int("ahead");
        bool any = _corners.Count > 0;
        bool lit = any && _corners[0].Metres <= ahead;
        string? right = null;
        if (any && v.Options.Bool("tag"))
        {
            string turn = Turn(_corners[0].Note, v), dist = Distance(_corners[0].Metres, v);
            if (!ReferenceEquals(turn, _stripRight.Turn) || !ReferenceEquals(dist, _stripRight.Distance)) _stripRight = (turn, dist, PooledText.Concat(turn, " in ", dist));
            right = _stripRight.Text;
        }
        float gap = 10 * s;
        Span<float> sizes = stackalloc float[3];
        sizes[0] = any ? 40 * s : -1;
        sizes[1] = any ? 38 * s : -1;
        sizes[2] = _general.Count > 0 ? GeneralHeight(s, any) : -1;
        float total = Total(sizes, gap), bodyH = total + 22 * s - 12 * p.Density;
        p.NeedBelow(p.HeaderBody(), bodyH);
        var body = p.Header("Notes", right, lit ? p.P.AccentText : p.P.Text, bodyH).Inflated(8 * p.Density, 6 * p.Density);
        var inner = RectangleF.FromLTRB(body.X + 12 * s, body.Y + 10 * s, body.Right - 12 * s, body.Bottom - 12 * s);
        Span<RectangleF> parts = stackalloc RectangleF[3];
        p.Arrange(v, "notes.strip", new RectangleF(inner.X, inner.Y, inner.Width, total), false, gap, StripParts, sizes, parts);
        if (any)
        {
            var strip = parts[0];
            float left = strip.X + 8 * s, span = Math.Max(1, strip.Width - 16 * s);
            p.Fill(new RectangleF(left, strip.Y + 27 * s, (float)(Math.Min(ahead, StripSpan) / StripSpan) * span, 6 * s), HudPalette.Alpha(p.P.Accent, 56), 3 * s);
            p.Fill(new RectangleF(left, strip.Y + 29 * s, span, 2 * s), p.P.LineStrong);
            int shown = Shown(v, _corners.Count);
            for (int i = shown - 1; i >= 0; i--)
            {
                var (note, metres) = _corners[i];
                if (metres > StripSpan) continue;
                bool on = i == 0 && lit;
                int alpha = StripAlpha(metres);
                float x = left + (float)(metres / StripSpan) * span;
                p.Text(Turn(note, v), p.SmallBold, HudPalette.Alpha(on ? p.P.Heading : p.P.Muted, alpha), new RectangleF(x - 16 * s, strip.Y + 2 * s, 32 * s, 16 * s), HAlign.Center, VAlign.Top, false);
                var c = on ? p.P.AccentText : p.P.Warn;
                if (p.P.Dark && !p.ReducedGlow) p.Dot(x, strip.Y + 30 * s, 8 * s, HudPalette.Alpha(on ? p.P.Accent : p.P.Warn, alpha / 5));
                p.Dot(x, strip.Y + 30 * s, 5 * s, HudPalette.Alpha(c, alpha));
            }
            MapMarks.NowDot(p, strip.X + 8 * s, strip.Y + 30 * s, 6 * s);
            var noteRow = parts[1];
            float bw = 36 * s, bh = Math.Min(26 * s, noteRow.Height);
            Badge(p, new RectangleF(noteRow.X, noteRow.Y + Math.Min(4 * s, noteRow.Height - bh), bw, bh), Turn(_corners[0].Note, v), lit, 14);
            var stripText = RectangleF.FromLTRB(noteRow.X + bw + 10 * s, noteRow.Y, noteRow.Right, noteRow.Bottom);
            if (Tagged(_corners[0].Note)) stripText = IconBefore(p, _corners[0].Note, new RectangleF(stripText.X, stripText.Y, stripText.Width, Math.Min(stripText.Height, 18.75f * s)), 16 * s) with { Height = stripText.Height };
            TwoLines(p, _corners[0].Note.Text, lit ? p.Bold : p.Body, lit ? p.P.Heading : p.P.Text, stripText, 18.75f * s, false);
        }
        if (_general.Count > 0) DrawGeneral(p, inner, parts[2], s, any, Leads(parts, 2));
    }

    private void DrawList(HudPainter p, HudView v)
    {
        float s = K * p.Density;
        int ahead = v.Options.Int("ahead");
        float rowH = 30 * s, gap = 3 * s, lineH = 26 * s;
        int shown = Shown(v, ListRows), count = _general.Count;
        Span<float> sizes = stackalloc float[2];
        sizes[0] = shown > 0 ? shown * (rowH + gap) - gap : -1;
        sizes[1] = count > 0 ? count * (lineH + gap) + (shown > 0 ? 6 * s + 1 : -gap) : -1;
        float total = Total(sizes, gap), bodyH = total + 14 * s - 12 * p.Density;
        p.NeedBelow(p.HeaderBody(), bodyH);
        var body = p.Header("Notes", v.Options.Bool("tag") ? v.Frame.Session.TrackDisplayName : null, null, bodyH).Inflated(8 * p.Density, 6 * p.Density);
        var inner = RectangleF.FromLTRB(body.X + 8 * s, body.Y + 6 * s, body.Right - 8 * s, body.Bottom - 8 * s);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "notes.list", new RectangleF(inner.X, inner.Y, inner.Width, total), false, gap, ListParts, sizes, parts);
        if (shown > 0)
        {
            float distW = 58 * s;
            for (int i = 0; i < shown; i++) distW = Math.Max(distW, p.Measure(Distance(_corners[i].Metres, v), p.SmallBold) + 2);
            Span<RectangleF> cols = stackalloc RectangleF[3];
            p.Arrange(v, "notes.list.row", RectangleF.FromLTRB(inner.X + 8 * s, parts[0].Y, inner.Right - 8 * s, parts[0].Bottom), true, 8 * s, RowParts, stackalloc float[] { 26 * s, 0, distW }, cols);
            float y = parts[0].Y;
            for (int i = 0; i < shown; i++)
            {
                var (note, metres) = _corners[i];
                bool on = i == 0 && metres <= ahead;
                int alpha = ListAlpha(metres, ahead, on);
                var row = new RectangleF(inner.X, y, inner.Width, rowH);
                if (on)
                {
                    p.Gradient(row, HudPalette.Alpha(p.P.Accent, 115), HudPalette.Alpha(p.P.Accent, 25));
                    p.Fill(new RectangleF(row.X, row.Y, 3 * s, row.Height), p.P.AccentText);
                }
                p.Text(Turn(note, v), p.SmallBold, HudPalette.Alpha(on ? p.P.Heading : p.P.Muted, alpha), new RectangleF(cols[0].X, row.Y, cols[0].Width, rowH), HAlign.Left);
                p.Text(Distance(metres, v), p.SmallBold, HudPalette.Alpha(on ? p.P.Heading : i == 0 ? p.P.Text : p.P.Muted, alpha), new RectangleF(cols[2].X, row.Y, cols[2].Width, rowH), HAlign.Right);
                p.Text(note.Text, p.Font(12.5f, on), HudPalette.Alpha(on ? p.P.Heading : p.P.Text, alpha), IconBefore(p, note, new RectangleF(cols[1].X, row.Y, cols[1].Width, rowH), 15 * s, alpha), HAlign.Left);
                y += rowH + gap;
            }
        }
        if (count > 0)
        {
            var box = parts[1];
            bool rule = shown > 0, ruleBelow = rule && Leads(parts, 1);
            float y = box.Y;
            if (rule && !ruleBelow)
            {
                y += 3 * s;
                Rule(p, inner.X + 2 * s, inner.Right - 2 * s, y);
                y += 1 + 3 * s + gap;
            }
            for (int i = 0; i < count; i++)
            {
                GeneralLine(p, _general[i], new RectangleF(inner.X + 8 * s, y, Math.Max(0, inner.Width - 16 * s), lineH));
                y += lineH + gap;
            }
            if (ruleBelow) Rule(p, inner.X + 2 * s, inner.Right - 2 * s, y + 3 * s);
        }
    }

    private static readonly string[] BubbleParts = { "next", "general" };
    private static readonly string[] BubbleRow = { "turn", "bubble" };
    private static readonly string[] SubtitleParts = { "turn", "text", "distance" };

    private const double PulsePeriod = 1.6;

    private void DrawBubble(HudPainter p, HudView v)
    {
        float s = K * p.Density, w = p.Bounds.Width, gap = 8 * s, noteH = 32 * s, lineH = 18.75f * s;
        int ahead = v.Options.Int("ahead");
        bool any = _corners.Count > 0;
        int count = _general.Count;
        float bubbleH = 2 * lineH + 20 * s;
        Span<float> sizes = stackalloc float[2];
        sizes[0] = any ? bubbleH : -1;
        sizes[1] = count > 0 ? count * noteH + (count - 1) * gap : -1;
        float total = Total(sizes, gap);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "notes.bubble", new RectangleF(0, 0, w, total), false, gap, BubbleParts, sizes, parts);
        if (any)
        {
            var (note, metres) = _corners[0];
            bool lit = metres <= ahead;
            string turn = Turn(note, v);
            float disc = 38 * s;
            Span<RectangleF> cells = stackalloc RectangleF[2];
            p.Arrange(v, "notes.bubble.next", parts[0], true, 12 * s, BubbleRow, stackalloc float[] { disc, 0 }, cells);
            float cy = parts[0].Y + parts[0].Height / 2;
            var turnBox = cells[0];
            float tcx = turnBox.X + turnBox.Width / 2;
            if (p.IsPreview && v.Frame.Simulated && !p.ReducedMotion)
            {
                float wave = (float)(v.Now % PulsePeriod / PulsePeriod);
                p.Dot(tcx, cy, disc / 2 + (2 + 7 * wave) * s, HudPalette.Alpha(p.P.Accent, (int)(110 * (1 - wave))));
            }
            else if (lit && p.P.Dark && !p.ReducedGlow) p.Dot(tcx, cy, disc / 2 + 3 * s, HudPalette.Alpha(p.P.Accent, 60));
            p.Dot(tcx, cy, disc / 2, lit ? p.P.Accent : p.Solid(p.Raised(0.12), 235));
            var ink = lit ? p.P.OnAccent : p.P.Heading;
            var discText = new RectangleF(turnBox.X + 2 * s, cy - disc / 2, turnBox.Width - 4 * s, disc);
            if (p.DisplaySize(turn, 15).Width <= discText.Width) p.Display(turn, 15, ink, discText, HAlign.Center, VAlign.Center);
            else p.Text(turn, p.SmallBold, ink, discText, HAlign.Center);
            var body = cells[1];
            bool left = turnBox.X < body.X;
            float radius = p.Look.Corner > 0 ? 10 * s : 0, tail = 9 * s;
            var bubble = body;
            var fill = p.Solid(lit ? HudPalette.Mix(p.PanelColor, p.P.Accent, 0.22) : p.Raised(0.04), 240);
            float edge = left ? bubble.X + 0.5f : bubble.Right - 0.5f, tip = left ? bubble.X - tail : bubble.Right + tail;
            _tri[0] = new PointF(edge, cy - 7 * s);
            _tri[1] = new PointF(edge, cy + 7 * s);
            _tri[2] = new PointF(tip, cy);
            p.G.FillPolygon(p.Brush(fill), _tri);
            p.Fill(bubble, fill, radius);
            if (lit) p.Fill(new RectangleF(left ? bubble.X : bubble.Right - 3 * s, bubble.Y + radius, 3 * s, bubble.Height - radius * 2), p.P.AccentText);
            var inner = bubble.Inflated(-12 * s, -10 * s);
            string dist = Distance(metres, v);
            var distFont = p.Font(12.5f, true);
            float distW = p.Measure(dist, distFont) + 2;
            p.Text(dist, distFont, lit ? p.P.AccentText : p.P.Muted, new RectangleF(inner.Right - distW, inner.Y, distW, lineH), HAlign.Right, VAlign.Center, false);
            var textBox = RectangleF.FromLTRB(inner.X, inner.Y, inner.Right - distW - 8 * s, inner.Bottom);
            if (Tagged(note)) textBox = IconBefore(p, note, textBox with { Height = lineH }, 16 * s) with { Height = textBox.Height };
            TwoLines(p, note.Text, lit ? p.Bold : p.Body, lit ? p.P.Heading : p.P.Text, textBox, lineH, true);
        }
        float y = parts[1].Y;
        for (int i = 0; i < count; i++)
        {
            var row = new RectangleF(0, y, w, noteH);
            p.Panel(row);
            GeneralLine(p, _general[i], new RectangleF(12 * s, row.Y, Math.Max(0, w - 24 * s), row.Height));
            y = row.Bottom + gap;
        }
        p.Need(w, total);
    }

    private void DrawSubtitle(HudPainter p, HudView v)
    {
        float s = K * p.Density, w = p.Bounds.Width, padX = 16 * s, padY = 7 * s, gap = 10 * s;
        int ahead = v.Options.Int("ahead");
        bool corner = _corners.Count > 0;
        var note = corner ? _corners[0].Note : _general[0];
        bool lit = corner && _corners[0].Metres <= ahead;
        string turn = corner ? Turn(note, v) : "";
        string dist = corner ? Distance(_corners[0].Metres, v) : "";
        var font = p.Font(16f, true);
        var tagFont = p.Font(16f, true);
        float lineH = p.LineHeight(font) + 2 * s;
        float icon = Tagged(note) ? 18 * s + 7 * s : 0;
        float turnW = turn.Length > 0 ? p.Measure(turn, tagFont) + 2 : -1;
        float distW = dist.Length > 0 ? p.Measure(dist, p.SmallBold) + 2 : -1;
        float fixedW = Math.Max(0, turnW) + Math.Max(0, distW) + (turnW > 0 ? gap : 0) + (distW > 0 ? gap : 0);
        float room = Math.Max(40 * s, w - padX * 2 - fixedW - icon);
        var (first, rest) = Lines(p, note.Text, font, room);
        int lines = rest.Length > 0 ? 2 : 1;
        float textW = Math.Min(room, Math.Max(p.Measure(first, font), rest.Length > 0 ? p.Measure(rest, font) : 0) + 2) + icon;
        float bandW = Math.Min(w, fixedW + textW + padX * 2), bandH = lines * lineH + padY * 2;
        p.Need(w, bandH);
        var band = new RectangleF((w - bandW) / 2, Math.Max(0, p.Bounds.Bottom - bandH), bandW, bandH);
        p.Fill(band, HudPalette.Alpha(HudPalette.Mix(p.P.Bg, Color.Black, 0.5), 200), p.Look.Corner > 0 ? 4 * s : 0);
        if (lit) p.Fill(new RectangleF(band.X, band.Bottom - 2 * s, band.Width, 2 * s), p.P.AccentText);
        Span<RectangleF> cells = stackalloc RectangleF[3];
        p.Arrange(v, "notes.subtitle", band.Inflated(-padX, -padY), true, gap, SubtitleParts, stackalloc float[] { turnW, textW, distW }, cells);
        if (turnW > 0) p.Text(turn, tagFont, lit ? p.P.AccentText : p.P.Muted, new RectangleF(cells[0].X, cells[0].Y, cells[0].Width, lineH), HAlign.Left, VAlign.Center, false);
        if (distW > 0) p.Text(dist, p.SmallBold, p.P.Muted, new RectangleF(cells[2].X, cells[2].Y, cells[2].Width, lineH), HAlign.Right, VAlign.Center, false);
        var text = cells[1];
        if (icon > 0) text = IconBefore(p, note, text with { Height = lineH }, 18 * s) with { Height = text.Height };
        var ink = lit || !corner ? p.P.Heading : p.P.Text;
        p.Text(first, font, ink, new RectangleF(text.X, text.Y, text.Width, lineH), HAlign.Left);
        if (lines == 2) p.Text(rest, font, ink, new RectangleF(text.X, text.Y + lineH, text.Width, lineH), HAlign.Left);
    }
}
