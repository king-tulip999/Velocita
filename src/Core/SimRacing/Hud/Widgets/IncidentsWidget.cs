using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class IncidentsWidget : HudWidget
{
    public const string Budget = "budget", Chips = "chips", Line = "line", Timeline = "timeline", Strikes = "strikes", Gauge = "gauge";
    private const double RowEntrance = 0.35, Flash = 1.4, CellEntrance = 0.4, PinEntrance = 0.45;
    private const int MaxBudgetRows = 12;
    private const float HeroPx = 42f, LeftPx = 26f, LinePx = 24f;

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Budget,
            new HudChoice(Budget, "Budget and latest", "Your count against the limit, how many are left, then the latest incidents"),
            new HudChoice(Chips, "Chips", "Your count against the limit, then a chip with the points of each kind"),
            new HudChoice(Line, "Single line", "Count, a budget bar, how many are left and the latest one in one strip"),
            new HudChoice(Timeline, "Race timeline", "Your count against the limit, then every incident pinned on the race by lap"),
            new HudChoice(Strikes, "Strike boxes", "A box for each incident point the limit allows, filling in the color of the incident that used it"),
            new HudChoice(Gauge, "Limit gauge", "Your count on a dial up to the limit, red near the limit")),
        TitleRow,
        HudOption.Int("count", "Incidents listed", 5, 2, 12),
        HudOption.Bool("titleLap", "Lap in the title", true),
        HudOption.Bool("left", "How many are left", true, "Before the next incident limit"),
        HudOption.Bool("budgetBar", "Budget bar", true),
        HudOption.Bool("latest", "Latest incident", true),
        HudOption.Bool("pinPoints", "Points on each incident", true),
        HudOption.Bool("split", "Type split", false, "How many 1x, 2x and 4x incidents you've had, counted from when the overlay first saw the session"),
    };

    public static bool Splits(string style) => style is Budget or Timeline or Strikes or Gauge;

    private static readonly string[] Names = { "", "Off track", "Loss of control", "", "Car contact" };
    private static readonly string[] LowerNames = { "", "off track", "loss of control", "", "car contact" };
    private static readonly int[] KindPoints = { 1, 2, 4, 0 };
    private readonly int[] _kindTotals = new int[4];

    internal static string Name(int points) => points switch
    {
        1 or 2 or 4 => Names[points],
        _ => RaceFormat.Count(points, "incident point"),
    };

    private static string LowerName(int points) => points is 1 or 2 or 4 ? LowerNames[points] : RaceFormat.Count(points, "incident point");

    public override void Draw(HudPainter p, HudView v)
    {
        string style = v.Options.Choice("style");
        Prepare(p, v);
        if (style == Line)
        {
            if (DrawWaiting(p, v)) return;
            DrawLine(p, v);
            return;
        }
        if (DrawWaiting(p, v, "Incidents")) return;
        switch (style)
        {
            case Chips: DrawChips(p, v); break;
            case Timeline: DrawTimeline(p, v); break;
            case Strikes: DrawStrikes(p, v); break;
            case Gauge: DrawGauge(p, v); break;
            default: DrawBudget(p, v); break;
        }
    }

    private static int Total(HudView v) => v.Frame.Incidents ?? 0;

    private static readonly int[] SamplePoints = { 1, 2, 1, 4, 2 };
    private const int SampleBase = 3;
    private const double SampleStep = 3;
    private readonly List<IncidentRecord> _sample = new(SamplePoints.Length);
    private bool _sampled;
    private int _sampleTotal;

    private void Prepare(HudPainter p, HudView v)
    {
        _sampled = p.IsPreview && !p.ReducedMotion;
        if (!_sampled) return;
        _sample.Clear();
        int steps = SamplePoints.Length + 1;
        double now = v.Now;
        long step = (long)Math.Floor(now / SampleStep);
        int shown = (int)(step % steps);
        double cycleStart = (step - shown) * SampleStep;
        double session = v.Frame.SessionTime ?? now;
        int lap = v.Frame.Lap ?? 8;
        int total = SampleBase;
        for (int j = 0; j < shown; j++)
        {
            total += SamplePoints[j];
            double age = now - (cycleStart + (j + 1) * SampleStep);
            _sample.Add(new IncidentRecord(session - age, Math.Max(1, lap - 2 * (shown - 1 - j)), j % 3, SamplePoints[j], total));
        }
        _sampleTotal = total;
    }

    private IReadOnlyList<IncidentRecord> List(HudView v) => _sampled ? _sample : v.Race.Incidents;

    private int Count(HudView v) => _sampled ? _sampleTotal : Total(v);

    private int? CountOf(HudView v) => _sampled ? _sampleTotal : v.Frame.Incidents;

    private int? LimitOf(HudView v) => v.Frame.Session.NextIncidentLimit(Count(v));

    private static int? Limit(HudView v) => v.Frame.Session.NextIncidentLimit(Total(v));

    internal static int Margin(HudView v) => v.Race.Alerts.Threshold("incidents.limit") is >= 1 and var t ? (int)Math.Round(t) : IncidentBudget.DefaultMargin;

    private static bool RulesKnown(HudView v) => v.Frame.Session.Sessions.Count > 0;

    internal static BudgetState StateOf(HudView v) => IncidentBudget.State(Total(v), Limit(v), Margin(v));

    private static (Color Fill, Color Text) Kind(HudPainter p, int points) =>
        points >= 4 ? (p.P.Danger, p.P.DangerText) : points >= 2 ? (p.P.Defend, HudPalette.Mix(p.P.Defend, p.P.Heading, 0.3)) : (p.P.Warn, p.P.WarnText);

    internal static Color StateText(HudPainter p, BudgetState state, Color clear) => state switch
    {
        BudgetState.Over => p.P.DangerText,
        BudgetState.Warn => p.P.WarnText,
        _ => clear,
    };

    private static Color StateFill(HudPainter p, BudgetState state) => state switch
    {
        BudgetState.Over => p.P.Danger,
        BudgetState.Warn => p.P.Warn,
        _ => p.P.Good,
    };

    private static string NoLimitText(HudView v) => RulesKnown(v) ? "No limit" : "Limit unknown";

    private static double Age(HudView v, IncidentRecord e) => v.Frame.SessionTime is { } now ? Math.Max(0, now - e.SessionTime) : double.PositiveInfinity;

    private static float Ease(HudPainter p, double age, double seconds)
    {
        if (p.ReducedMotion || age >= seconds) return 1;
        double x = Math.Clamp(age / seconds, 0, 1);
        return (float)(1 - Math.Pow(1 - x, 3));
    }

    private static float Pop(HudPainter p, double age)
    {
        if (p.ReducedMotion || age >= PinEntrance) return 1;
        double x = Math.Clamp(age / PinEntrance, 0, 1);
        return (float)(x < 0.7 ? 0.3 + 0.85 * (x / 0.7) : 1.15 - 0.15 * ((x - 0.7) / 0.3));
    }

    private static void Flashed(HudPainter p, HudView v, IncidentRecord e, RectangleF r)
    {
        double age = Age(v, e);
        if (p.NoFlash || age >= Flash) return;
        p.Fill(r, HudPalette.Alpha(p.P.Danger, (int)(60 * (1 - age / Flash))));
    }

    private static float Slide(HudPainter p, HudView v, IncidentRecord e) => (1 - Ease(p, Age(v, e), RowEntrance)) * -6 * p.Density;

    private static string Clock(HudView v, double sessionTime) =>
        HudBits.TimeLeftAt(v.Frame, sessionTime) is { } left ? PooledText.Concat(RaceFormat.Clock(left), " left") : RaceFormat.Clock(sessionTime);

    private static string Where(HudView v, IncidentRecord e) =>
        e.Lap is { } lap ? PooledText.Concat(PooledText.Number("Lap ", lap, " · S", e.Sector + 1, " · "), Clock(v, e.SessionTime)) : PooledText.Concat(PooledText.Number("S", e.Sector + 1, " · "), Clock(v, e.SessionTime));

    private static string LapRight(HudView v) => v.Options.Bool("titleLap") && v.Frame.Lap is { } lap ? PooledText.Number("Lap ", lap) : "";

    private static void Empty(HudPainter p, RectangleF r) => p.Text("No incidents", p.Small, p.P.Faint, r, HAlign.Center, VAlign.Center);

    private static float RowHeight(HudPainter p) => p.LineHeight(p.Small) + 12 * p.Density;

    private static float HeroHeight(HudPainter p) => p.LineHeight(p.Label) + p.DisplaySize("0", HeroPx).Height + 12 * p.Density;

    private static float CellsHeight(HudPainter p) => 9 * p.Density + 12 * p.Density;

    private void Hero(HudPainter p, HudView v, RectangleF r)
    {
        bool showLeft = v.Options.Bool("left");
        float d = p.Density;
        int total = Count(v);
        int? limit = LimitOf(v);
        var state = IncidentBudget.State(total, limit, Margin(v));
        float lh = p.LineHeight(p.Label);
        float top = r.Y + 6 * d;
        p.Text(p.LabelText("Your incidents"), p.Label, p.LabelColor, new RectangleF(r.X, top, r.Width * 0.5f, lh), HAlign.Left, VAlign.Center, false);
        string big = CountOf(v) is { } inc ? PooledText.Number("", inc, "x") : RaceFormat.Missing;
        var size = p.DisplaySize(big, HeroPx);
        float bigTop = top + lh + 3 * d;
        p.Display(big, HeroPx, StateText(p, state, p.P.Heading), new RectangleF(r.X, bigTop, size.Width + 2, size.Height), HAlign.Left, VAlign.Top);
        float baseY = bigTop + size.Height;
        var ofFont = p.Font(14f, false);
        float x = r.X + size.Width + 8 * d;
        if (limit is { } lim)
        {
            string of = PooledText.Number("of ", lim, "x limit");
            Baseline(p, of, ofFont, p.P.Muted, x, baseY, p.Measure(of, ofFont) + 2, HAlign.Left);
            x += p.Measure(of, ofFont) + 12 * d;
        }
        if (showLeft || limit is null) Allowance(p, v, total, limit, state, RectangleF.FromLTRB(x, top, r.Right, baseY));
    }

    private static void Baseline(HudPainter p, string text, Font font, Color color, float x, float baseY, float width, HAlign align)
    {
        float cap = font.Size * 0.72f;
        p.Text(text, font, color, new RectangleF(x, baseY - cap / 2 - p.LineHeight(font) / 2, width, p.LineHeight(font)), align, VAlign.Center, false);
    }

    private static void Allowance(HudPainter p, HudView v, int total, int? limit, BudgetState state, RectangleF r)
    {
        float d = p.Density;
        float lh = p.LineHeight(p.Label);
        if (limit is not { } l)
        {
            var nf = p.Font(14f, true);
            Baseline(p, NoLimitText(v), nf, p.P.Muted, r.X, r.Bottom, r.Width, HAlign.Right);
            return;
        }
        int left = l - total;
        string value = left >= 0 ? PooledText.Number("", left, "x") : PooledText.Number("+", -left, "x");
        string label = left > 0 ? "Left before the limit" : left == 0 ? "At the limit" : "Over the limit";
        var size = p.DisplaySize(value, LeftPx);
        string caps = p.LabelText(label);
        float lw = p.Measure(caps, p.Label) + 2;
        if (lw > r.Width) { caps = p.LabelText(left > 0 ? "Left" : label); lw = p.Measure(caps, p.Label) + 2; }
        if (Math.Max(lw, size.Width) > r.Width) return;
        var color = state switch { BudgetState.Over => p.P.DangerText, BudgetState.Warn => p.P.WarnText, _ => p.P.GoodText };
        p.Text(caps, p.Label, p.LabelColor, new RectangleF(r.Right - lw, r.Y, lw, lh), HAlign.Right, VAlign.Center, false);
        p.Display(value, LeftPx, color, new RectangleF(r.Right - size.Width - 1, r.Bottom - size.Height, size.Width + 1, size.Height), HAlign.Right, VAlign.Top);
    }

    private void DrawCells(HudPainter p, HudView v, IReadOnlyList<IncidentRecord> list, int total, int? limit, RectangleF bar)
    {
        float d = p.Density, gap = 2 * d, radius = p.Look.Corner > 0 ? 2 * d : 0;
        var w = IncidentBudget.Window(total, limit);
        float cw = Math.Max(1, (bar.Width - gap * (w.Size - 1)) / w.Size), step = cw + gap;
        var empty = HudPalette.Alpha(p.P.Text, 18);
        var fill = StateFill(p, IncidentBudget.State(total, limit, Margin(v)));
        float shift = 0, grow = 1;
        int newestStart = -1;
        if (list.Count > 0)
        {
            var newest = list[^1];
            float k = Ease(p, Age(v, newest), CellEntrance);
            newestStart = total - newest.Points;
            grow = k;
            if (w.First > 0) shift = Math.Min(newest.Points, w.First) * (1 - k);
        }
        int from = Math.Max(0, w.First - (int)Math.Ceiling(shift));
        float X(int point) => bar.X + (point - w.First + shift) * step;
        var clip = p.G.Save();
        p.G.SetClip(new RectangleF(bar.X - 3 * d, bar.Y - 3 * d, bar.Width + 6 * d, bar.Height + 6 * d));
        for (int point = from; point < w.First + w.Size; point++)
        {
            if (point >= total && w.Limit is null) break;
            float x = X(point);
            var cell = new RectangleF(x, bar.Y, cw, bar.Height);
            if (point >= total)
            {
                p.Fill(cell, empty, radius);
                continue;
            }
            if (point >= newestStart && newestStart >= 0) cell.Width = Math.Max(0.5f, cw * grow);
            int fromLeft = point - w.First;
            var c = w.First > 0 && fromLeft < 2 ? HudPalette.Alpha(fill, fromLeft <= 0 ? 90 : 180) : fill;
            p.Glow(cell, c, radius);
            p.Fill(cell, c, radius);
        }
        if (w.Limit is { } l && total > l)
        {
            float mx = X(l) - gap / 2;
            if (mx > bar.X + 1 && mx < bar.Right - 1) p.Fill(new RectangleF(mx - d, bar.Y - 2 * d, 2 * d, bar.Height + 4 * d), p.P.Heading, d);
        }
        p.G.Restore(clip);
    }

    private static void Badge(HudPainter p, int points, RectangleF r, Font font, string? label = null)
    {
        var (fill, text) = Kind(p, points);
        p.Fill(r, HudPalette.Alpha(fill, p.P.Dark ? 64 : 54), p.CornerRadius(4));
        p.Text(label ?? PooledText.Number("", points, "x"), font, text, r, HAlign.Center, VAlign.Center, false);
    }

    private static readonly string[] BudgetParts = { "total", "cells", "split", "list" };

    private void DrawBudget(HudPainter p, HudView v)
    {
        float d = p.Density;
        var area = p.Header("Incidents", LapRight(v), p.P.Muted);
        var list = List(v);
        int total = Count(v);
        int? limit = LimitOf(v);
        float heroH = HeroHeight(p), cellsH = v.Options.Bool("budgetBar") ? CellsHeight(p) : 0, rowH = RowHeight(p);
        int count = v.Options.Int("count");
        float splitH = v.Options.Bool("split") ? SplitHeight(p) : -1;
        p.NeedBelow(area, heroH + cellsH + Math.Max(0, splitH) + rowH * Math.Min(count, 3));
        Span<RectangleF> boxes = stackalloc RectangleF[4];
        p.Arrange(v, "incidents.budget", area, false, 0, BudgetParts, stackalloc float[] { heroH, cellsH > 0 ? cellsH : -1, splitH, 0 }, boxes);
        Hero(p, v, boxes[0]);
        if (cellsH > 0) DrawCells(p, v, list, total, limit, new RectangleF(area.X, boxes[1].Y + 4 * d, area.Width, 9 * d));
        if (splitH > 0) Split(p, list, boxes[2]);
        var rows = boxes[3];
        float y = rows.Y;
        if (list.Count == 0) { Empty(p, new RectangleF(area.X, y, area.Width, Math.Max(rowH, rows.Bottom - y))); return; }
        var font = p.Font(13f, true);
        float gap = 10 * d, pillW = p.Measure("4x", font) + 14 * d, pillH = Math.Min(rowH - 8 * d, p.LineHeight(font) + 2 * d);
        var clip = p.G.Save();
        p.G.SetClip(new RectangleF(area.X - 8 * d, y, area.Width + 16 * d, Math.Max(0, rows.Bottom - y)));
        for (int n = 0, i = list.Count - 1; i >= 0 && n < Math.Min(count, MaxBudgetRows); i--, n++)
        {
            if (y + rowH > rows.Bottom + 1) break;
            var e = list[i];
            var r = new RectangleF(area.X, y + Slide(p, v, e), area.Width, rowH);
            p.Line(area.X - 8 * d, MathF.Round(y) + 0.5f, area.Right + 8 * d, MathF.Round(y) + 0.5f, p.P.Line, 1);
            Flashed(p, v, e, new RectangleF(area.X - 8 * d, r.Y, area.Width + 16 * d, rowH));
            Badge(p, e.Points, new RectangleF(r.X, r.Y + (rowH - pillH) / 2, pillW, pillH), font);
            string where = Where(v, e);
            float ww = p.Measure(where, p.Small) + 1;
            p.Text(where, p.Small, p.P.Muted, new RectangleF(r.Right - ww, r.Y, ww, rowH), HAlign.Right, VAlign.Center, false);
            float nx = r.X + pillW + gap;
            p.Text(Name(e.Points), p.SmallBold, n == 0 ? p.P.Heading : p.P.Text, new RectangleF(nx, r.Y, Math.Max(0, r.Right - ww - gap - nx), rowH), HAlign.Left, VAlign.Center);
            y += rowH;
        }
        p.G.Restore(clip);
    }

    private static readonly string[] ChipsParts = { "total", "cells", "kinds" };

    private void DrawChips(HudPainter p, HudView v)
    {
        float d = p.Density;
        var area = p.Header("Incidents", LapRight(v), p.P.Muted);
        var list = List(v);
        int total = Count(v);
        int? limit = LimitOf(v);
        float heroH = HeroHeight(p), cellsH = v.Options.Bool("budgetBar") ? CellsHeight(p) : 0, chipH = 22 * d;
        p.NeedBelow(area, heroH + cellsH + chipH + 4 * d);
        Span<RectangleF> boxes = stackalloc RectangleF[3];
        p.Arrange(v, "incidents.chips", area, false, 0, ChipsParts, stackalloc float[] { heroH, cellsH > 0 ? cellsH : -1, 0 }, boxes);
        Hero(p, v, boxes[0]);
        if (cellsH > 0) DrawCells(p, v, list, total, limit, new RectangleF(area.X, boxes[1].Y + 4 * d, area.Width, 9 * d));
        var room = boxes[2];
        if (list.Count == 0) { Empty(p, room); return; }
        Array.Clear(_kindTotals);
        foreach (var e in list)
        {
            int k = e.Points switch { 1 => 0, 2 => 1, 4 => 2, _ => 3 };
            _kindTotals[k] += e.Points;
        }
        var font = p.SmallBold;
        float x = room.X, y = room.Y + 2 * d, gap = 5 * d;
        for (int k = 0; k < 4; k++)
        {
            if (_kindTotals[k] == 0) continue;
            int pts = _kindTotals[k];
            string badge = PooledText.Number("", pts, "x");
            string name = k < 3 ? Names[KindPoints[k]] : "Other";
            float bw = p.Measure(badge, font) + 10 * d, nw = p.Measure(name, p.Small) + 2;
            float w = 4 * d + bw + 6 * d + nw + 10 * d;
            if (x + w > room.Right + 0.5f)
            {
                x = room.X;
                y += chipH + gap;
            }
            if (y + chipH > room.Bottom + 1) break;
            var chip = new RectangleF(x, y, w, chipH);
            p.Fill(chip, HudPalette.Alpha(p.P.Heading, p.P.Dark ? 16 : 22), p.Look.Corner > 0 ? chipH / 2 : 0);
            int shade = pts >= 4 ? 4 : pts >= 2 ? 2 : 1;
            Badge(p, shade, new RectangleF(chip.X + 4 * d, chip.Y + 3 * d, bw, chipH - 6 * d), font, badge);
            p.Text(name, p.Small, p.P.Text, new RectangleF(chip.X + 4 * d + bw + 6 * d, chip.Y, nw, chipH), HAlign.Left, VAlign.Center, false);
            x += w + gap;
        }
    }

    private static readonly string[] LineParts = { "total", "bar", "left", "latest" };
    private const string LineLabel = "INCIDENTS", LatestPrefix = "Latest: ";

    private void DrawLine(HudPainter p, HudView v)
    {
        float d = p.Density;
        p.Need(p.Bounds.Width, 44 * d);
        var line = new RectangleF(p.Bounds.X, p.Bounds.Y, p.Bounds.Width, Math.Min(p.Bounds.Height, MathF.Ceiling(44 * d)));
        p.Panel(line);
        var area = line.Inflated(-12 * d, -4 * d);
        var list = List(v);
        int total = Count(v);
        int? limit = LimitOf(v);
        var state = IncidentBudget.State(total, limit, Margin(v));
        string count = CountOf(v) is { } inc ? PooledText.Number("", inc, "x") : RaceFormat.Missing;
        string of = limit is { } lim ? PooledText.Number("of ", lim, "x") : NoLimitText(v);
        var countSize = p.DisplaySize(count, LinePx);
        float labelW = p.Measure(LineLabel, p.Label) + 2;
        float totalW = labelW + 10 * d + countSize.Width + 8 * d + p.Measure(of, p.Small) + 12 * d;
        string leftValue = limit is { } l2 ? PooledText.Number("", Math.Abs(l2 - total), "x") : "";
        string leftWord = limit is { } l3 ? l3 - total >= 0 ? " left" : " over" : "";
        var leftFont = p.Font(16f, true);
        float leftW = leftValue.Length > 0 && v.Options.Bool("left") ? p.Measure(leftValue, leftFont) + p.Measure(leftWord, p.Small) + 14 * d : -1;
        IncidentRecord? last = list.Count > 0 ? list[^1] : null;
        string latest = last is { } le
            ? PooledText.Concat(LatestPrefix, PooledText.Number("", le.Points, "x "), le.Lap is { } ll ? PooledText.Concat(LowerName(le.Points), PooledText.Number(", lap ", ll)) : LowerName(le.Points))
            : "No incidents yet";
        float latestW = p.Measure(latest, p.Small) + 14 * d;
        float barMin = 60 * d;
        bool showLatest = v.Options.Bool("latest") && area.Width - totalW - Math.Max(0, leftW) - latestW >= barMin;
        bool showLeft = leftW > 0 && area.Width - totalW - leftW >= barMin;
        bool showBar = limit is not null && v.Options.Bool("budgetBar") && area.Width - totalW - (showLeft ? leftW : 0) - (showLatest ? latestW : 0) >= 30 * d;
        Span<RectangleF> boxes = stackalloc RectangleF[4];
        p.Arrange(v, "incidents.line", area, true, 0, LineParts, stackalloc float[] { totalW, showBar ? 0 : -1, showLeft ? leftW : -1, showLatest ? latestW : -1 }, boxes);
        float cy = area.Y + area.Height / 2;
        var tb = boxes[0];
        p.Text(LineLabel, p.Label, p.LabelColor, new RectangleF(tb.X, tb.Y, labelW, tb.Height), HAlign.Left, VAlign.Center, false);
        float cx = tb.X + labelW + 10 * d;
        p.Display(count, LinePx, StateText(p, state, p.P.Heading), new RectangleF(cx, cy - countSize.Height / 2, countSize.Width + 1, countSize.Height), HAlign.Left, VAlign.Top);
        p.Text(of, p.Small, p.P.Muted, new RectangleF(cx + countSize.Width + 8 * d, tb.Y, Math.Max(0, tb.Right - cx - countSize.Width - 8 * d), tb.Height), HAlign.Left, VAlign.Center, false);
        if (showBar && limit is { } bl)
        {
            var bb = boxes[1];
            double shown = last is { } ne ? total - ne.Points * (1 - Ease(p, Age(v, ne), CellEntrance)) : total;
            p.Bar(new RectangleF(bb.X + 2 * d, cy - 3.5f * d, Math.Max(0, bb.Width - 14 * d), 7 * d), Math.Clamp(shown / Math.Max(1, bl), 0, 1), StateFill(p, state));
        }
        if (showLeft)
        {
            var lb = boxes[2];
            float vw = p.Measure(leftValue, leftFont);
            var color = state switch { BudgetState.Over => p.P.DangerText, BudgetState.Warn => p.P.WarnText, _ => p.P.GoodText };
            p.Text(leftValue, leftFont, color, new RectangleF(lb.X, lb.Y, vw + 2, lb.Height), HAlign.Left, VAlign.Center, false);
            p.Text(leftWord, p.Small, p.P.Muted, new RectangleF(lb.X + vw, lb.Y, Math.Max(0, lb.Width - vw), lb.Height), HAlign.Left, VAlign.Center, false);
        }
        if (showLatest)
        {
            var nb = boxes[3];
            if (last is { } fe) Flashed(p, v, fe, new RectangleF(nb.X, nb.Y + 2 * d, nb.Width, Math.Max(0, nb.Height - 4 * d)));
            p.Text(latest, p.Small, p.P.Text, new RectangleF(nb.X + 2 * d, nb.Y, nb.Width - 2 * d, nb.Height), HAlign.Right, VAlign.Center, false);
        }
    }

    private static readonly string[] TimelineParts = { "total", "split", "timeline" };
    private const string NowLabel = "now";

    private void DrawTimeline(HudPainter p, HudView v)
    {
        float d = p.Density;
        var f = v.Frame;
        var area = p.Header("Incidents", "over the race", p.P.Muted);
        var list = List(v);
        float heroH = HeroHeight(p), tlH = 74 * d, splitH = v.Options.Bool("split") ? SplitHeight(p) : -1;
        p.NeedBelow(area, heroH + Math.Max(0, splitH) + tlH);
        double now = (f.LapCompleted ?? 0) + Math.Clamp(f.LapDistPct ?? 0, 0, 1);
        double? avg = LapMath.Stats(v.Race.Laps.Laps, 5)?.Average;
        double span = IncidentBudget.Span(f.CurrentSession?.Laps, f.SessionTimeTotal, avg, now);
        int sectors = Math.Max(1, v.Race.Laps.SectorCount);
        Span<RectangleF> boxes = stackalloc RectangleF[3];
        p.Arrange(v, "incidents.timeline", area, false, 0, TimelineParts, stackalloc float[] { heroH, splitH, 0 }, boxes);
        Hero(p, v, boxes[0]);
        if (splitH > 0) Split(p, list, boxes[1]);
        var room = boxes[2];
        var tl = new RectangleF(area.X + 8 * d, room.Y, area.Width - 16 * d, room.Height);
        var tickFont = p.Font(10.5f, true);
        float labelH = p.LineHeight(tickFont);
        float axisY = MathF.Round(tl.Y + Math.Max(26 * d, tl.Height - labelH - 22 * d));
        var (start, length) = IncidentBudget.TimelineWindow(span, now);
        float X(double laps) => tl.X + (float)((laps - start) / length * tl.Width);
        float thick = 4 * d;
        var track = new RectangleF(tl.X, axisY - thick / 2, tl.Width, thick);
        p.Fill(track, HudPalette.Alpha(p.P.Heading, 30), thick / 2);
        float nx = Math.Clamp(X(now), tl.X, tl.Right);
        if (nx - tl.X > 1) p.Gradient(new RectangleF(tl.X, track.Y, nx - tl.X, thick), HudPalette.Alpha(p.P.Warn, 80), p.P.Warn, thick / 2);
        var clip = p.G.Save();
        p.G.SetClip(new RectangleF(tl.X - 8 * d, tl.Y, tl.Width + 16 * d, tl.Height));
        int step = IncidentBudget.TickStep(length);
        for (int lap = (int)Math.Ceiling(start / step) * step; lap <= start + length + 1e-9; lap += step)
        {
            float tx = X(lap);
            string label = lap == 0 ? "Start" : PooledText.Number("L", lap);
            float lw = p.Measure(label, tickFont);
            float lx = Math.Clamp(tx - lw / 2, tl.X - 4 * d, tl.Right + 4 * d - lw);
            p.Text(label, tickFont, p.P.Faint, new RectangleF(lx, tl.Bottom - labelH, lw + 1, labelH), HAlign.Left, VAlign.Top, false);
        }
        float labelRight = float.NegativeInfinity;
        var ptsFont = p.Font(10.5f, true);
        bool pinPoints = v.Options.Bool("pinPoints");
        foreach (var e in list)
        {
            if (e.Lap is not { } lap) continue;
            double at = IncidentBudget.Position(lap, e.Sector, sectors);
            if (at < start - 0.5 || at > start + length + 0.5) continue;
            float px = X(at), s = Pop(p, Age(v, e));
            var (fill, _) = Kind(p, e.Points);
            float rad = (4 + Math.Min(e.Points, 4) * 1.5f) * d * s;
            if (p.P.Dark && !p.ReducedGlow) p.Dot(px, axisY, rad + 3 * d, HudPalette.Alpha(fill, 60));
            p.Dot(px, axisY, rad, fill);
            if (!pinPoints) continue;
            string pts = PooledText.Number("", e.Points, "x");
            float tw = p.Measure(pts, ptsFont) + 2;
            float left = px - tw / 2;
            if (left < labelRight + 2 * d) continue;
            labelRight = left + tw;
            p.Text(pts, ptsFont, p.P.Heading, new RectangleF(left, axisY - rad - 3 * d - p.LineHeight(ptsFont), tw, p.LineHeight(ptsFont)), HAlign.Center, VAlign.Bottom, false);
        }
        if (p.P.Dark && !p.ReducedGlow) p.Dot(nx, axisY, 7 * d, HudPalette.Alpha(p.P.Warn, 90));
        p.Dot(nx, axisY, 4 * d, p.P.Heading);
        float nw = p.Measure(NowLabel, tickFont) + 2;
        p.Text(NowLabel, tickFont, p.P.Muted, new RectangleF(Math.Clamp(nx - nw / 2, tl.X - 4 * d, tl.Right + 4 * d - nw), axisY + 7 * d, nw, labelH), HAlign.Center, VAlign.Top, false);
        p.G.Restore(clip);
        if (list.Count == 0) p.Text("No incidents", p.Small, p.P.Faint, new RectangleF(tl.X, tl.Y, tl.Width, axisY - tl.Y - 6 * d), HAlign.Center, VAlign.Center);
    }

    private static readonly string[] SplitLabels = { "1x", "2x", "4x" };
    private const string SplitLabel = "BY TYPE";

    private static float SplitHeight(HudPainter p) => 22 * p.Density + 6 * p.Density;

    internal static (int Ones, int Twos, int Fours) TypeCounts(IReadOnlyList<IncidentRecord> list)
    {
        int ones = 0, twos = 0, fours = 0;
        for (int i = 0; i < list.Count; i++)
            switch (list[i].Points)
            {
                case 1: ones++; break;
                case 2: twos++; break;
                case 4: fours++; break;
            }
        return (ones, twos, fours);
    }

    private static void Split(HudPainter p, IReadOnlyList<IncidentRecord> list, RectangleF r)
    {
        float d = p.Density, h = 20 * d, y = r.Y + (r.Height - h) / 2;
        var (ones, twos, fours) = TypeCounts(list);
        var font = p.SmallBold;
        float lw = p.Measure(SplitLabel, p.Label) + 2;
        p.Text(SplitLabel, p.Label, p.LabelColor, new RectangleF(r.X, y, lw, h), HAlign.Left, VAlign.Center, false);
        float x = r.X + lw + 12 * d, bw = p.Measure("4x", font) + 12 * d;
        var countFont = p.Font(15f, true);
        for (int k = 0; k < 3; k++)
        {
            int n = k == 0 ? ones : k == 1 ? twos : fours, pts = k == 0 ? 1 : k == 1 ? 2 : 4;
            string count = PooledText.Number("", n);
            float cw = p.Measure(count, countFont) + 2;
            if (x + bw + 6 * d + cw > r.Right + 0.5f) break;
            var badge = new RectangleF(x, y, bw, h);
            if (n == 0) p.Fill(badge, HudPalette.Alpha(p.P.Text, 16), p.CornerRadius(4));
            else Badge(p, pts, badge, font, SplitLabels[k]);
            if (n == 0) p.Text(SplitLabels[k], font, p.P.Faint, badge, HAlign.Center, VAlign.Center, false);
            p.Text(count, countFont, n == 0 ? p.P.Faint : p.P.Heading, new RectangleF(x + bw + 6 * d, y, cw, h), HAlign.Left, VAlign.Center, false);
            x += bw + 6 * d + cw + 16 * d;
        }
    }

    internal static int PointsAt(IReadOnlyList<IncidentRecord> list, int total, int point)
    {
        int logged = 0;
        for (int i = 0; i < list.Count; i++) logged += Math.Max(0, list[i].Points);
        int at = Math.Max(0, total - logged);
        if (point < at) return 0;
        for (int i = 0; i < list.Count; i++)
        {
            at += Math.Max(0, list[i].Points);
            if (point < at) return list[i].Points;
        }
        return 0;
    }

    internal static (int Rows, int Columns) StrikeGrid(int boxes, float width, float gap, float least)
    {
        boxes = Math.Max(1, boxes);
        for (int rows = 1; rows < boxes; rows++)
        {
            int cols = (boxes + rows - 1) / rows;
            if ((width - gap * (cols - 1)) / cols >= least) return (rows, cols);
        }
        return (boxes, 1);
    }

    private static readonly string[] StrikeParts = { "total", "boxes", "split" };

    private void DrawStrikes(HudPainter p, HudView v)
    {
        float d = p.Density, gap = 4 * d;
        var area = p.Header("Incidents", LapRight(v), p.P.Muted);
        var list = List(v);
        int total = Count(v);
        int? limit = LimitOf(v);
        var w = IncidentBudget.Window(total, limit);
        var (rows, cols) = StrikeGrid(w.Size, area.Width, gap, 16 * d);
        float box = Math.Min(30 * d, (area.Width - gap * (cols - 1)) / cols);
        float gridH = rows * box + (rows - 1) * gap + 8 * d;
        float heroH = HeroHeight(p), splitH = v.Options.Bool("split") ? SplitHeight(p) : -1;
        p.NeedBelow(area, heroH + gridH + Math.Max(0, splitH));
        Span<RectangleF> boxes = stackalloc RectangleF[3];
        p.Arrange(v, "incidents.strikes", area, false, 0, StrikeParts, stackalloc float[] { heroH, gridH, splitH }, boxes);
        Hero(p, v, boxes[0]);
        if (splitH > 0) Split(p, list, boxes[2]);
        var grid = boxes[1];
        float gridW = cols * box + (cols - 1) * gap, x0 = area.X, y0 = grid.Y + 4 * d;
        int warnFrom = limit is { } l ? IncidentBudget.WarnFrom(l, Margin(v)) : int.MaxValue;
        float radius = p.Look.Corner > 0 ? Math.Min(4 * d, box / 4) : 0;
        var state = IncidentBudget.State(total, limit, Margin(v));
        int newestStart = -1;
        float grow = 1;
        IncidentRecord? newest = list.Count > 0 ? list[^1] : null;
        if (newest is { } nr)
        {
            newestStart = total - nr.Points;
            grow = Ease(p, Age(v, nr), CellEntrance);
        }
        for (int i = 0; i < w.Size; i++)
        {
            int point = w.First + i;
            var cell = new RectangleF(x0 + i % cols * (box + gap), y0 + i / cols * (box + gap), box, box);
            if (cell.Bottom > grid.Bottom + 1) break;
            if (point < total)
            {
                int pts = PointsAt(list, total, point);
                var fill = pts > 0 ? Kind(p, pts).Fill : StateFill(p, state);
                if (newestStart >= 0 && point >= newestStart && newest is { } fresh)
                {
                    Flashed(p, v, fresh, cell.Inflated(2 * d, 2 * d));
                    if (grow < 1)
                    {
                        float k = Math.Max(0.05f, grow);
                        p.Fill(cell, HudPalette.Alpha(p.P.Text, 10), radius);
                        cell = cell.Inflated(-box * (1 - k) / 2, -box * (1 - k) / 2);
                    }
                }
                p.Glow(cell, fill, radius);
                p.Fill(cell, fill, radius);
                float inset = cell.Width * 0.24f;
                p.Line(cell.X + inset, cell.Bottom - inset, cell.Right - inset, cell.Y + inset, HudPalette.Alpha(p.P.Bg, 200), Math.Max(1.5f, cell.Width * 0.1f));
                continue;
            }
            bool last = w.Limit is { } lim && point == lim - 1;
            var edge = last ? p.P.Danger : point >= warnFrom - 1 && w.Limit is not null ? p.P.Warn : HudPalette.Alpha(p.P.Text, 60);
            p.Fill(cell, HudPalette.Alpha(p.P.Text, 10), radius);
            p.Outline(cell.Inflated(-0.5f * d, -0.5f * d), last ? edge : HudPalette.Alpha(edge, 150), Math.Max(1, d * (last ? 1.5f : 1)), radius);
        }
        if (gridW < area.Width && limit is null)
            p.Text(NoLimitText(v), p.Small, p.P.Faint, new RectangleF(x0 + gridW + 8 * d, y0, area.Right - x0 - gridW - 8 * d, box), HAlign.Left, VAlign.Center);
    }

    private static readonly string[] GaugeParts = { "gauge", "side" };
    private const float GaugeStart = 150, GaugeSweep = 240;

    internal static float GaugeAngle(double value, double max) => GaugeStart + GaugeSweep * (float)Math.Clamp(max > 0 ? value / max : 0, 0, 1);

    private void DrawGauge(HudPainter p, HudView v)
    {
        float d = p.Density;
        var area = p.Header("Incidents", LapRight(v), p.P.Muted);
        var list = List(v);
        int total = Count(v);
        int? limit = LimitOf(v);
        var state = IncidentBudget.State(total, limit, Margin(v));
        float splitH = v.Options.Bool("split") ? SplitHeight(p) : 0;
        p.NeedBelow(area, Math.Max(118 * d, 70 * d + splitH));
        float size = Math.Min(area.Height, area.Width * 0.5f);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "incidents.gauge", area, true, 14 * d, GaugeParts, stackalloc float[] { size, 0 }, parts);
        var dial = new RectangleF(parts[0].X, area.Y + (area.Height - size) / 2, size, size);
        double max = limit is { } lim ? lim : Math.Max(IncidentBudget.OpenCells, total + 4);
        float stroke = Math.Max(5 * d, size * 0.085f);
        float cx = dial.X + size / 2, cy = dial.Y + size / 2 + size * 0.06f, rad = size / 2 - stroke;
        var ring = new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2);
        p.G.DrawArc(p.FlatPen(HudPalette.Alpha(p.P.Text, 24), stroke), ring, GaugeStart, GaugeSweep);
        if (limit is { } l)
        {
            float from = GaugeAngle(IncidentBudget.WarnFrom(l, Margin(v)), max);
            p.G.DrawArc(p.FlatPen(HudPalette.Alpha(p.P.Danger, 120), stroke), ring, from, GaugeStart + GaugeSweep - from);
        }
        double eased = list.Count > 0 ? total - list[^1].Points * (1 - Ease(p, Age(v, list[^1]), CellEntrance)) : total;
        float at = GaugeAngle(eased, max);
        var fill = StateFill(p, state);
        if (at - GaugeStart > 0.5f)
        {
            if (p.P.Dark && !p.ReducedGlow) p.G.DrawArc(p.FlatPen(HudPalette.Alpha(fill, 45), stroke + 5 * d), ring, GaugeStart, at - GaugeStart);
            p.G.DrawArc(p.FlatPen(fill, stroke * 0.55f), ring, GaugeStart, at - GaugeStart);
        }
        double rads = at * Math.PI / 180;
        float nx = cx + (float)Math.Cos(rads) * (rad + stroke * 0.2f), ny = cy + (float)Math.Sin(rads) * (rad + stroke * 0.2f);
        float ix = cx + (float)Math.Cos(rads) * (rad - stroke * 1.4f), iy = cy + (float)Math.Sin(rads) * (rad - stroke * 1.4f);
        p.Line(ix, iy, nx, ny, p.P.Heading, Math.Max(2, 2.5f * d));
        string big = CountOf(v) is { } inc ? PooledText.Number("", inc, "x") : RaceFormat.Missing;
        float px = Math.Clamp(size * 0.2f / d, 14f, 34f);
        var bs = p.DisplaySize(big, px);
        float lh = p.LineHeight(p.Label);
        p.Display(big, px, StateText(p, state, p.P.Heading), new RectangleF(cx - bs.Width / 2 - 1, cy - bs.Height / 2 - lh / 2, bs.Width + 2, bs.Height), HAlign.Center, VAlign.Top);
        string of = limit is { } l2 ? p.LabelText(PooledText.Number("of ", l2, "x")) : p.LabelText(NoLimitText(v));
        p.Text(of, p.Label, p.LabelColor, new RectangleF(dial.X, cy + bs.Height / 2 - lh / 2 + 3 * d, dial.Width, lh), HAlign.Center, VAlign.Center, false);
        var side = parts[1];
        if (side.Width < 60 * d) return;
        float sideTop = area.Y + 4 * d, sideBottom = area.Bottom - (splitH > 0 ? splitH : 0);
        if (v.Options.Bool("left") || limit is null) Allowance(p, v, total, limit, state, RectangleF.FromLTRB(side.X, sideTop, side.Right, sideTop + lh + p.DisplaySize("0", LeftPx).Height + 6 * d));
        float ly = sideTop + lh + p.DisplaySize("0", LeftPx).Height + 14 * d;
        var rowFont = p.Font(13f, true);
        float rowH = RowHeight(p), pillW = p.Measure("4x", rowFont) + 14 * d, pillH = Math.Min(rowH - 8 * d, p.LineHeight(rowFont) + 2 * d);
        for (int n = 0, i = list.Count - 1; i >= 0 && n < 2 && ly + rowH <= sideBottom + 1; i--, n++)
        {
            var e = list[i];
            float ry = ly + Slide(p, v, e);
            Flashed(p, v, e, new RectangleF(side.X - 4 * d, ry, side.Width + 4 * d, rowH));
            Badge(p, e.Points, new RectangleF(side.X, ry + (rowH - pillH) / 2, pillW, pillH), rowFont);
            p.Text(Name(e.Points), p.SmallBold, n == 0 ? p.P.Heading : p.P.Muted, new RectangleF(side.X + pillW + 8 * d, ry, Math.Max(0, side.Right - side.X - pillW - 8 * d), rowH), HAlign.Left, VAlign.Center);
            ly += rowH;
        }
        if (list.Count == 0 && ly + rowH <= sideBottom + 1) Empty(p, new RectangleF(side.X, ly, side.Width, rowH));
        if (splitH > 0) Split(p, list, new RectangleF(side.X, area.Bottom - splitH, side.Width, splitH));
    }
}

internal enum BudgetState { Clear, Warn, Over }

internal readonly record struct BudgetWindow(int Size, int First, int? Limit, int? WarnFrom);

internal static class IncidentBudget
{
    public const int MaxCells = 40, OpenCells = 20;
    private static readonly int[] NiceSteps = { 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000 };

    public const int DefaultMargin = 4;

    public static BudgetState State(int total, int? limit) =>
        limit is not { } l ? BudgetState.Clear : total > l ? BudgetState.Over : total >= l * 0.75 ? BudgetState.Warn : BudgetState.Clear;

    public static BudgetState State(int total, int? limit, int margin) =>
        limit is not { } l ? BudgetState.Clear : total >= l ? BudgetState.Over : total >= WarnFrom(l, margin) ? BudgetState.Warn : BudgetState.Clear;

    public static int WarnFrom(int limit, int margin) => Math.Max(1, limit - Math.Max(1, margin));

    public static BudgetWindow Window(int total, int? limit)
    {
        int? l = limit is > 0 ? limit : null;
        int size = l is { } lim ? Math.Min(MaxCells, lim) : OpenCells;
        int first = Math.Max(0, total - size);
        return new BudgetWindow(size, first, l, l is { } w ? (int)Math.Ceiling(w * 0.75) : null);
    }

    public static string SideText(int total, int? limit, bool caps = false)
    {
        if (limit is not { } l) return caps ? "NO LIMIT" : "No limit";
        int left = l - total;
        if (left > 0) return PooledText.Number("", left, caps ? "x TO LIMIT" : "x to limit");
        if (left == 0) return caps ? "AT LIMIT" : "At limit";
        return PooledText.Number("", -left, caps ? "x OVER LIMIT" : "x over limit");
    }

    public static double Position(int lap, int sector, int sectors) =>
        Math.Max(0, lap - 1) + (Math.Clamp(sector, 0, Math.Max(0, sectors - 1)) + 0.5) / Math.Max(1, sectors);

    public static double Span(int? sessionLaps, double? sessionSeconds, double? averageLap, double now)
    {
        double span = sessionLaps is > 0 and var laps ? laps
            : sessionSeconds is > 0 and var s && averageLap is > 0 and var a ? Math.Ceiling(s / a)
            : Math.Ceiling(now) + 1;
        return Math.Max(1, Math.Max(span, Math.Ceiling(now)));
    }

    public const int WholeRaceLaps = 12, WindowLaps = 10, WindowLead = 8;

    public static (double Start, double Length) TimelineWindow(double span, double now)
    {
        if (span <= WholeRaceLaps) return (0, Math.Max(1, span));
        double start = Math.Clamp(now - WindowLead, 0, span - WindowLaps);
        return (start, WindowLaps);
    }

    public static int TickStep(double span)
    {
        int raw = Math.Max(1, (int)Math.Ceiling(span / 6));
        foreach (int nice in NiceSteps) if (nice >= raw) return nice;
        return raw;
    }
}
