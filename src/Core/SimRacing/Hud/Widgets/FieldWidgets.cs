using System.Drawing;
using System.Globalization;
using Units = Core.Services.CapsUnits;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal readonly record struct Cell(string Text, Color Color, bool Bold = false, Color? Pill = null)
{
    public static Cell Empty(HudPalette pal) => new(RaceFormat.Missing, pal.Faint);

    public static Cell Blank(HudPalette pal) => new("", pal.Faint);
}

internal sealed record Column(string Id, string Header, string Template, HAlign Align, Func<int, Cell> Value, bool Flex = false)
{
    public Action<int, List<(string Text, Color Fill, Color Fore, FlagKind Flag)>>? Marks { get; init; }

    public Action<HudPainter, int, RectangleF, bool>? Draw { get; init; }

    public Func<int, LeagueTier>? TierTag { get; init; }

    public Func<int, bool>? Robot { get; init; }

    public Func<int, string?>? Shorter { get; init; }


    public bool Big { get; init; }


    public Func<int, string?>? PitTag { get; init; }

    public Func<int, float>? PitTagShown { get; init; }

    public Func<int, int>? Moved { get; init; }

    public Func<int, DriverEntry?>? InlineBadge { get; init; }

    public string BadgeFormat { get; init; } = "both";

    public float Extra { get; init; }

    public bool HasTags => PitTag is not null || Moved is not null || InlineBadge is not null || (Flex && TierTag is not null);
}

internal readonly record struct RowStyle(bool PositionBlock = true)
{
    public static RowStyle Of(HudView v)
    {
        bool B(string key, bool fallback) => v.Def.Option(key) is not null ? v.Options.Bool(key) : fallback;
        return new RowStyle(B("posBlock", true));
    }
}

internal sealed class ClassRuns
{
    private readonly List<(int Class, Color Color, RectangleF Box)> _rows = new();

    public void Add(int classId, Color color, RectangleF box) => _rows.Add((classId, color, box));

    public void Outline(HudPainter p)
    {
        int start = 0;
        for (int i = 1; i <= _rows.Count; i++)
        {
            if (i < _rows.Count && _rows[i].Class == _rows[start].Class) continue;
            var first = _rows[start].Box;
            HudTable.ClassOutline(p, RectangleF.FromLTRB(first.X, first.Y, first.Right, _rows[i - 1].Box.Bottom), _rows[start].Color, HudTable.ClassRadius(p));
            start = i;
        }
        _rows.Clear();
    }
}

internal static class HudTable
{
    public const float Gap = 6, ClassEdge = 3;

    private static readonly string[] BlockParts = { "title", "header", "table", "footer" };

    public static RectangleF Blocks(HudPainter p, HudView v, string group, RectangleF box, bool title, bool header, bool footer, float pill, float sep, out RectangleF titleBox, out RectangleF headerBox, out RectangleF footerBox)
    {
        Span<RectangleF> boxes = stackalloc RectangleF[7];
        p.Arrange(v, group, box, false, sep, BlockParts, stackalloc float[] { title ? pill : -1, header ? pill : -1, 0, footer ? pill : -1 }, boxes);
        titleBox = boxes[0];
        headerBox = boxes[1];
        footerBox = boxes[3];
        return boxes[2];
    }

    public static void BlockSeam(HudPainter p, RectangleF whole, RectangleF strip) =>
        p.Seam(whole, strip.Bottom < whole.Bottom - 0.5f ? strip.Bottom : strip.Y);

    private static readonly List<(string Text, Color Fill, Color Fore, FlagKind Flag)> _marks = new();

    public const string FastestMark = "FL";

    public static float FastestRoom(HudPainter p, HudView v, float rowScale)
    {
        bool On(string key) => v.Def.Option(key) is not null && v.Options.Bool(key);
        int n = (On("marks") ? 1 : 0) + (On("flagMarks") ? 1 : 0);
        return n * (p.LineHeight(p.Body) * rowScale * p.Density + 2);
    }

    private const float BlockPad = 10;

    private const float StripeLead = 2 + ClassEdge + 5;

    private static bool IsPosition(Column c) => c.Id is "pos" or "cpos";

    private const float AfterNumber = 6;

    private static float Lead(Column? previous, Column col) =>
        previous is { Align: HAlign.Right } prev && !IsPosition(prev) && col.Align != HAlign.Right ? AfterNumber : 0;

    public static List<(Column Col, float Width)> Fit(HudPainter p, IReadOnlyList<Column> columns, float width, Font font, string key = "columns")
    {
        int count = columns.Count;
        var natural = new float[count];
        var flex = new bool[count];
        var position = new bool[count];
        var keep = new bool[count];
        var rank = new int[count];
        for (int i = 0; i < count; i++)
        {
            var c = columns[i];
            natural[i] = c.Flex
                ? (c.Template.Length > 0 ? p.Measure(c.Template, font) : 0) + (c.TierTag is not null ? TierTagWidth(p) + 6 : 0) + c.Extra
                : Math.Max(Math.Max(p.Measure(c.Template, TemplateFont(p, c, font)), p.Measure(c.Header, p.Tiny)), p.NextCellWidth(c.Id)) + 2 + (c.TierTag is not null ? TierTagWidth(p) + 6 : 0);
            natural[i] += Lead(i > 0 ? columns[i - 1] : null, c);
            flex[i] = c.Flex;
            position[i] = IsPosition(c);
            keep[i] = c.Id == "gap";
            rank[i] = Rank(c.Id);
        }
        var (kept, widths) = Layout(natural, flex, position, width, keep, rank);
        if (kept.Count < count) p.DroppedParts = true;
        if (p.Overflow is { } overflow)
            for (int i = 0; i < count; i++)
                if (!kept.Contains(i)) overflow.Add((key, columns[i].Id));
        var fitted = new List<(Column Col, float Width)>(kept.Count);
        foreach (int i in kept) fitted.Add((columns[i], widths[i]));
        return fitted;
    }

    public static float Natural(HudPainter p, IReadOnlyList<Column> columns, Font font)
    {
        float sum = StripeLead + (columns.Count > 0 && IsPosition(columns[0]) ? BlockPad : 0);
        for (int i = 0; i < columns.Count; i++)
        {
            var c = columns[i];
            sum += c.Flex
                ? Math.Max(60, (c.Template.Length > 0 ? p.Measure(c.Template, font) : 0) + (c.TierTag is not null ? TierTagWidth(p) + 6 : 0) + c.Extra)
                : Math.Max(Math.Max(p.Measure(c.Template, TemplateFont(p, c, font)), p.Measure(c.Header, p.Tiny)), p.CellWidth(c.Id)) + 2 + (c.TierTag is not null ? TierTagWidth(p) + 6 : 0);
            if (i > 0) sum += Gap + Lead(columns[i - 1], c);
        }
        return MathF.Ceiling(sum);
    }

    internal static int Rank(string id) => id switch
    {
        "gap" => 3,
        "pos" or "cpos" or "last" or "int" or "gapme" => 2,
        "num" or "best" or "delta" or "laps" or "pit" or "out" or "flag" or "trend" or "change" => 1,
        _ => 0,
    };

    internal static (List<int> Kept, float[] Widths) Layout(IReadOnlyList<float> natural, IReadOnlyList<bool> flex, IReadOnlyList<bool> position, float width, IReadOnlyList<bool>? keep = null, IReadOnlyList<int>? rank = null)
    {
        const float NameMin = 60;
        var kept = new List<int>(natural.Count);
        for (int i = 0; i < natural.Count; i++) kept.Add(i);
        float Lead() => StripeLead + (kept.Count > 0 && position[kept[0]] ? BlockPad : 0);
        int Flexes()
        {
            int n = 0;
            foreach (int i in kept) if (flex[i]) n++;
            return n;
        }
        float FlexMin()
        {
            double sum = 0;
            foreach (int i in kept) if (flex[i]) sum += Math.Max(NameMin, natural[i]);
            return (float)sum;
        }
        float Fixed()
        {
            double sum = 0;
            foreach (int i in kept) sum += flex[i] ? 0 : natural[i];
            return (float)sum + Gap * Math.Max(0, kept.Count - 1);
        }
        while (kept.Count > 1 && Lead() + Fixed() + FlexMin() > width)
        {
            int drop = -1;
            for (int k = kept.Count - 1; k >= 0; k--)
            {
                int i = kept[k];
                if (flex[i] || keep?[i] == true) continue;
                if (drop < 0 || (rank is not null && rank[i] < rank[kept[drop]])) drop = k;
            }
            if (drop < 0 && Lead() + Fixed() + NameMin * Flexes() <= width) break;
            if (drop < 0) drop = kept.FindLastIndex(i => !flex[i]);
            if (drop < 0) break;
            kept.RemoveAt(drop);
        }
        float rest = width - Lead() - Fixed();
        var widths = new float[natural.Count];
        int flexes = Flexes();
        foreach (int i in kept)
            widths[i] = flex[i] ? Math.Max(20, rest / flexes) : natural[i] + (flexes == 0 && rest > 0 ? rest / kept.Count : 0);
        return (kept, widths);
    }

    private static Font Bold(HudPainter p, Font font) => p.BoldOf(font);

    public static Font BigOf(HudPainter p, Font font) => ReferenceEquals(font, p.Body) ? p.Font(16f, true) : p.BoldOf(font);

    private static Font BigCell(HudPainter p, Font font) =>
        ReferenceEquals(font, p.Body) || ReferenceEquals(font, p.Bold) || ReferenceEquals(font, p.Font(RowLooks.BigSize, true)) ? p.Font(16f, true) : p.BoldOf(font);

    private static Font TemplateFont(HudPainter p, Column c, Font font) => c.Big ? BigCell(p, font) : IsPosition(c) ? Bold(p, font) : font;

    public static void ClassFill(HudPainter p, RectangleF row, Color classColor, bool dim) =>
        p.Fill(row, p.Solid(HudPalette.Deep(classColor, (dim ? 0.16f : 0.24f) * p.P.ClassRowDepth), 235));

    public static float ClassRadius(HudPainter p) => Math.Min(p.Look.Corner, 6);

    public static void ClassOutline(HudPainter p, RectangleF box, Color classColor, float radius = 0)
    {
        float w = Math.Max(1.5f, 2 * p.Density);
        p.Outline(RectangleF.FromLTRB(box.X + w / 2, box.Y + w / 2, box.Right - w / 2, box.Bottom - w / 2), classColor, w, Math.Max(0, radius - w / 2));
    }

    public static RectangleF ClassGap(HudPainter p, RectangleF row, bool top, bool bottom)
    {
        float gap = Math.Max(1, p.Density);
        float y0 = top ? row.Y + gap : row.Y, y1 = bottom ? row.Bottom - gap : row.Bottom;
        return RectangleF.FromLTRB(row.X, y0, row.Right, y1);
    }

    public static void Header(HudPainter p, List<(Column Col, float Width)> cols, RectangleF row)
    {
        float x = row.X;
        int start = 0;
        if (cols.Count > 0 && IsPosition(cols[0].Col))
        {
            float tagRoom = cols[0].Col.TierTag is not null ? TierTagWidth(p) + 6 : 0;
            p.Text(cols[0].Col.Header, p.Tiny, p.P.Faint, new RectangleF(x, row.Y, cols[0].Width - tagRoom + BlockPad, row.Height), HAlign.Center, VAlign.Center);
            x += cols[0].Width + BlockPad;
            start = 1;
        }
        x += StripeLead;
        for (int i = start; i < cols.Count; i++)
        {
            var (col, w) = cols[i];
            float lead = Lead(i > 0 ? cols[i - 1].Col : null, col);
            float headW = !col.Flex && col.TierTag is not null ? Math.Max(0, w - TierTagWidth(p) - 6) : w;
            p.Text(col.Header, p.Tiny, p.P.Faint, new RectangleF(x + lead, row.Y, Math.Max(0, headW - lead), row.Height), col.Align, VAlign.Center);
            x += w + Gap;
        }
    }

    public static void Row(HudPainter p, List<(Column Col, float Width)> cols, RectangleF row, int car, Color classColor, int emphasis, bool dim, Font font, Color? tint = null, bool alternate = false, RowStyle style = default, bool lifted = false, bool classStripe = true, bool classBlock = false)
    {
        var pal = p.P;
        if (emphasis == 1)
        {
            p.YouRow(row);
        }
        else if (alternate) p.Fill(row, TableLooks.AlternateFill ?? HudPalette.Alpha(pal.Heading, 7));
        var stripe = new RectangleF(row.X, row.Y, ClassEdge + 1, row.Height);
        if (classStripe) p.Fill(stripe, dim ? HudPalette.Alpha(classColor, 150) : classColor);
        if (emphasis == 1 && p.Terminal)
            p.Fill(new RectangleF(classStripe ? p.Snap(stripe).Right : row.X, row.Y, 3, row.Height), pal.Accent);
        else if (emphasis == 1 && pal.HighlightEdge is { } edge && classStripe)
        {
            var filled = p.Snap(row);
            float px = 1 / p.PixelScale;
            p.Outline(RectangleF.FromLTRB(p.Snap(stripe).Right, filled.Top, filled.Right - px, filled.Bottom - px), edge);
        }
        Color? over = emphasis == 1 ? pal.PlayerText : tint;
        Color Shade(Color c)
        {
            if (over is { } o && (c == pal.Heading || c == pal.Text || c == pal.Muted)) c = lifted && emphasis != 1 ? HudPalette.Mix(o, Color.White, 0.55) : o;
            else if (lifted) c = c == pal.Text ? pal.Heading : c == pal.Muted ? pal.Text : c == pal.Faint || c == pal.Slate ? pal.Muted
                : c == pal.Lapping || c == pal.Lapped || c == pal.DangerText || c == pal.WarnText ? HudPalette.Mix(c, Color.White, 0.55) : c;
            return dim ? HudPalette.Alpha(c, lifted ? 205 : 150) : c;
        }
        var bold = Bold(p, font);
        float x = row.X;
        int start = 0;
        if (cols.Count > 0 && IsPosition(cols[0].Col))
        {
            var (pc, pw) = cols[0];
            float tagRoom = pc.TierTag is not null ? TierTagWidth(p) + 6 : 0;
            var block = new RectangleF(row.X, row.Y, pw - tagRoom + BlockPad, row.Height);
            var cell = pc.Value(car);
            Color? bg = cell.Pill ?? (emphasis == 1 && style.PositionBlock ? pal.Player : null);
            if (bg is { } b) p.Fill(block, dim ? HudPalette.Alpha(b, 150) : b);
            bool onClass = bg is null && classBlock && emphasis != 1 && cell.Color != pal.Faint;
            p.SeeCell(pc.Id, p.Measure(cell.Text, bold));
            var ink = bg is { } on ? HudPalette.On(on) : onClass ? (dim ? HudPalette.Alpha(classColor, 150) : classColor) : Shade(pal.Heading);
            p.Text(cell.Text, bold, ink, block, HAlign.Center, VAlign.Center, false);
            if (tagRoom > 0) TierTag(p, pc, car, new RectangleF(block.Right + 6, row.Y, tagRoom - 6, row.Height), dim);
            x = block.Right + tagRoom;
            start = 1;
        }
        x += StripeLead;
        if (emphasis == 2) p.Outline(new RectangleF(row.X + 0.75f, row.Y + 0.75f, row.Width - 1.5f, row.Height - 1.5f), pal.Accent, 1.5f);
        for (int i = start; i < cols.Count; i++)
        {
            var (col, w) = cols[i];
            float lead = Lead(i > 0 ? cols[i - 1].Col : null, col);
            var box = new RectangleF(x + lead, row.Y, Math.Max(0, w - lead), row.Height);
            if (col.Draw is { } draw) { draw(p, car, box, dim); x += w + Gap; continue; }
            var cell = col.Value(car);
            if (!col.Flex) box = TierTag(p, col, car, box, dim);
            if (cell.Pill is { } pill && cell.Text.Length > 0)
            {
                float pillWidth = p.Measure(cell.Text, p.SmallBold) + 8;
                p.SeeCell(col.Id, pillWidth);
                float pw = Math.Min(box.Width, pillWidth);
                float px = col.Align == HAlign.Right ? box.Right - pw : col.Align == HAlign.Center ? box.X + (box.Width - pw) / 2 : box.X;
                p.Pill(new RectangleF(px, row.Y + row.Height * 0.16f, pw, row.Height * 0.68f), cell.Text, dim ? HudPalette.Alpha(pill, 150) : pill, p.SmallBold);
                x += w + Gap;
                continue;
            }
            if (cell.Bold && cell.Color == pal.Fastest && cell.Text.Length > 0)
            {
                float tw = Math.Min(box.Width + 4, p.Measure(cell.Text, bold) + 8);
                float tx = col.Align == HAlign.Right ? box.Right - tw + 3 : col.Align == HAlign.Center ? box.X + (box.Width - tw) / 2 : box.X - 3;
                var mark = new RectangleF(tx, row.Y + 2, tw, row.Height - 4);
                if (p.Terminal) p.Outline(mark, pal.Fastest);
                else p.Fill(mark, HudPalette.Alpha(pal.Fastest, 70), 2);
            }
            if (col.Marks is { } marks)
            {
                _marks.Clear();
                marks(car, _marks);
                float side = row.Height - 2, mx = p.Bounds.Right + 3;
                foreach (var (text, fastFill, fastFore, kind) in _marks)
                {
                    var outside = new RectangleF(mx, row.Y + 1, side, side);
                    mx += side + 2;
                    if (kind != FlagKind.None)
                    {
                        HudFlags.Draw(p, RectangleF.Inflate(outside, 0, -1), kind);
                        continue;
                    }
                    if (text != FastestMark) continue;
                    if (p.Terminal)
                    {
                        var ink = dim ? HudPalette.Alpha(fastFill, 150) : fastFill;
                        p.Fill(outside, p.Solid(p.PanelColor, 230));
                        p.Outline(outside, ink);
                        Stopwatch(p, outside, ink);
                    }
                    else
                    {
                        p.Fill(outside, dim ? HudPalette.Alpha(fastFill, 150) : fastFill, 2);
                        Stopwatch(p, outside, fastFore);
                    }
                }
            }
            if (col.Robot is { } robot && robot(car))
            {
                float side = MathF.Round(Math.Min(row.Height - 6, p.LineHeight(font) * 0.82f));
                if (box.Width > side + 40)
                {
                    float rx = col.Align == HAlign.Right ? box.Right - side : box.X;
                    Robot(p, new RectangleF(MathF.Round(rx), MathF.Round(row.Y + (row.Height - side) / 2), side, side), Shade(pal.Muted));
                    box = col.Align == HAlign.Right
                        ? new RectangleF(box.X, box.Y, box.Width - side - 5, box.Height)
                        : new RectangleF(box.X + side + 5, box.Y, box.Width - side - 5, box.Height);
                }
            }
            var cellFont = cell.Bold ? col.Big ? BigCell(p, font) : bold : font;
            string shown = cell.Text;
            if (col.Flex && col.HasTags)
            {
                Name(p, col, car, box, shown, cellFont, Shade(cell.Color), dim);
                x += w + Gap;
                continue;
            }
            if (!col.Flex) p.SeeCell(col.Id, p.Measure(shown, cellFont));
            if (col.Shorter is { } shorter && p.Measure(shown, cellFont) > box.Width && shorter(car) is { Length: > 0 } brief) shown = brief;
            p.Text(shown, cellFont, Shade(cell.Color), box, col.Align, VAlign.Center);
            x += w + Gap;
        }
    }

    private static float TierTagWidth(HudPainter p) => p.Measure("PRO", p.Tiny) + 10;

    private struct NameTag
    {
        public string Text;
        public Color Fill, Fore;
        public DriverEntry? Badge;
        public float Width, Shown;
        public int Moved;
    }

    [ThreadStatic] private static NameTag[]? _nameTags;

    private const float TagGap = 6, TagPad = 10, NameLeast = 44;

    public static string LapsText(HudPainter p, int laps) =>
        p.LabelText(PooledText.Concat(laps > 0 ? "+" : "−", RaceFormat.Count(Math.Abs(laps), "lap")));

    public static float TagWidth(HudPainter p, string text) => p.Measure(text, p.Label) + TagPad;

    public static float TagHeight(HudPainter p, float rowHeight) => Math.Min(rowHeight - 6, p.LineHeight(p.Label) + 4);

    public static void Tag(HudPainter p, RectangleF tag, string text, Color fill, Color fore) =>
        p.Pill(tag, text, fill, p.Label, fore);

    public static (Color Fill, Color Fore) UpColors(HudPainter p, bool dim) =>
        (HudPalette.Alpha(p.P.Lapping, dim ? 28 : 50), HudPalette.Alpha(HudPalette.Mix(p.P.Lapping, Color.White, 0.25), dim ? 150 : 255));

    public static (Color Fill, Color Fore) DownColors(HudPainter p, bool dim) =>
        (HudPalette.Alpha(p.P.Lapped, dim ? 28 : 50), HudPalette.Alpha(HudPalette.Mix(p.P.Lapped, Color.White, 0.25), dim ? 150 : 255));

    private static void Name(HudPainter p, Column col, int car, RectangleF box, string shown, Font font, Color ink, bool dim)
    {
        var pal = p.P;
        var tags = _nameTags ??= new NameTag[6];
        int n = 0;
        void Add(string text, Color fill, Color fore, DriverEntry? badge = null, float shown = 1, int moved = 0) =>
            tags[n++] = new NameTag { Text = text, Fill = fill, Fore = fore, Badge = badge, Shown = shown, Moved = moved,
                Width = badge is { } b ? BadgeWidth(p, b.License, b.IRating, col.BadgeFormat) : moved != 0 ? MovedWidth(p, text) : TagWidth(p, text) };
        if (col.TierTag?.Invoke(car) is { } tier and not (LeagueTier.None or LeagueTier.Unrated))
        {
            var (tf, tt) = TierColors(p, tier, dim);
            Add(ProAm.Short(tier), tf, tt);
        }
        if (col.Moved?.Invoke(car) is { } moved && moved != 0)
        {
            var (mf, mt) = pal.Night ? (HudPalette.Alpha(pal.Accent, dim ? 30 : 55), pal.AccentText)
                : moved > 0 ? (HudPalette.Alpha(pal.Good, dim ? 40 : 70), pal.GoodText) : (HudPalette.Alpha(pal.Danger, dim ? 40 : 70), pal.DangerText);
            Add(PooledText.Number("", Math.Abs(moved)), mf, dim ? HudPalette.Alpha(mt, 150) : mt, moved: moved);
        }
        if (col.PitTag?.Invoke(car) is { Length: > 0 } pit) Add(pit, HudPalette.Alpha(pal.Heading, dim ? 170 : 225), HudPalette.On(pal.Heading), shown: col.PitTagShown?.Invoke(car) ?? 1);
        if (col.InlineBadge?.Invoke(car) is { } driver && (driver.License.Length > 0 || driver.IRating is > 0)) Add("", default, default, driver);
        float nameW = p.Measure(shown, font);
        float tagsW = 0;
        for (int i = 0; i < n; i++) tagsW += tags[i].Width + TagGap;
        float briefW = col.Shorter is { } brief0 && brief0(car) is { Length: > 0 } b0 ? Math.Min(nameW, p.Measure(b0, font)) : nameW;
        while (n > 0 && tags[n - 1].Badge is not null && briefW + tagsW > box.Width)
        {
            n--;
            tagsW -= tags[n].Width + TagGap;
        }
        while (n > 0 && Math.Min(nameW, NameLeast) + tagsW > box.Width)
        {
            n--;
            tagsW -= tags[n].Width + TagGap;
        }
        float room = Math.Max(0, box.Width - tagsW);
        if (nameW > room && col.Shorter is { } shorter && shorter(car) is { Length: > 0 } brief)
        {
            shown = brief;
            nameW = p.Measure(shown, font);
        }
        float textW = Math.Min(nameW + 2, room);
        p.Text(shown, font, ink, new RectangleF(box.X, box.Y, textW, box.Height), HAlign.Left, VAlign.Center);
        float x = box.X + textW + TagGap;
        float th = TagHeight(p, box.Height), ty = box.Y + (box.Height - th) / 2;
        for (int i = 0; i < n; i++)
        {
            var t = tags[i];
            var r = new RectangleF(MathF.Round(x), MathF.Round(ty), t.Width, th);
            if (t.Badge is { } d) Badge(p, new RectangleF(r.X, box.Y, t.Width, box.Height), d.License, d.IRating, col.BadgeFormat, dim, false, false, true);
            else if (t.Moved != 0) MovedTag(p, r, t.Text, t.Moved > 0, t.Fill, t.Fore);
            else if (t.Shown < 1)
            {
                float slid = (1 - t.Shown) * 10 * p.Density;
                Tag(p, new RectangleF(r.X + slid, r.Y, r.Width, r.Height), t.Text, HudPalette.Alpha(t.Fill, (int)(t.Fill.A * t.Shown)), HudPalette.Alpha(t.Fore, (int)(t.Fore.A * t.Shown)));
            }
            else Tag(p, r, t.Text, t.Fill, t.Fore);
            x += t.Width + TagGap;
        }
    }

    private static float MovedWidth(HudPainter p, string text) => p.Measure(text, p.Label) + TagPad + p.LineHeight(p.Label) * 0.7f + 2;

    private static void MovedTag(HudPainter p, RectangleF tag, string text, bool up, Color fill, Color fore)
    {
        if (p.Terminal) p.Outline(tag, fore);
        else p.Fill(tag, fill, p.CornerRadius(Math.Min(4, tag.Height / 2)));
        float side = MathF.Round(tag.Height * 0.46f);
        var arrow = new RectangleF(tag.X + TagPad / 2, tag.Y + (tag.Height - side) / 2, side, side);
        RowLooks.Arrow(p, arrow, up, fore);
        p.Text(text, p.Label, fore, RectangleF.FromLTRB(arrow.Right + 1, tag.Y, tag.Right - TagPad / 2 + 2, tag.Bottom), HAlign.Center, VAlign.Center, false);
    }

    public static Color? MedalColor(LeagueTier tier) => tier switch
    {
        LeagueTier.Gold => HudPalette.MedalGold,
        LeagueTier.Silver => HudPalette.MedalSilver,
        LeagueTier.Bronze => HudPalette.MedalBronze,
        _ => null,
    };

    public static (Color Fill, Color Fore) TierColors(HudPainter p, LeagueTier tier, bool dim) =>
        MedalColor(tier) is { } medal ? (HudPalette.Alpha(medal, dim ? 150 : 255), HudPalette.Alpha(HudPalette.On(medal), dim ? 170 : 255))
        : tier == LeagueTier.Pro ? UpColors(p, dim) : DownColors(p, dim);

    private static RectangleF TierTag(HudPainter p, Column col, int car, RectangleF box, bool dim)
    {
        if (col.TierTag is null) return box;
        float tw = TierTagWidth(p);
        var rest = new RectangleF(box.X, box.Y, Math.Max(0, box.Width - tw - 6), box.Height);
        var tier = col.TierTag(car);
        if (tier is LeagueTier.None or LeagueTier.Unrated) return rest;
        var pal = p.P;
        float th = Math.Min(box.Height - 4, p.LineHeight(p.Tiny) + 5);
        var tag = new RectangleF(box.Right - tw, box.Y + (box.Height - th) / 2, tw, th);
        Color fill, fore;
        if (MedalColor(tier) is { } medal) (fill, fore) = (HudPalette.Alpha(medal, dim ? 150 : 255), HudPalette.On(medal));
        else if (tier == LeagueTier.Pro) (fill, fore) = (HudPalette.Alpha(pal.Accent, dim ? 150 : 255), HudPalette.On(pal.Accent));
        else (fill, fore) = (HudPalette.Alpha(Color.White, dim ? 14 : 26), HudPalette.Alpha(Color.White, dim ? 150 : 255));
        p.Fill(tag, fill, 2);
        p.Text(ProAm.Short(tier), p.Tiny, fore, tag, HAlign.Center, VAlign.Center, false);
        return rest;
    }

    private static void Stopwatch(HudPainter p, RectangleF tag, Color c)
    {
        float s = tag.Height * 0.62f, cx = tag.X + tag.Width / 2, cy = tag.Y + tag.Height / 2 + s * 0.08f, r = s / 2;
        var pen = p.Pen(c, Math.Max(1.2f, s * 0.13f));
        p.G.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
        p.G.DrawLine(pen, cx, cy - r, cx, cy - r - s * 0.16f);
        p.G.DrawLine(pen, cx - s * 0.16f, cy - r - s * 0.2f, cx + s * 0.16f, cy - r - s * 0.2f);
        p.G.DrawLine(pen, cx + r * 0.72f, cy - r * 0.72f, cx + r * 0.95f, cy - r * 0.95f);
        p.G.DrawLine(pen, cx, cy, cx + r * 0.42f, cy - r * 0.42f);
    }

    private static void Robot(HudPainter p, RectangleF icon, Color c)
    {
        float s = icon.Width, stroke = Math.Max(1.2f, s * 0.11f), half = stroke / 2;
        float dot = Math.Max(2f, s * 0.2f);
        float headW = s - stroke, headH = s * 0.62f;
        var head = new RectangleF(icon.X + half, icon.Bottom - half - headH, headW, headH);
        p.Outline(head, c, stroke, s * 0.18f);
        float cx = icon.X + s / 2, eye = Math.Max(1.5f, s * 0.16f), eyeY = head.Y + (headH - eye) / 2;
        p.Fill(new RectangleF(cx - headW * 0.22f - eye / 2, eyeY, eye, eye), c, eye / 2);
        p.Fill(new RectangleF(cx + headW * 0.22f - eye / 2, eyeY, eye, eye), c, eye / 2);
        float dotY = icon.Y + dot / 2;
        p.G.DrawLine(p.Pen(c, stroke), cx, head.Y - half, cx, dotY);
        p.Fill(new RectangleF(cx - dot / 2, icon.Y, dot, dot), c, dot / 2);
    }

    private static readonly string[] LicenseSamples = BadgeSamples("RDCBAP", " 0.00", " 4.44", " 8.88");
    private static readonly string[] RatingSamples = BadgeSamples("", "0.0k", "4.4k", "8.8k", "000", "444", "888");

    private static string[] BadgeSamples(string letters, params string[] numbers) =>
        letters.Length == 0 ? numbers : letters.SelectMany(l => numbers.Select(n => l + n)).ToArray();

    public static float BadgeWidth(HudPainter p, string license, int? irating, string format)
    {
        float w = 0;
        if (format != "rating" && license.Length > 0) w += Math.Max(p.Widest(LicenseSamples, p.Tiny), p.Measure(RaceFormat.License(license), p.Tiny)) + 10;
        if (format != "license" && irating is > 0) w += (w > 0 ? 4 : 0) + Math.Max(p.Widest(RatingSamples, p.Tiny), p.Measure(RaceFormat.IRating(irating), p.Tiny)) + 10;
        return w;
    }

    public static Color? LicenseColor(HudPalette pal, string license) => license.Length == 0 ? null : char.ToUpperInvariant(license[0]) switch
    {
        'R' => pal.Danger,
        'D' => pal.Defend,
        'C' => pal.Warn,
        'B' => pal.Good,
        'A' => pal.Attack,
        'P' => pal.Slate,
        _ => null,
    };

    public static void Badge(HudPainter p, RectangleF box, string license, int? irating, string format, bool dim, bool mine = false, bool quiet = false, bool colored = false)
    {
        float h = Math.Min(box.Height - 4, p.LineHeight(p.Tiny) + 6), y = box.Y + (box.Height - h) / 2, x = box.X;
        int alpha = quiet ? dim ? 105 : mine ? 215 : 175 : dim ? 150 : 255;
        int fill = quiet ? dim ? 10 : 16 : dim ? 16 : 26;
        var ink = p.P.BadgeInk is { } night ? mine ? p.P.PlayerText : night : Color.White;
        if (format != "rating" && license.Length > 0)
        {
            string text = RaceFormat.License(license);
            float w = Math.Max(p.Widest(LicenseSamples, p.Tiny), p.Measure(text, p.Tiny)) + 10;
            var r = new RectangleF(x, y, w, h);
            if (p.Terminal)
            {
                var lc2 = colored && LicenseColor(p.P, license) is { } known ? known : ink;
                p.Outline(r, HudPalette.Alpha(lc2, dim ? 140 : 235));
                p.Text(text, p.Tiny, HudPalette.Alpha(HudPalette.Mix(lc2, Color.White, 0.3), dim ? 170 : 255), r, HAlign.Center, VAlign.Center, false);
            }
            else if (colored && !p.P.Night && LicenseColor(p.P, license) is { } lc)
            {
                var deep = HudPalette.Mix(lc, Color.Black, 0.22);
                p.Fill(r, HudPalette.Alpha(deep, dim ? 140 : 235), 3);
                p.Text(text, p.Tiny, HudPalette.Alpha(HudPalette.On(deep), dim ? 170 : 255), r, HAlign.Center, VAlign.Center, false);
            }
            else
            {
                p.Fill(r, HudPalette.Alpha(ink, fill), 2);
                p.Text(text, p.Tiny, HudPalette.Alpha(ink, alpha), r, HAlign.Center, VAlign.Center, false);
            }
            x = r.Right + 4;
        }
        if (format != "license" && irating is > 0)
        {
            string text = RaceFormat.IRating(irating);
            float w = Math.Max(p.Widest(RatingSamples, p.Tiny), p.Measure(text, p.Tiny)) + 10;
            var r = new RectangleF(x, y, Math.Min(w, box.Right - x), h);
            p.Fill(r, HudPalette.Alpha(ink, fill), 2);
            p.Text(text, p.Tiny, HudPalette.Alpha(ink, alpha), r, HAlign.Center, VAlign.Center, false);
        }
    }

    public static RectangleF ColumnBox(List<(Column Col, float Width)> cols, RectangleF row, string id)
    {
        float x = row.X;
        int start = 0;
        if (cols.Count > 0 && IsPosition(cols[0].Col))
        {
            if (cols[0].Col.Id == id) return new RectangleF(x, row.Y, cols[0].Width + BlockPad, row.Height);
            x += cols[0].Width + BlockPad;
            start = 1;
        }
        x += StripeLead;
        for (int i = start; i < cols.Count; i++)
        {
            var (col, w) = cols[i];
            if (col.Id == id) return new RectangleF(x - Gap / 2, row.Y, w + Gap, row.Height);
            x += w + Gap;
        }
        return RectangleF.Empty;
    }

    public static void Track(HudPainter p, List<(Column Col, float Width)> cols, RectangleF table, string key = "columns")
    {
        if (p.Items is null) return;
        float x = table.X;
        int start = 0;
        if (cols.Count > 0 && IsPosition(cols[0].Col))
        {
            p.Item(key, cols[0].Col.Id, new RectangleF(x, table.Y, cols[0].Width + BlockPad, table.Height));
            x += cols[0].Width + BlockPad;
            start = 1;
        }
        x += StripeLead;
        float lead = 0;
        for (int i = start; i < cols.Count; i++)
        {
            var (col, w) = cols[i];
            if (col.Id == RelativeWidget.GapBar) { lead = w + Gap; x += lead; continue; }
            if (lead > 0)
            {
                p.Item(key, col.Id, new RectangleF(x - lead - Gap / 2, table.Y, w + lead + Gap, table.Height));
                lead = 0;
                x += w + Gap;
                continue;
            }
            if (col.InlineBadge is not null && w > col.Extra * 2)
            {
                p.Item(key, col.Id, new RectangleF(x - Gap / 2, table.Y, w - col.Extra, table.Height));
                p.Item(key, "badge", new RectangleF(x + w - col.Extra - Gap / 2, table.Y, col.Extra + Gap, table.Height));
            }
            else p.Item(key, col.Id, new RectangleF(x - Gap / 2, table.Y, w + Gap, table.Height));
            x += w + Gap;
        }
    }
}

internal static class FieldColumns
{
    public static readonly HudChoice Pos = new("pos", "Position (overall)");
    public static readonly HudChoice ClassPos = new("cpos", "Position in class");
    public static readonly HudChoice Change = new("change", "Places gained / lost", "Since the start of the race");
    public static readonly HudChoice Number = new("num", "Car number");
    public static readonly HudChoice Name = new("name", "Driver");
    public static readonly HudChoice Team = new("team", "Team");
    public static readonly HudChoice Logo = new("logo", "Car logo", "The maker of each car");
    public static readonly HudChoice IRatingChange = new("irchange", "iRating gain / loss (est.)", "Races: what each driver would gain or lose if it finished in this order (an estimate of iRacing's rating)");
    public static readonly HudChoice Last = new("last", "Last lap");
    public static readonly HudChoice Best = new("best", "Best lap");
    public static readonly HudChoice PaceDelta = new("delta", "Last lap vs yours", "+ = slower than you");
    public static readonly HudChoice Laps = new("laps", "Laps ahead / behind you");
    public static readonly HudChoice Pit = new("pit", "Pit lane / stops");
    public static readonly HudChoice Stint = new("stint", "Laps since pit stop");
    public static readonly HudChoice OutLap = new("out", "Out lap", "OUT while a driver is on the lap after leaving the pits");
    public static readonly HudChoice Incidents = new("inc", "Incidents", "As published in the session information (updated by iRacing every so often)");
    public static readonly HudChoice Trend = new("trend", "Gap trend", "Closing or pulling away, from the last seconds");
    public static readonly HudChoice Badge = new("badge", "License and iRating badge", "The license class and safety rating, the iRating beside it");
    public static readonly HudChoice AvgLap = new("avglap", "Average lap", "Of a driver's last few laps (Laps in the average)");
    public static readonly HudChoice LapsDone = new("lapsdone", "Laps completed");
    public static readonly HudChoice IRatingYou = new("iryou", "Your iRating there (guess)", "Races: roughly what you'd gain or lose finishing in that car's place, worked out from the iRatings in your class");
    public static readonly HudChoice Pitted = new("pitted", "Pitted this cycle", "Stopped: the car has made as many stops as anyone in its class. To go: it still has a stop to make");
    public static readonly HudChoice Tire = new("tire", "Tires", "The compound a car is on: S soft, M medium, H hard, D dry, W wet. Named for cars of your model; other cars show D or W");

    public static readonly HudOption NameFormat = HudOption.Choice("nameFormat", "Names", "full",
        new HudChoice("full", "Full name"), new HudChoice("initial", "First initial and last name"), new HudChoice("last", "Last name only"), new HudChoice("first", "First name and last initial"), new HudChoice("code", "3-letter code", "The first three letters of the last name, like a TV graphic"));
    public static readonly HudOption NoDigits = HudOption.Bool("noDigits", "No numbers in names", false, "Some drivers have a number after their name (“Chris Walker2”)");
    public static readonly HudOption TimeFormat = HudOption.Choice("timeFormat", "Lap times", "full",
        new HudChoice("full", "1:42.123"), new HudChoice("mixed", "1:42.1"), new HudChoice("minutes", "1:42"),
        new HudChoice("sfull", "42.123"), new HudChoice("smixed", "42.1"), new HudChoice("s", "42"));
    public static readonly HudOption Decimals = HudOption.Int("decimals", "Gap decimals", 1, 0, 3);
    public static readonly HudOption BadgeFormat = HudOption.Choice("badgeFormat", "Badge shows", "both",
        new HudChoice("both", "License and iRating"), new HudChoice("license", "License only"), new HudChoice("rating", "iRating only"));
    public static readonly HudOption PitShow = HudOption.Choice("pitShow", "Pit column shows", "lap",
        new HudChoice("lap", "Lap of the last stop (L12)"), new HudChoice("since", "Laps since the last stop"), new HudChoice("stops", "Stops made (2×)"));
    public static readonly HudOption PitTime = HudOption.Bool("pitTime", "Time in the pit lane", true, "Seconds in the pit lane beside PIT, counting while a car is in it");
    public static readonly HudOption LastLaps = HudOption.Int("lastLaps", "Last laps shown", 1, 1, RaceState.RecentLapCount,
        help: "With the Last lap column: 2 or 3 also show the laps before it, to its left");
    public static readonly HudOption LastVsMine = HudOption.Bool("lastVsMine", "Last lap vs yours", false, "Last lap column: green when slower than your last lap, red when faster");
    public static readonly HudOption AvgLaps = HudOption.Int("avgLaps", "Laps in the average", 5, 3, 10);
    public static readonly HudOption PositionBlock = HudOption.Bool("posBlock", "Your position on a colored block", true);

    public static readonly HudOption ProAmOption = HudOption.Bool("proAm", "PRO / AM", true,
        "Names starting with PRO: a tag instead, and PRO and AM split like classes. Only in classes with PRO drivers");

    public static readonly HudOption MedalOption = HudOption.Bool("medals", "Gold / Silver / Bronze", true,
        "Names starting with [G], [S] or [B]: a tag instead, and each split like a class. Only in classes with tagged drivers. In a class with both, this one is used instead of PRO / AM");

    public static TierModes Modes(HudView v)
    {
        bool On(HudOption o) => v.Def.Option(o.Key) is not null && v.Options.Bool(o.Key);
        return new TierModes(On(ProAmOption), On(MedalOption));
    }

    public static bool TiersOn(HudView v, TierModes modes) => modes.Any && v.Frame.Session.League.Active(modes);

    [ThreadStatic] private static (TelemetryFrame? Frame, long Sequence, TierModes Modes, int[] Positions, Dictionary<(int Class, LeagueTier Tier), int> Counts)? _tierMemo;

    public static int TierPosition(HudView v, int car, TierModes modes)
    {
        var f = v.Frame;
        var memo = _tierMemo ??= (null, 0, default, new int[TelemetryFrame.MaxCars], new Dictionary<(int Class, LeagueTier Tier), int>());
        if (!ReferenceEquals(memo.Frame, f) || memo.Sequence != f.Sequence || memo.Modes != modes)
        {
            ProAm.Positions(v.Race.Standings, f.Session, modes, memo.Positions, memo.Counts);
            _tierMemo = memo = (f, f.Sequence, modes, memo.Positions, memo.Counts);
        }
        return (uint)car < (uint)memo.Positions.Length ? memo.Positions[car] : 0;
    }

    public static readonly HudOption ClassRowsOption = HudOption.Bool("classRows", "Class-colored rows", false, "Multiclass: every row tinted in its class color");

    public static readonly HudOption ClassBorderOption = HudOption.Bool("classBorder", "Class outlines", false, "Multiclass: an outline in the class color around each class");

    public static readonly HudOption ClassNamesOption = HudOption.Bool("classNames", "Class-colored names", false, "Multiclass: driver names and car numbers in their class color");

    public static readonly HudOption[] Shared =
    {
        NameFormat, NoDigits, ProAmOption, MedalOption, TimeFormat, Decimals, BadgeFormat, PitShow, PitTime, AvgLaps,
        PositionBlock, ClassRowsOption, ClassBorderOption, ClassNamesOption,
    };

    private static void Marks(HudPalette pal, TelemetryFrame f, int car, List<(string, Color, Color, FlagKind)> list, bool fastestOn, bool flagsOn)
    {
        int? cls = f.Session.NumCarClasses > 1 && f.Session.ByCar.TryGetValue(car, out var d) ? d.ClassId : null;
        if (flagsOn && DriverFlag(f, car) is var kind && kind != FlagKind.None) list.Add(("", default, default, kind));
        if (fastestOn && f.CarBestLap[car] > 0 && Fastest(f, cls) is { } fl && fl.Car == car) list.Add((HudTable.FastestMark, pal.Fastest, Color.White, FlagKind.None));
    }

    private sealed class FastestMemo
    {
        public TelemetryFrame? Frame;
        public long Sequence;
        public (int Car, double Time)? All;
        public bool AllKnown;
        public readonly Dictionary<int, (int Car, double Time)?> ByClass = new();
    }

    [ThreadStatic] private static FastestMemo? _fastest;

    internal static (int Car, double Time)? Fastest(TelemetryFrame f, int? classId)
    {
        var m = _fastest ??= new FastestMemo();
        if (!ReferenceEquals(m.Frame, f) || m.Sequence != f.Sequence)
        {
            m.Frame = f;
            m.Sequence = f.Sequence;
            m.AllKnown = false;
            m.ByClass.Clear();
        }
        if (classId is not { } c)
        {
            if (!m.AllKnown) { m.All = FieldOrder.FastestLap(f); m.AllKnown = true; }
            return m.All;
        }
        if (!m.ByClass.TryGetValue(c, out var known)) m.ByClass[c] = known = FieldOrder.FastestLap(f, c);
        return known;
    }

    private const double TrendFloor = 0.05;

    public static readonly HudOption MarksOption = HudOption.Bool("marks", "Fastest lap mark", true,
        "Beside the row: a stopwatch on the session's fastest lap (per class in multiclass)");

    public static readonly HudOption FlagMarksOption = HudOption.Bool("flagMarks", "Driver flags", false,
        "Beside the row: a driver's black, repair (meatball), disqualified or blue flag");

    public static FlagKind DriverFlag(TelemetryFrame f, int car)
    {
        var flags = f.CarFlags[car];
        return (flags & RaceFlags.Disqualify) != 0 ? FlagKind.Disqualified
            : (flags & RaceFlags.Black) != 0 ? FlagKind.Black
            : (flags & RaceFlags.Repair) != 0 ? FlagKind.Meatball
            : (flags & RaceFlags.Blue) != 0 ? FlagKind.Blue
            : FlagKind.None;
    }

    public static Column? Make(string id, HudPainter p, HudView v, Func<int, Cell> gap, string gapHeader)
    {
        var f = v.Frame;
        var r = v.Race;
        var pal = p.P;
        var None = Cell.Empty(pal);
        DriverEntry? D(int car) => f.Session.ByCar.TryGetValue(car, out var d) ? d : null;
        Color Text(int car) => car == f.PlayerCarIdx ? pal.Heading : pal.Text;
        bool multi = f.Session.NumCarClasses > 1;
        bool classInk = multi && v.Def.Option(ClassNamesOption.Key) is not null && v.Options.Bool(ClassNamesOption.Key);
        Color Ink(int car) => classInk ? p.ClassColor(f.Session, FieldOrder.ClassOf(f, car)) : Text(car);
        string Choice(HudOption o) => v.Def.Option(o.Key) is not null ? v.Options.Choice(o.Key) : o.Default;
        bool Flag(HudOption o) => v.Def.Option(o.Key) is not null ? v.Options.Bool(o.Key) : o.Default == "true";
        int Int(HudOption o) => v.Def.Option(o.Key) is not null ? v.Options.Int(o.Key) : int.Parse(o.Default, CultureInfo.InvariantCulture);
        string times = Choice(TimeFormat);
        string Time(double? t) => RaceFormat.LapTime(t, times);
        var modes = Modes(v);
        bool tiers = TiersOn(v, modes);
        bool tagBesideClassPos = tiers && v.Options.Columns("columns").Contains("cpos");
        Func<int, LeagueTier> tierTag = car => ProAm.TierOf(f.Session, car, modes);
        switch (id)
        {
            case "pos":
                return new Column(id, "P", "00", HAlign.Right, car => new Cell(f.CarPosition[car] > 0 ? f.CarPosition[car].ToString() : RaceFormat.Missing, Text(car), car == f.PlayerCarIdx,
                    Pill: f.CarSurface[car] == TrackSurface.OffTrack && f.CarActive(car) ? HudPalette.FlagYellow : null));
            case "cpos":
                return new Column(id, "P", "P00", HAlign.Center, car =>
                {
                    int cp = tiers ? TierPosition(v, car, modes) : r.StandingOf(car)?.ClassPosition ?? f.CarClassPosition[car];
                    return new Cell(cp > 0 ? cp.ToString() : RaceFormat.Missing, Text(car),
                        Pill: f.CarSurface[car] == TrackSurface.OffTrack && f.CarActive(car) ? HudPalette.FlagYellow : null);
                }) { TierTag = tagBesideClassPos ? tierTag : null };
            case "change":
                return new Column(id, "±", "▲00", HAlign.Right, car => r.PositionsGained(car) switch
                {
                    > 0 and var g => new Cell(PooledText.Number("▲", g), pal.GoodText),
                    < 0 and var l => new Cell(PooledText.Number("▼", -l), pal.DangerText),
                    0 => new Cell("–", pal.Faint),
                    _ => None,
                });
            case "num": return new Column(id, "#", "#000", HAlign.Center, car => D(car) is { CarNumber.Length: > 0 } d ? new Cell(PooledText.Concat("#", d.CarNumber), classInk || (multi && v.Def.Option(TableLooks.NumberLook.Key) is not null && v.Options.Choice(TableLooks.NumberLook.Key) == TableLooks.NumClassText) ? p.ClassColor(f.Session, FieldOrder.ClassOf(f, car)) : pal.Muted) : None);
            case "name":
                string nameFormat = Choice(NameFormat);
                bool noDigits = Flag(NoDigits);
                return new Column(id, "DRIVER", nameFormat == "last" ? "Lastname" : nameFormat == "code" ? "WWW" : "Driver Lastname", HAlign.Left, car =>
                {
                    var d = D(car);
                    string name = d is null ? PooledText.Number("Car ", car) : d.Name.Length > 0 ? RaceFormat.Name(d.Name, nameFormat, noDigits) : d.TeamName;
                    return new Cell(name, Ink(car), true);
                }, Flex: true)
                {
                    Marks = Flag(MarksOption) || Flag(FlagMarksOption) ? (car, list) => Marks(pal, f, car, list, Flag(MarksOption), Flag(FlagMarksOption)) : null,
                    TierTag = tiers && !tagBesideClassPos ? tierTag : null,
                    Robot = f.Simulated ? null : car => D(car) is { IsAi: true },
                    Shorter = nameFormat != "full" ? null
                        : car => D(car) is { Name.Length: > 0 } d ? RaceFormat.Name(d.Name, "first", noDigits) : null,
                };
            case "logo":
                return new Column(id, "", "MMM", HAlign.Center, _ => new Cell("", pal.Faint))
                {
                    Draw = (painter, car, box, dim) =>
                    {
                        if (D(car) is { } d && HudArt.Logo(CarBrands.Of(d.CarPath, d.CarName)) is { } logo)
                            painter.Picture(logo, RectangleF.Inflate(box, -1, -box.Height * 0.16f), dim);
                    },
                };
            case "team": return new Column(id, "TEAM", "Team Name Here", HAlign.Left, car => D(car) is { TeamName.Length: > 0 } d ? new Cell(d.TeamName, pal.Muted) : None);
            case "badge":
                string badgeFormat = Choice(BadgeFormat);
                return new Column(id, "LICENSE", badgeFormat switch { "license" => "A 4.99", "rating" => "0.0k", _ => "A 4.99 0.0k" }, HAlign.Left,
                    car => D(car) is { } d ? new Cell(RaceFormat.License(d.License), pal.Text) : None)
                {
                    Draw = (painter, car, box, dim) => { if (D(car) is { } d) HudTable.Badge(painter, box, d.License, d.IRating, badgeFormat, dim, car == v.Frame.PlayerCarIdx, true, true); },
                };
            case "avglap":
                int avgLaps = Int(AvgLaps);
                return new Column(id, "AVG", "0:00.000", HAlign.Right, car => new Cell(Time(r.PaceOf(car, avgLaps)), pal.Muted));
            case "iryou":
                return new Column(id, "YOU iR", "+000", HAlign.Right, car => IRatingYouAt(v, car) is not { } c ? None
                    : Math.Round(c) == 0 ? new Cell("0", pal.Muted) : new Cell(Signed(c), c > 0 ? pal.GoodText : pal.DangerText));
            case "pitted":
                return new Column(id, "STOP", "Stopped", HAlign.Center, car => PitCycleOf(v, car) switch
                {
                    PitCycle.Stopped => new Cell("Stopped", pal.GoodText),
                    PitCycle.ToGo => new Cell("To go", pal.WarnText, true),
                    _ => Cell.Blank(pal),
                });
            case "lapsdone": return new Column(id, "LAPS", "000", HAlign.Right, car => new Cell(f.CarLapCompleted[car] > 0 ? f.CarLapCompleted[car].ToString(CultureInfo.InvariantCulture) : RaceFormat.Missing, pal.Muted));
            case "irchange":
                return new Column(id, "iR ±", "+000", HAlign.Right, car => r.IRatingChangeOf(car) is not { } c ? None
                    : Math.Round(c) == 0 ? new Cell("0", pal.Muted) : new Cell(Signed(c), c > 0 ? pal.GoodText : pal.DangerText));
            case "last":
                bool vsMine = Flag(LastVsMine);
                return new Column(id, "LAST LAP", Time(538.888), HAlign.Right, car =>
                {
                    double t = f.CarLastLap[car];
                    int me = f.PlayerCarIdx;
                    var ink = Text(car);
                    if (vsMine && t > 0 && car != me && (uint)me < TelemetryFrame.MaxCars && f.CarLastLap[me] is > 0 and var mine && Math.Abs(t - mine) >= 0.0005)
                        ink = t > mine ? pal.GoodText : pal.DangerText;
                    return new Cell(Time(t > 0 ? t : null), ink);
                });
            case "last2" or "last3":
                int lapsBack = id == "last2" ? 1 : 2;
                return new Column(id, PooledText.Number("LAP −", lapsBack + 1), Time(538.888), HAlign.Right, car => new Cell(Time(r.RecentLap(car, lapsBack)), pal.Muted));
            case "best":
                return new Column(id, "BEST", Time(538.888), HAlign.Right, car =>
                {
                    double t = f.CarBestLap[car];
                    bool fastest = t > 0 && Fastest(f, D(car)?.ClassId) is { } fl && fl.Car == car;
                    return new Cell(Time(t > 0 ? t : null), fastest ? pal.Fastest : Text(car), fastest);
                });
            case "delta":
                return new Column(id, "Δ LAST", "+0.00", HAlign.Right, car =>
                {
                    int me = f.PlayerCarIdx;
                    if (car == me || (uint)me >= TelemetryFrame.MaxCars || f.CarLastLap[car] <= 0 || f.CarLastLap[me] <= 0) return None;
                    double d = f.CarLastLap[car] - f.CarLastLap[me];
                    return new Cell(RaceFormat.Gap(d, 2), d > 0 ? pal.GoodText : pal.DangerText);
                });
            case "pit":
                string pitShow = Choice(PitShow);
                bool pitTime = Flag(PitTime);
                return new Column(id, pitShow == "lap" ? "PIT LAP" : "PIT", pitTime ? "PIT 00" : "L00", HAlign.Center, car =>
                {
                    if (r.Towing(car))
                        return new Cell(pitTime && r.TowLeft(car) is { } towLeft ? PooledText.Number("TOW ", Math.Ceiling(towLeft), "0", CultureInfo.CurrentCulture) : "TOW", pal.Text, Pill: pal.Danger);
                    if (f.CarOnPitRoad[car])
                        return new Cell(pitTime && r.PitLaneTime(car) is { } inLane ? PooledText.Number("PIT ", inLane, "0", CultureInfo.CurrentCulture) : "PIT", pal.Text, Pill: pal.Heading);
                    if (r.OnOutLap(car)) return new Cell("OUT", pal.Text, Pill: pal.Heading);
                    return pitShow switch
                    {
                        "stops" => r.StopsOf(car) is > 0 and var n ? new Cell(PooledText.Number("", n, "×"), pal.Muted) : None,
                        "since" => r.LastPitLap(car) is not null && r.StintLapsOf(car) is { } since ? new Cell(PooledText.Number("", since, " L"), pal.Muted) : None,
                        _ => r.LastPitLap(car) is { } lap ? new Cell(PooledText.Number("L", lap), pal.Muted) : None,
                    };
                });
            case "stint": return new Column(id, "STINT", "00 L", HAlign.Right, car => r.StintLapsOf(car) is { } stint ? new Cell(PooledText.Number("", stint, " L"), pal.Muted) : None);
            case "tire":
                return new Column(id, "TIRE", "W", HAlign.Center, car => TireLetters.Of(f, car) is not { } letter ? None : new Cell(letter, letter switch
                {
                    "S" or "A" => pal.DangerText,
                    "M" => pal.WarnText,
                    "I" => pal.GoodText,
                    "W" => pal.Lapped,
                    "H" => pal.Heading,
                    _ => pal.Text,
                }, true));
            case "out": return new Column(id, "", "OUT", HAlign.Center, car => r.OnOutLap(car) ? new Cell("OUT", pal.Text, Pill: pal.Heading) : Cell.Blank(pal));
            case "inc": return FieldDataColumns.Incidents(id, v, pal, None);
            case "trend":
                double? trendLap = (uint)f.PlayerCarIdx < TelemetryFrame.MaxCars ? FieldOrder.LapTimeOf(f, f.PlayerCarIdx) : null;
                return new Column(id, "", "▼0.0", HAlign.Right, car =>
                {
                    if (car == f.PlayerCarIdx || r.Gaps.Trend(car) is not { } t) return Cell.Blank(pal);
                    string arrow = t < 0 ? "▼" : "▲";
                    string rate;
                    if (trendLap is { } lap)
                    {
                        double perLap = t * lap;
                        if (Math.Abs(perLap) < TrendFloor) return Cell.Blank(pal);
                        rate = PooledText.Number(arrow, Math.Min(9.9, Math.Abs(perLap)), "0.0", CultureInfo.InvariantCulture);
                    }
                    else if (Math.Abs(t) < 0.01) return Cell.Blank(pal);
                    else rate = arrow;
                    bool ahead = FieldOrder.GapSeconds(f, f.PlayerCarIdx, car, r.Profile) is > 0;
                    return t < 0 ? new Cell(rate, ahead ? pal.GoodText : pal.WarnText) : new Cell(rate, pal.Faint);
                });
            case "gap": return new Column(id, gapHeader, "+0:00.0", HAlign.Right, gap) { Big = true };
            case "laps":
                return new Column(id, "LAP", "+0L", HAlign.Right, car =>
                {
                    int me = f.PlayerCarIdx;
                    if (car == me || (uint)me >= TelemetryFrame.MaxCars || FieldOrder.Distance(f, car) is not { } dc || FieldOrder.Distance(f, me) is not { } dm) return None;
                    int diff = (int)Math.Round(dc - dm - FieldOrder.Wrap(f.CarLapDistPct[car], f.CarLapDistPct[me]));
                    return diff == 0 ? None : new Cell(PooledText.Number(diff > 0 ? "+" : "−", Math.Abs(diff), "L"), diff > 0 ? pal.DangerText : pal.Slate);
                });
        }
        return FieldDataColumns.Make(id, p, v);
    }

    public static void InlineBadge(List<Column> cols, HudPainter p, HudView v)
    {
        for (int i = 0; i < cols.Count; i++)
            if (cols[i].Id == "name")
                cols[i] = cols[i] with { PitTag = null, PitTagShown = null, Moved = null, InlineBadge = null, TierTag = null, Robot = null };
    }

    public static float AddOlderLaps(List<Column> cols, HudPainter p, HudView v, Font font, float width)
    {
        int lastAt = cols.FindIndex(c => c.Id == "last");
        int older = lastAt < 0 || v.Def.Option(LastLaps.Key) is null ? 0 : v.Options.Int(LastLaps.Key) - 1;
        for (int back = older + 1; back >= 2; back--)
            cols.Insert(lastAt++, Make(back == 2 ? "last2" : "last3", p, v, _ => Cell.Empty(p.P), "")!);
        float natural = HudTable.Natural(p, cols, font);
        while (older > 0 && HudTable.Natural(p, cols, font) > width)
        {
            cols.RemoveAt(lastAt - older);
            lastAt--;
            older--;
        }
        return natural;
    }

    private sealed class IRatingMemo
    {
        public TelemetryFrame? Frame;
        public long Sequence = -1;
        public readonly int[] Ratings = new int[TelemetryFrame.MaxCars];
        public readonly int[] Place = new int[TelemetryFrame.MaxCars];
        public int Count, Mine;
    }

    [ThreadStatic] private static IRatingMemo? _irYou;

    internal static double? IRatingYouAt(HudView v, int car)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        if (f.SessionKind != SessionKind.Race || (uint)car >= TelemetryFrame.MaxCars || (uint)me >= TelemetryFrame.MaxCars) return null;
        var m = _irYou ??= new IRatingMemo();
        if (!ReferenceEquals(m.Frame, f) || m.Sequence != f.Sequence)
        {
            m.Frame = f;
            m.Sequence = f.Sequence;
            m.Count = 0;
            m.Mine = 0;
            Array.Fill(m.Place, 0);
            int myClass = FieldOrder.ClassOf(f, me);
            var list = v.Race.Standings;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (FieldOrder.ClassOf(f, s.CarIdx) != myClass || s.ClassPosition <= 0 || !f.Session.ByCar.TryGetValue(s.CarIdx, out var d) || d.IRating is not > 0 || d.IsPaceCar || d.IsSpectator) continue;
                m.Ratings[m.Count] = d.IRating.Value;
                m.Place[s.CarIdx] = ++m.Count;
                if (s.CarIdx == me) m.Mine = d.IRating.Value;
            }
        }
        return m.Place[car] > 0 ? IRatingAtPlace.Change(m.Ratings.AsSpan(0, m.Count), m.Mine, m.Place[car]) : null;
    }

    private sealed class PitMemo
    {
        public TelemetryFrame? Frame;
        public long Sequence = -1;
        public readonly int[] Classes = new int[16], Most = new int[16];
        public int Count;
    }

    [ThreadStatic] private static PitMemo? _pits;

    internal static PitCycle PitCycleOf(HudView v, int car)
    {
        var f = v.Frame;
        var r = v.Race;
        if ((uint)car >= TelemetryFrame.MaxCars) return PitCycle.Unknown;
        var m = _pits ??= new PitMemo();
        if (!ReferenceEquals(m.Frame, f) || m.Sequence != f.Sequence)
        {
            m.Frame = f;
            m.Sequence = f.Sequence;
            m.Count = 0;
            var list = r.Standings;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                int cls = FieldOrder.ClassOf(f, s.CarIdx);
                int at = Array.IndexOf(m.Classes, cls, 0, m.Count);
                if (at < 0)
                {
                    if (m.Count == m.Classes.Length) continue;
                    at = m.Count++;
                    m.Classes[at] = cls;
                    m.Most[at] = 0;
                }
                m.Most[at] = Math.Max(m.Most[at], r.StopsOf(s.CarIdx));
            }
        }
        int k = Array.IndexOf(m.Classes, FieldOrder.ClassOf(f, car), 0, m.Count);
        return k < 0 ? PitCycle.Unknown : PitCycles.Of(r.StopsOf(car), m.Most[k]);
    }

    private static string Signed(double c)
    {
        double whole = Math.Abs(Math.Round(c));
        return whole < 1e9 ? PooledText.Number(c > 0 ? "+" : "−", (long)whole) : (c > 0 ? "+" : "−") + whole;
    }
}

internal sealed class RelativeWidget : HudWidget
{
    private static readonly string[] StackParts = { "lapwarn", "headings", "rows", "pinned" };
    private readonly RowEffects _fx = new();

    public override bool Animating => _fx.Busy || _glideY.Busy || _scaleGlide.Busy;

    private readonly Glide _glideY = new(TelemetryFrame.MaxCars, 10), _scaleGlide = new(1, 4);

    private readonly List<(int Car, RectangleF Row)> _hits = new();
    private readonly ClassRuns _runs = new();
    private readonly List<Column> _cols = new();

    public const string Table = "table", Scaled = "scaled", Three = "three";

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Table,
            new HudChoice(Table, "Table"),
            new HudChoice(Scaled, "Time-scaled", "Cars placed on a line by their gap in seconds, so bunched cars look bunched"),
            new HudChoice(Three, "Three cars", "Only the car ahead, you and the car behind, in big type")),
        HudOption.Int("ahead", "Cars ahead", 4, 0, 10),
        HudOption.Int("behind", "Cars behind", 4, 0, 10),
        HudOption.Columns("columns", "Columns", "cpos,num,name,badge,last,gap",
            FieldColumns.Pos, FieldColumns.ClassPos, FieldColumns.Change, FieldColumns.Number, FieldColumns.Logo, FieldColumns.Name, FieldColumns.Team,
            FieldColumns.Badge, FieldColumns.IRatingChange, FieldColumns.IRatingYou, FieldColumns.Last, FieldColumns.Best, FieldColumns.AvgLap,
            FieldColumns.PaceDelta, FieldColumns.Laps, FieldColumns.LapsDone, FieldColumns.Pit, FieldColumns.OutLap, FieldColumns.Stint, FieldColumns.Tire, FieldColumns.Incidents, FieldColumns.Trend,
            new HudChoice("gap", "Gap (seconds)"), FieldDataColumns.Stops, FieldDataColumns.Pace),
        HudOption.Choice("hidePits", "Cars in the pits", "false", new HudChoice("false", "Show them"),
            new HudChoice("stall", "Hide cars parked in their pit stall", "Cars driving down the pit lane still show"), new HudChoice("true", "Hide every car in the pit lane")),
        FieldColumns.LastLaps,
        HudOption.Bool("battleMark", "Battle mark", true, "A lit bar at the end of the row of a same-class car within the close gap"),
        HudOption.Number("close", "Close gap", 1.2, 0, 5, 0.1, Units.S, "Same-class cars within this gap are highlighted (battles)."),
        RowLooks.LapColors,
        RowLooks.LapPattern,
        HudOption.Bool("gapBars", "Gap bars", false, "A thin bar beside each gap, longer for a bigger gap"),
        FieldColumns.LastVsMine,
        HudOption.Bool("pitTag", "Pit tag beside names", true, "PIT or OUT beside the name while no pit or out lap column is shown"),
        FieldColumns.MarksOption, FieldColumns.FlagMarksOption,
        HudOption.Bool("title", "Title row", true, "Your place in class, the lap and the time left"),
        HudOption.Columns("header", "Header", "best,last,sof,inc", Strips.Header),
        HudOption.Columns("footer", "Footer", "track,air,wind,cars", Strips.Footer),
        HudOption.Bool("showHeader", "Column headings", true),
        HudOption.Bool("highlightMe", "Highlight my row", true, "Your row tinted in the accent color, your position in a block"),
        HudOption.Bool("stripes", "Row shading", true),
        HudFlags.BannerOption,
    }.Concat(FieldColumns.Shared).Concat(RowLooks.Shared).Concat(TableLooks.Shared).Concat(FieldDataColumns.Options).Concat(ClosingFast.Options).Concat(PinnedRows.Options).Concat(LappingWarning.Options).Select(o => o.Key switch
    {
        "posBlock" => o with { Default = "false" },
        "decimals" => o with { Default = "1" },
        "badgeFormat" => o with { Default = "license" },
        _ => o,
    }).ToArray();

    private PointF _inset;

    public override void Draw(HudPainter p, HudView v)
    {
        string banner = v.Options.Choice("flagBanner");
        var (l, t, r, b) = HudFlags.Room(banner);
        float spare = HudTable.FastestRoom(p, v, 1.42f * TableLooks.RowScale(v));
        r += spare;
        _inset = new PointF(l, t);
        p.Inset(l, t, r, b);
        try { DrawTable(p, v); }
        finally
        {
            var outer = p.EndInset();
            var kind = v.Frame.Status == SimStatus.Connected ? HudFlags.BannerKind(v.Frame.Flags, v.Frame.SessionKind == SessionKind.Race) : FlagKind.None;
            if (kind == FlagKind.None && p.IsPreview) kind = FlagKind.Yellow;
            HudFlags.DrawBanner(p, outer, kind, banner, spare);
            if (t > 0) p.Region("flag", new RectangleF(outer.X, outer.Y, outer.Width - spare, t));
        }
    }

    private void DrawTable(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Relative")) return;
        var f = v.Frame;
        var o = v.Options;
        _hits.Clear();
        float pad = 6 * p.Density, sep = p.PieceGap;
        var header = o.Columns("header");
        var footer = o.Columns("footer");
        float pill = p.PillHeight;
        float minRows = p.LineHeight(p.Body) * 1.42f * TableLooks.RowScale(v) * p.Density * 3;
        var fbox = p.Bounds;
        bool title = o.Bool("title") && p.TitleRowShown;
        int strips = (title ? 1 : 0) + (header.Count > 0 ? 1 : 0) + (footer.Count > 0 ? 1 : 0);
        if (footer.Count > 0 && fbox.Height - pad * 2 - (pill + sep) * strips < minRows) { footer = Array.Empty<string>(); strips--; }
        if (header.Count > 0 && fbox.Height - pad * 2 - (pill + sep) * strips < minRows) { header = Array.Empty<string>(); strips--; }
        if (title && fbox.Height - pad * 2 - (pill + sep) * strips < minRows) { title = false; strips--; }
        var whole = fbox;
        fbox = HudTable.Blocks(p, v, "relative.blocks", fbox, title, header.Count > 0, footer.Count > 0, pill, sep, out var tr, out var hr, out var fr);
        p.TitledPanel(whole, title ? tr : RectangleF.Empty);
        if (title)
        {
            p.TitleText(tr, "Relative", TitleRight(v));
            HudTable.BlockSeam(p, whole, tr);
            p.Region("title", tr);
        }
        if (header.Count > 0)
        {
            Strips.HeaderLine(p, v, header, hr);
            HudTable.BlockSeam(p, whole, hr);
        }
        if (footer.Count > 0)
        {
            Strips.FooterLine(p, v, footer, fr);
            HudTable.BlockSeam(p, whole, fr);
        }
        var area = fbox.Inflated(-pad, -pad);
        var font = p.Body;
        float rowH = p.LineHeight(font) * 1.42f * TableLooks.RowScale(v) * p.Density;
        string look = o.Choice("style");
        _fx.Begin(p, v, true, look == Table);
        TableLooks.Begin(p, v);
        if (look is Scaled or Three)
        {
            p.Region("rows", area);
            float around = (pill + sep) * strips + pad * 2;
            if (look == Three) DrawThree(p, v, area, around);
            else DrawScaled(p, v, area, around);
            return;
        }
        bool headings = o.Bool("showHeader");
        float headH = headings ? p.LineHeight(p.Tiny) + 4 : 0;
        var lapping = LappingWarning.Find(p, v);
        float warnH = lapping.Found ? rowH : 0;
        int fit = Math.Max(1, (int)((area.Height - headH - warnH) / rowH));
        int ahead = o.Int("ahead"), behind = o.Int("behind");
        while (ahead + behind + 1 > fit && (ahead > 0 || behind > 0))
        {
            if (ahead >= behind && ahead > 0) ahead--;
            else behind--;
        }
        if (p.FillHeight)
            while (ahead + behind + 1 < fit)
            {
                if (behind <= ahead) behind++;
                else ahead++;
            }
        string pits = o.Choice("hidePits");
        int player = f.PlayerCarIdx;
        Func<int, bool> shownCar = car => v.ClassShown(car) && !(pits == "stall" && car != player && f.CarSurface[car] == TrackSurface.InPitStall);
        var rows = FieldOrder.Relative(f, ahead, behind, pits == "true", shownCar, v.Race.Profile);
        int found = 0;
        foreach (var r in rows) if (r.TrackDistance > 0) found++;
        if (p.FillHeight && found < ahead)
        {
            behind += ahead - found;
            ahead = found;
            rows = FieldOrder.Relative(f, ahead, behind, pits == "true", shownCar, v.Race.Profile);
        }
        rows = PinnedRows.Relative(v, rows, Math.Max(1, (int)((area.Height - headH - warnH - PinnedRows.Room(p)) / rowH)), ref ahead, ref behind, pits == "true", shownCar, _pins);
        double close = o.Number("close");
        int me = f.PlayerCarIdx;
        var columns = o.Columns("columns");
        bool pitTag = o.Bool("pitTag") && !columns.Contains("pit") && !columns.Contains("out");
        var race = v.Race;
        var cols = _cols;
        cols.Clear();
        bool gapBars = o.Bool("gapBars");
        foreach (var id in columns)
            if (FieldColumns.Make(id, p, v, car => GapCell(p, v, rows, car), "GAP S") is { } c)
            {
                if (id == "gap" && gapBars) cols.Add(GapBarColumn(p, v, rows, close));
                cols.Add(id != "name" ? c : c with
                {
                    PitTag = !pitTag && !_fx.PitTags ? null : car => f.CarOnPitRoad[car] ? "PIT" : pitTag && race.OnOutLap(car) ? "OUT" : null,
                    PitTagShown = _fx.PitShown,
                    Moved = _fx.Moved,
                });
            }
        FieldColumns.InlineBadge(cols, p, v);
        TableLooks.Apply(cols, p, v);
        var fitFont = RowLooks.OwnFont(v) ? RowLooks.MyFont(p, v, font) : font;
        float natural = FieldColumns.AddOlderLaps(cols, p, v, fitFont, area.Width);
        var fitted = HudTable.Fit(p, cols, area.Width, fitFont);
        float chrome = (pill + sep) * strips;
        p.Need(natural + pad * 2, chrome + pad * 2 + headH + (o.Int("ahead") + o.Int("behind") + 1) * rowH);
        var style = RowStyle.Of(v);
        float y = area.Y;
        p.Region("rows", area);
        Span<RectangleF> stack = stackalloc RectangleF[4];
        float pinsH = _pins.Count > 0 ? PinnedRows.Room(p) + _pins.Count * rowH : -1;
        p.Arrange(v, "relative.stack", area, false, 0, StackParts, stackalloc float[] { warnH > 0 ? warnH : -1, headings ? headH : -1, 0, pinsH }, stack);
        var pinsArea = stack[3];
        if (lapping.Found) LappingWarning.Draw(p, v, new RectangleF(stack[0].X, stack[0].Y, stack[0].Width, rowH - p.RowGap), lapping);
        if (headings)
        {
            HudTable.Header(p, fitted, stack[1]);
            p.Region("headings", stack[1]);
        }
        y = stack[2].Y;
        area = stack[2];
        int missingAbove = ahead;
        foreach (var r in rows) if (r.TrackDistance > 0) missingAbove--;
        y += Math.Max(0, missingAbove) * rowH;
        bool highlight = o.Bool("highlightMe"), stripes = o.Bool("stripes");
        bool multiclass = f.Session.NumCarClasses > 1;
        bool classRows = multiclass && o.Bool("classRows"), classBorder = multiclass && o.Bool("classBorder");
        int myClass = FieldOrder.ClassOf(f, me);
        bool battleMark = o.Bool("battleMark");
        var myPalette = _fx.MyPalette(p);
        var myFont = RowLooks.MyFont(p, v, font);
        Span<int> listed = stackalloc int[rows.Count + _pins.Count];
        for (int i = 0; i < rows.Count; i++) listed[i] = rows[i].CarIdx;
        for (int i = 0; i < _pins.Count; i++) listed[rows.Count + i] = _pins[i];
        int closing = ClosingFast.Car(p, v, listed);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var box = new RectangleF(area.X, _fx.RowY(row.CarIdx, y, rowH, area, rowH - p.RowGap), area.Width, rowH - p.RowGap);
            int emphasis = row.IsPlayer && highlight ? 1 : row.CarIdx == v.Race.SelectedCar ? 2 : 0;
            bool dim = _fx.Dim(row.CarIdx, f.CarOnPitRoad[row.CarIdx] && !row.IsPlayer) || _fx.LapDim(row.LapDiff, row.IsPlayer);
            int classId = FieldOrder.ClassOf(f, row.CarIdx);
            bool runTop = classBorder && (i == 0 || FieldOrder.ClassOf(f, rows[i - 1].CarIdx) != classId);
            bool runBottom = classBorder && (i == rows.Count - 1 || FieldOrder.ClassOf(f, rows[i + 1].CarIdx) != classId);
            if (classBorder) box = HudTable.ClassGap(p, box, runTop && i > 0, runBottom && i < rows.Count - 1);
            var clip = p.ClipEnds(box, HudTable.ClassRadius(p), runTop, runBottom);
            var cls = p.ClassColor(f.Session, classId);
            Color? tint = _fx.LapTint(p, v, row.LapDiff, row.IsPlayer);
            if (classRows) HudTable.ClassFill(p, box, cls, dim);
            else if (classBorder) p.Fill(box, HudPalette.Alpha(cls, 22));
            _fx.Under(p, v, box, row.CarIdx, row.LapDiff, row.IsPlayer, dim);
            if (row.CarIdx == closing) ClosingFast.Under(p, box, dim);
            if (_fx.LapHatch(p, v, row.LapDiff, row.IsPlayer) is { } hatch) Hatch(p, box, hatch, dim);
            var basis = p.P;
            if (emphasis == 1 && myPalette is not null) p.P = myPalette;
            HudTable.Row(p, fitted, box, row.CarIdx, cls, emphasis, dim, row.IsPlayer ? myFont : font, tint, stripes && !classBorder && i % 2 == 1, style, classRows, !classBorder, !classRows);
            if (i > 0) TableLooks.Divide(p, box);
            _fx.Over(p, box, row.CarIdx, row.IsPlayer);
            if (row.CarIdx == closing) ClosingFast.Over(p, box, dim);
            p.P = basis;
            if (battleMark && !row.IsPlayer && row.LapDiff == 0 && classId == myClass && row.Gap is { } g && Math.Abs(g) <= close) Fight(p, box);
            p.Unclip(clip);
            if (classBorder) _runs.Add(classId, cls, box);
            if (row.IsPlayer) p.Region("myrow", box);
            _hits.Add((row.CarIdx, box));
            y += rowH;
        }
        bool alone = rows.Count == 1;
        if (_pins.Count > 0) DrawPins(p, v, fitted, pinsArea, pinsArea.Y, rowH, rows, font, style, closing);
        _runs.Outline(p);
        HudTable.Track(p, fitted, RectangleF.FromLTRB(area.X, area.Y, area.Right, Math.Max(y, area.Y + rowH)));
        if (alone && _pins.Count == 0 && ahead + behind > 0 && y + rowH <= area.Bottom + 1)
            p.Text("No other cars near you", p.Small, p.P.Faint, new RectangleF(area.X, y, area.Width, rowH), HAlign.Center);
    }

    private readonly List<int> _pins = new();

    private float DrawPins(HudPainter p, HudView v, List<(Column Col, float Width)> fitted, RectangleF area, float y, float rowH, List<RelativeRow> rows, Font font, RowStyle style, int closing)
    {
        var f = v.Frame;
        float room = PinnedRows.Room(p);
        if (y + room + rowH > area.Bottom + 1) return y;
        PinnedRows.Divider(p, area, y);
        p.Region("pins", new RectangleF(area.X, y, area.Width, room));
        y += room;
        foreach (int car in _pins)
        {
            if (y + rowH > area.Bottom + 1) break;
            var row = PinnedRows.RowOf(f, car, v.Race.Profile);
            rows.Add(row);
            var box = new RectangleF(area.X, y, area.Width, rowH - p.RowGap);
            bool dim = _fx.Dim(car, f.CarOnPitRoad[car]) || _fx.LapDim(row.LapDiff, false);
            var cls = p.ClassColor(f.Session, FieldOrder.ClassOf(f, car));
            _fx.Under(p, v, box, car, row.LapDiff, false, dim);
            if (car == closing) ClosingFast.Under(p, box, dim);
            HudTable.Row(p, fitted, box, car, cls, car == v.Race.SelectedCar ? 2 : 0, dim, font, _fx.LapTint(p, v, row.LapDiff, false), false, style);
            if (car == closing) ClosingFast.Over(p, box, dim);
            _hits.Add((car, box));
            y += rowH;
        }
        return y;
    }

    private static Column GapBarColumn(HudPainter p, HudView v, List<RelativeRow> rows, double close)
    {
        var f = v.Frame;
        double most = 1;
        foreach (var r in rows) if (!r.IsPlayer && r.Gap is { } g) most = Math.Max(most, Math.Abs(g));
        int myClass = FieldOrder.ClassOf(f, f.PlayerCarIdx);
        return new Column(GapBar, "", "MMMMMM", HAlign.Right, _ => Cell.Blank(p.P))
        {
            Draw = (painter, car, box, dim) =>
            {
                if (car == f.PlayerCarIdx) return;
                RelativeRow? row = null;
                foreach (var r in rows) if (r.CarIdx == car) { row = r; break; }
                if (row?.Gap is not { } gap) return;
                float t = MathF.Max(2, MathF.Round(3 * painter.Density));
                float y = MathF.Round(box.Y + (box.Height - t) / 2);
                var track = new RectangleF(box.X + 2, y, Math.Max(0, box.Width - 4), t);
                painter.Fill(track, HudPalette.Alpha(painter.P.LineStrong, dim ? 25 : 45));
                float w = Math.Max(t, track.Width * (float)Math.Min(1, Math.Abs(gap) / most));
                bool battle = row.Value.LapDiff == 0 && FieldOrder.ClassOf(f, car) == myClass && Math.Abs(gap) <= close;
                var c = battle ? painter.P.Warn : painter.P.Muted;
                painter.Fill(new RectangleF(track.Right - w, y, w, t), HudPalette.Alpha(c, dim ? 120 : 220));
            },
        };
    }

    public const string GapBar = "gapbar";

    internal static void Hatch(HudPainter p, RectangleF box, Color c, bool dim)
    {
        float step = MathF.Max(5, MathF.Round(7 * p.Density));
        var ink = HudPalette.Alpha(c, dim ? 28 : 46);
        float w = box.Width, h = box.Height;
        for (float t = step / 2; t < w + h; t += step)
        {
            float x1 = box.X + t, y1 = box.Y, x2 = box.X + t - h, y2 = box.Bottom;
            if (x1 > box.Right) { y1 = box.Y + (x1 - box.Right); x1 = box.Right; }
            if (x2 < box.X) { y2 = box.Bottom - (box.X - x2); x2 = box.X; }
            if (y2 - y1 < 1) continue;
            p.Line(x1, y1, x2, y2, ink, 1);
        }
    }

    private static Func<int, bool> ShownCars(HudView v)
    {
        var f = v.Frame;
        string pits = v.Options.Choice("hidePits");
        int player = f.PlayerCarIdx;
        return car => v.ClassShown(car) && !(pits == "stall" && car != player && f.CarSurface[car] == TrackSurface.InPitStall);
    }

    private static readonly string[] ThreeParts = { "ahead", "you", "behind" };

    private void DrawThree(HudPainter p, HudView v, RectangleF area, float around)
    {
        var f = v.Frame;
        var o = v.Options;
        float d = p.Density, gap = MathF.Round(3 * d);
        float least = p.LineHeight(p.Bold) * 1.5f;
        p.Need(Math.Max(220, p.Measure("P00  Driver Lastname  +00.0", p.Bold) + 40 * d) + around, around + least * 3 + gap * 2);
        var rows = FieldOrder.Relative(f, 1, 1, o.Choice("hidePits") == "true", ShownCars(v), v.Race.Profile);
        RelativeRow? ahead = null, mine = null, behind = null;
        foreach (var r in rows)
        {
            if (r.IsPlayer) mine = r;
            else if (r.TrackDistance > 0) ahead = r;
            else behind = r;
        }
        Span<RectangleF> boxes = stackalloc RectangleF[3];
        p.Arrange(v, "relative.three", area, false, gap, ThreeParts, stackalloc float[] { 0, 0, 0 }, boxes);
        Span<int> behindCar = stackalloc int[] { behind?.CarIdx ?? -1 };
        int closing = ClosingFast.Car(p, v, behindCar);
        double close = o.Number("close");
        bool lapColors = o.Bool("lapColors") && f.SessionKind == SessionKind.Race;
        for (int i = 0; i < 3; i++)
        {
            var box = boxes[i];
            if (box.Height < 2) continue;
            var row = i == 0 ? ahead : i == 1 ? mine : behind;
            if (row is not { } r)
            {
                p.Fill(box, HudPalette.Alpha(p.P.Heading, 6));
                p.Text(i == 0 ? "No car ahead" : i == 2 ? "No car behind" : "", p.Small, p.P.Faint, box, HAlign.Center, VAlign.Center);
                continue;
            }
            box.Y = _glideY.To(r.CarIdx, box.Y, p.ReducedMotion);
            ThreeRow(p, v, box, r, close, lapColors);
            if (r.CarIdx == closing) ClosingFast.Over(p, box, false);
            if (r.IsPlayer) p.Region("myrow", box);
            _hits.Add((r.CarIdx, box));
        }
    }

    private static void ThreeRow(HudPainter p, HudView v, RectangleF box, RelativeRow r, double close, bool lapColors)
    {
        var f = v.Frame;
        var pal = p.P;
        float d = p.Density;
        int car = r.CarIdx;
        bool dim = f.CarOnPitRoad[car] && !r.IsPlayer;
        var cls = p.ClassColor(f.Session, FieldOrder.ClassOf(f, car));
        if (r.IsPlayer) p.YouRow(box);
        else p.Fill(box, HudPalette.Alpha(pal.Heading, 9));
        float edge = MathF.Round(4 * d);
        p.Fill(new RectangleF(box.X, box.Y, edge, box.Height), dim ? HudPalette.Alpha(cls, 150) : cls);
        var big = p.Fitting("P00", 999, box.Height * 0.8f, p.Huge, p.Big, p.Bold);
        var nameFont = p.Fitting("Ag", 999, box.Height * 0.42f, p.Big, p.Bold, p.SmallBold);
        Color A(Color c) => dim ? HudPalette.Alpha(c, 150) : c;
        Color? tint = lapColors && r.LapDiff != 0 && !r.IsPlayer ? RowLooks.LapColor(p, v, r.LapDiff > 0) : null;
        var ink = r.IsPlayer ? pal.PlayerText : tint ?? pal.Heading;
        float x = box.X + edge + 10 * d, right = box.Right - 10 * d;
        int pos = v.Race.StandingOf(car)?.ClassPosition ?? f.CarClassPosition[car];
        string posText = RaceFormat.Pos(pos);
        float pw = Math.Max(p.Measure("P00", big), p.Measure(posText, big));
        p.Text(posText, big, A(r.IsPlayer ? pal.PlayerText : cls), new RectangleF(x, box.Y, pw + 2, box.Height), HAlign.Left, VAlign.Center, false);
        x += pw + 12 * d;
        string gapText = r.IsPlayer ? "" : r.Gap is { } g ? RaceFormat.Abs(g, Math.Max(1, v.Options.Int("decimals"))) : RaceFormat.Missing;
        if (r.IsPlayer && f.CarLastLap[car] > 0) gapText = RaceFormat.LapTime(f.CarLastLap[car]);
        var gapFont = r.IsPlayer ? nameFont : big;
        float gw = p.Measure(gapText, gapFont);
        bool battle = !r.IsPlayer && r.LapDiff == 0 && FieldOrder.ClassOf(f, car) == FieldOrder.ClassOf(f, f.PlayerCarIdx) && r.Gap is { } bg && Math.Abs(bg) <= close;
        if (gw > 0) p.Text(gapText, gapFont, A(r.IsPlayer ? pal.PlayerText : battle ? pal.WarnText : r.Gap is { } fg ? RowLooks.GapInk(p, v, fg, pal.Heading) : pal.Heading), new RectangleF(right - gw - 2, box.Y, gw + 2, box.Height), HAlign.Right, VAlign.Center, false);
        float nameRight = right - gw - 12 * d;
        if (nameRight - x < 30 * d) return;
        var dr = f.Session.ByCar.GetValueOrDefault(car);
        string name = r.IsPlayer ? "You" : dr is null ? PooledText.Number("Car ", car) : RaceFormat.Name(dr.Name.Length > 0 ? dr.Name : dr.TeamName, v.Options.Choice("nameFormat"), v.Options.Bool("noDigits"));
        string? note = r.IsPlayer ? (f.CarLastLap[car] > 0 ? "Last lap" : null)
            : r.LapDiff != 0 ? HudTable.LapsText(p, r.LapDiff) : f.CarOnPitRoad[car] ? "In the pits" : dr is { CarNumber.Length: > 0 } ? PooledText.Concat("#", dr.CarNumber) : null;
        float nh = p.LineHeight(nameFont), sh = p.LineHeight(p.Small);
        bool two = note is not null && box.Height >= nh + sh + 4 * d;
        float top = two ? box.Y + (box.Height - nh - sh) / 2 : box.Y;
        p.Text(name, nameFont, A(ink), new RectangleF(x, top, nameRight - x, two ? nh : box.Height), HAlign.Left, VAlign.Center);
        if (two) p.Text(note!, p.Small, A(r.IsPlayer ? HudPalette.Alpha(pal.PlayerText, 200) : pal.Muted), new RectangleF(x, top + nh, nameRight - x, sh), HAlign.Left, VAlign.Center);
    }

    private readonly float[] _labelAt = new float[TelemetryFrame.MaxCars];
    private readonly float[] _dotAt = new float[TelemetryFrame.MaxCars];
    private readonly double[] _gapsSeen = new double[TelemetryFrame.MaxCars];

    private void DrawScaled(HudPainter p, HudView v, RectangleF area, float around)
    {
        var f = v.Frame;
        var o = v.Options;
        var pal = p.P;
        float d = p.Density;
        float rowH = p.LineHeight(p.Body) * 1.3f * d, lh = rowH - p.RowGap;
        int fit = Math.Max(1, (int)(area.Height / rowH));
        int ahead = o.Int("ahead"), behind = o.Int("behind");
        while (ahead + behind + 1 > fit && (ahead > 0 || behind > 0))
        {
            if (ahead >= behind && ahead > 0) ahead--;
            else behind--;
        }
        string unit = Units.S;
        float scaleW = p.Measure(PooledText.Concat("00 ", unit), p.Tiny) + 4 * d;
        p.Need(Math.Max(260, scaleW + 38 * d + p.Measure("P00  Driver Lastname  00.0", p.Body)) + around, around + (o.Int("ahead") + o.Int("behind") + 1) * rowH);
        var rows = FieldOrder.Relative(f, ahead, behind, o.Choice("hidePits") == "true", ShownCars(v), v.Race.Profile);
        int n = Math.Min(rows.Count, _labelAt.Length);
        int seen = 0;
        for (int i = 0; i < n; i++) if (!rows[i].IsPlayer && rows[i].Gap is { } g) _gapsSeen[seen++] = g;
        double range = Math.Max(0.5, _scaleGlide.To(0, TimeScale.Range(_gapsSeen.AsSpan(0, seen)), p.ReducedMotion));
        float axis = area.X + scaleW + 6 * d;
        float top = area.Y + lh / 2, bottom = area.Bottom - lh / 2;
        float centre = (top + bottom) / 2, half = (bottom - top) / 2;
        double close = o.Number("close");
        int me = f.PlayerCarIdx, myClass = FieldOrder.ClassOf(f, me);
        if (close > 0)
        {
            float y0 = TimeScale.At(Math.Min(close, range), range, centre, half), y1 = TimeScale.At(-Math.Min(close, range), range, centre, half);
            p.Fill(RectangleF.FromLTRB(axis - 3 * d, y0, axis + 3 * d, y1), HudPalette.Alpha(pal.Warn, 40));
        }
        p.Line(axis, area.Y, axis, area.Bottom, HudPalette.Alpha(pal.LineStrong, 150), Math.Max(1, d));
        double step = TimeScale.Step(range);
        string tickUnit = PooledText.Concat(" ", unit);
        for (double t = step; t <= range + 1e-6; t += step)
        {
            string label = PooledText.Number("", (long)Math.Round(t), tickUnit);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float y = TimeScale.At(sign * t, range, centre, half);
                p.Line(axis - 3 * d, y, axis, y, HudPalette.Alpha(pal.LineStrong, 150), 1);
                p.Text(label, p.Tiny, pal.Faint, new RectangleF(area.X, y - p.LineHeight(p.Tiny) / 2, scaleW, p.LineHeight(p.Tiny)), HAlign.Right, VAlign.Center, false);
            }
        }
        p.Line(axis - 5 * d, centre, axis, centre, pal.Accent, Math.Max(1, d));
        float last = centre;
        for (int i = 0; i < n; i++)
        {
            var r = rows[i];
            float y = r.IsPlayer ? centre : r.Gap is { } g ? TimeScale.At(g, range, centre, half) : last;
            _dotAt[i] = y;
            _labelAt[i] = y;
            last = y;
        }
        TimeScale.Spread(_labelAt.AsSpan(0, n), rowH, top, bottom);
        for (int i = 0; i < n; i++) _labelAt[i] = _glideY.To(rows[i].CarIdx, _labelAt[i], p.ReducedMotion);
        float labelX = axis + 30 * d;
        bool lapColors = o.Bool("lapColors") && f.SessionKind == SessionKind.Race;
        int decimals = o.Int("decimals");
        string nameFormat = o.Choice("nameFormat");
        bool noDigits = o.Bool("noDigits");
        var bold = p.BoldOf(p.Body);
        float posW = p.Measure("P00", bold);
        for (int i = 0; i < n; i++)
        {
            var r = rows[i];
            int car = r.CarIdx;
            bool dim = f.CarOnPitRoad[car] && !r.IsPlayer;
            var cls = p.ClassColor(f.Session, FieldOrder.ClassOf(f, car));
            var box = new RectangleF(labelX, _labelAt[i] - lh / 2, area.Right - labelX, lh);
            p.Line(axis + 4 * d, _dotAt[i], labelX - 2 * d, _labelAt[i], HudPalette.Alpha(pal.LineStrong, dim ? 90 : 170), 1);
            float dot = MathF.Round(3.5f * d);
            if (r.IsPlayer)
            {
                p.Dot(axis, _dotAt[i], dot + 1.5f * d, pal.Accent);
                p.YouRow(box);
            }
            else
            {
                p.Dot(axis, _dotAt[i], dot, dim ? HudPalette.Alpha(cls, 150) : cls);
                if (i % 2 == 1) p.Fill(box, HudPalette.Alpha(pal.Heading, 7));
            }
            p.Fill(new RectangleF(box.X, box.Y, HudTable.ClassEdge + 1, box.Height), dim ? HudPalette.Alpha(cls, 150) : cls);
            Color? tint = lapColors && r.LapDiff != 0 && !r.IsPlayer ? RowLooks.LapColor(p, v, r.LapDiff > 0) : null;
            Color A(Color c) => dim ? HudPalette.Alpha(c, 150) : c;
            var ink = r.IsPlayer ? pal.PlayerText : tint ?? pal.Text;
            float x = box.X + HudTable.ClassEdge + 7 * d;
            int pos = v.Race.StandingOf(car)?.ClassPosition ?? f.CarClassPosition[car];
            p.Text(pos > 0 ? PooledText.Number("P", pos) : RaceFormat.Missing, bold, A(r.IsPlayer ? pal.PlayerText : pal.Heading), new RectangleF(x, box.Y, posW + 2, box.Height), HAlign.Left, VAlign.Center, false);
            x += posW + 8 * d;
            string gapText = r.IsPlayer ? "" : r.Gap is { } g ? RaceFormat.Abs(g, decimals) : RaceFormat.Missing;
            float gw = gapText.Length > 0 ? p.Measure(gapText, bold) : 0;
            bool battle = !r.IsPlayer && r.LapDiff == 0 && FieldOrder.ClassOf(f, car) == myClass && r.Gap is { } bg && Math.Abs(bg) <= close;
            if (gw > 0) p.Text(gapText, bold, A(battle ? pal.WarnText : tint ?? (r.Gap is { } fg ? RowLooks.GapInk(p, v, fg, pal.Heading) : pal.Heading)), new RectangleF(box.Right - gw - 6 * d, box.Y, gw + 2, box.Height), HAlign.Right, VAlign.Center, false);
            var dr = f.Session.ByCar.GetValueOrDefault(car);
            string name = r.IsPlayer ? "You" : dr is null ? PooledText.Number("Car ", car) : RaceFormat.Name(dr.Name.Length > 0 ? dr.Name : dr.TeamName, nameFormat, noDigits);
            float nameR = box.Right - gw - 14 * d;
            if (nameR - x > 16 * d) p.Text(name, r.IsPlayer ? bold : p.Body, A(ink), new RectangleF(x, box.Y, nameR - x, box.Height), HAlign.Left, VAlign.Center);
            if (r.IsPlayer) p.Region("myrow", box);
            _hits.Add((car, box));
        }
        if (rows.Count == 1 && ahead + behind > 0)
            p.Text("No other cars near you", p.Small, pal.Faint, new RectangleF(labelX, centre + lh / 2, area.Right - labelX, rowH), HAlign.Center);
    }

    private static void Fight(HudPainter p, RectangleF row)
    {
        float w = MathF.Max(2, MathF.Round(3 * p.Density)), inset = MathF.Round(4 * p.Density);
        var edge = new RectangleF(row.Right - w, row.Y + inset, w, Math.Max(2, row.Height - inset * 2));
        p.Glow(edge, p.P.Warn, w / 2);
        p.Fill(edge, p.P.Warn, w / 2);
    }

    private static string TitleRight(HudView v)
    {
        var f = v.Frame;
        int me = f.PlayerCarIdx;
        var t = new PooledBuilder(stackalloc char[PooledText.Room]);
        bool any = false;
        if ((uint)me < TelemetryFrame.MaxCars && v.Race.StandingOf(me) is { ClassPosition: > 0 } s)
        {
            t.Add('P');
            t.Add(s.ClassPosition);
            if (f.Session.NumCarClasses > 1 && f.Session.Player?.ClassLabel is { Length: > 0 } cls)
            {
                t.Add(" in ");
                t.Add(cls);
            }
            any = true;
        }
        if (f.Lap is > 0 and var lap)
        {
            if (any) t.Add(" · ");
            t.Add("Lap ");
            t.Add(lap);
            any = true;
        }
        if (Strips.Remaining(v) is { Length: > 0 } left)
        {
            if (any) t.Add(" · ");
            t.Add(left);
        }
        return t.Done();
    }

    private static Cell GapCell(HudPainter p, HudView v, List<RelativeRow> rows, int car)
    {
        var f = v.Frame;
        if (car == f.PlayerCarIdx) return Cell.Blank(p.P);
        RelativeRow? row = null;
        foreach (var r in rows) if (r.CarIdx == car) { row = r; break; }
        if (row?.Gap is not { } gap) return new Cell(RaceFormat.Missing, p.P.Faint);
        return new Cell(RaceFormat.Abs(gap, v.Options.Int("decimals")), RowLooks.GapInk(p, v, gap, p.P.Heading), true);
    }

    public static string Remaining(HudView v) => Strips.Remaining(v);

    public override bool Click(PointF at, HudView v)
    {
        at = new PointF(at.X - _inset.X, at.Y - _inset.Y);
        foreach (var (car, row) in _hits)
            if (row.Contains(at))
            {
                v.Race.SelectedCar = v.Race.SelectedCar == car || car == v.Frame.PlayerCarIdx ? -1 : car;
                return true;
            }
        return false;
    }
}

internal sealed class StandingsWidget : HudWidget
{
    private readonly RowEffects _fx = new();

    public override bool Animating => _fx.Busy || _gapGlide.Busy || _rangeGlide.Busy;

    private readonly Glide _gapGlide = new(TelemetryFrame.MaxCars, 8), _rangeGlide = new(64, 4);

    private readonly List<(int Car, RectangleF Row)> _hits = new();
    private readonly ClassRuns _runs = new();
    private readonly List<Column> _cols = new();
    private readonly List<StandingRow> _shown = new();
    private readonly List<List<StandingRow>> _single = new(), _blocks = new(), _grouped = new(), _freeBlocks = new();
    private readonly List<int> _blockClasses = new(), _blockOrder = new(), _blockCars = new();
    private readonly List<(double Order, int Min, int Tier)> _blockKeys = new();
    private readonly List<List<StandingRow>> _fitted = new();
    private static readonly List<StandingRow> NoRows = new();
    private bool[] _stays = new bool[8];
    private Comparison<int>? _byBlockKey;

    internal List<List<StandingRow>> Blocks(TelemetryFrame f, List<StandingRow> standings, bool fastestFirst, TierModes tiers)
    {
        foreach (var used in _grouped) { used.Clear(); _freeBlocks.Add(used); }
        _grouped.Clear();
        _blocks.Clear();
        _blockClasses.Clear();
        foreach (var s in standings)
        {
            int cls = FieldOrder.ClassOf(f, s.CarIdx) * 4 + (tiers.Any ? ProAm.Rank(ProAm.TierOf(f.Session, s.CarIdx, tiers)) : 0);
            int at = _blockClasses.IndexOf(cls);
            if (at < 0)
            {
                at = _blockClasses.Count;
                _blockClasses.Add(cls);
                List<StandingRow> rows;
                if (_freeBlocks.Count > 0) { rows = _freeBlocks[^1]; _freeBlocks.RemoveAt(_freeBlocks.Count - 1); }
                else rows = new List<StandingRow>();
                _grouped.Add(rows);
            }
            _grouped[at].Add(s);
        }
        _blockKeys.Clear();
        _blockOrder.Clear();
        for (int i = 0; i < _grouped.Count; i++)
        {
            double order = fastestFirst ? FieldOrder.FastestClassLapTime(f.Session, _blockClasses[i] >> 2) : 0;
            int min = int.MaxValue;
            for (int j = 0; j < _grouped.Count; j++)
                if (_blockClasses[j] >> 2 == _blockClasses[i] >> 2)
                    foreach (var s in _grouped[j]) min = Math.Min(min, s.Position > 0 ? s.Position : 999);
            _blockKeys.Add((order, min, _blockClasses[i] & 3));
            _blockOrder.Add(i);
        }
        _byBlockKey ??= (a, b) =>
        {
            int c = _blockKeys[a].Order.CompareTo(_blockKeys[b].Order);
            if (c != 0) return c;
            c = _blockKeys[a].Min.CompareTo(_blockKeys[b].Min);
            if (c != 0) return c;
            c = _blockKeys[a].Tier.CompareTo(_blockKeys[b].Tier);
            return c != 0 ? c : a.CompareTo(b);
        };
        _blockOrder.Sort(_byBlockKey);
        foreach (int i in _blockOrder) _blocks.Add(_grouped[i]);
        return _blocks;
    }

    public const string Table = "table", Tower = "tower", GapLine = "gapline";

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Table,
            new HudChoice(Table, "Table"),
            new HudChoice(Tower, "TV tower", "A tall position tower with a class color edge, short names and the gap, the broadcast look"),
            new HudChoice(GapLine, "Gap timeline", "The field drawn on a line by gap to the leader, one line per class")),
        HudOption.Columns("columns", "Columns", "cpos,num,name,pit,last,int,gap",
            FieldColumns.Pos, FieldColumns.ClassPos, FieldColumns.Change, FieldColumns.Number, FieldColumns.Logo, FieldColumns.Name, FieldColumns.Team,
            FieldColumns.Badge, FieldColumns.IRatingChange, FieldColumns.IRatingYou, new HudChoice("gap", "Gap"), new HudChoice("int", "Interval (car ahead)"),
            new HudChoice("gapme", "Gap to you"), FieldColumns.LapsDone, FieldColumns.Last, FieldColumns.Best, FieldColumns.AvgLap, FieldColumns.PaceDelta,
            FieldColumns.Pit, FieldColumns.Pitted, FieldColumns.OutLap, FieldColumns.Stint, FieldColumns.Tire, FieldColumns.Incidents, FieldDataColumns.Stops, FieldDataColumns.Pace),
        FieldColumns.LastLaps,
        HudOption.Bool("group", "Group by class", true, "Multiclass: one block per class, positions within the class."),
        HudOption.Choice("classOrder", "Class order", "fastest", new HudChoice("position", "By their leader's position"), new HudChoice("fastest", "Fastest class first")),
        HudOption.Set("classInfo", "Class headings", "cars,fastest", null,
            new HudChoice("cars", "Cars in the class"), new HudChoice("sof", "Strength of field"), new HudChoice("laps", "Laps the leader will do", "Timed races: from the class leader's recent pace"),
            new HudChoice("fastest", "Fastest lap in the class")),
        HudOption.Choice("divider", "Break in the list", "accent", new HudChoice("line", "A line"), new HudChoice("accent", "An accent line"), new HudChoice("none", "Nothing"))
            with { Help = "Between the leaders and the cars around you, where cars are left out" },
        HudOption.Bool("title", "Title row", true, "Session name and time or laps left"),
        HudOption.Bool("progress", "Session progress bar", true, "Under the title row"),
        HudOption.Choice("gapTo", "Gap to", "leader", new HudChoice("leader", "Leader (class leader when grouped)"), new HudChoice("interval", "Car ahead"), new HudChoice("player", "You")),
        HudOption.Bool("gapClick", "Click the gap heading to swap", false, "Swaps the gap column between the leader and the car ahead until you click again"),
        HudOption.Bool("brackets", "Battle brackets", false, "Races: a bracket beside cars of the same class running close together"),
        HudOption.Number("bracketGap", "Bracket gap", 1.0, 0.2, 3, 0.1, Units.S, "Cars within this gap of the car ahead share a bracket"),
        HudOption.Bool("cycle", "Cycle through classes", false, "Multiclass: one class at a time, the next every few seconds"),
        HudOption.Int("cycleSeconds", "Seconds per class", 8, 3, 30, Units.S),
        Editors.HudClassFilter.Scope,
        Editors.HudClassFilter.List,
        HudOption.Int("top", "Leaders", 5, 1, 20, help: "This many from the top of your class, then the cars around you."),
        HudOption.Int("around", "Cars around you", 6, 0, 30, help: "Your class: the cars just ahead of and behind you, under the leaders. The widget grows to fit them."),
        HudOption.Int("otherTop", "Leaders per other class", 3, 1, 20, help: "Multiclass: shown from the top of every other class."),
        HudOption.Int("otherRows", "Cars per other class", 0, 0, 30, help: "Multiclass: at most this many cars of each class but yours (0 = no limit)."),
        FieldColumns.MarksOption, FieldColumns.FlagMarksOption,
        HudOption.Bool("retired", "Show cars that left", true, "Cars no longer in the session stay in the list, dimmed."),
        HudOption.Bool("showHeader", "Column headings", true),
        HudOption.Columns("header", "Header", "", Strips.Header),
        HudOption.Columns("footer", "Footer", "classFastest,best,last", Strips.Footer),
        HudOption.Bool("highlightMe", "Highlight my row", true, "Your row tinted in the accent color, your position in a block"),
        HudOption.Bool("stripes", "Row shading", true),
        RowLooks.LapColors,
        RowLooks.LapPattern,
    }.Concat(FieldColumns.Shared).Concat(RowLooks.Shared).Concat(TableLooks.Shared).Concat(FieldDataColumns.Options).Concat(ClosingFast.Options).Concat(PinnedRows.Options).Append(TableLooks.ClassHeadLook).Select(o => o.Key == "decimals" ? o with { Default = "2" } : o).ToArray();

    private static readonly string[] PlusTemplates = { "+00", "+00.0", "+00.00", "+00.000" };
    private static readonly string[] GapTemplates = { "+000", "+000.0", "+000.00", "+000.000" };

    public override void Draw(HudPainter p, HudView v)
    {
        p.Inset(0, 0, HudTable.FastestRoom(p, v, 1.38f * TableLooks.RowScale(v)), 0);
        try { DrawStandings(p, v); }
        finally { p.EndInset(); }
    }

    private void DrawStandings(HudPainter p, HudView v)
    {
        if (DrawWaiting(p, v, "Standings")) return;
        var f = v.Frame;
        var o = v.Options;
        _hits.Clear();
        _drawn.Clear();
        _gapHead = RectangleF.Empty;
        int cycleClass = CycleClass(v);
        float pad = 6 * p.Density, sep = p.PieceGap, pill = p.PillHeight;
        float minRows = p.LineHeight(p.Body) * 1.38f * p.Density * 4;
        var box = p.Bounds;
        var modes = FieldColumns.Modes(v);
        bool tiers = FieldColumns.TiersOn(v, modes);
        bool split = o.Bool("group") && (f.Session.NumCarClasses > 1 || tiers);
        var headerItems = o.Columns("header");
        var footerItems = o.Columns("footer");
        bool titleShown = o.Bool("title") && p.TitleRowShown;
        float belowTitle = box.Height - (titleShown ? pill + sep : 0);
        bool headerShown = headerItems.Count > 0 && belowTitle - pill - sep - pad * 2 > minRows;
        float belowHeader = belowTitle - (headerShown ? pill + sep : 0);
        bool footShown = footerItems.Count > 0 && belowHeader - pill - sep - pad * 2 > minRows;
        var whole = box;
        Span<RectangleF> parts = stackalloc RectangleF[4];
        p.Arrange(v, "standings.blocks", box, false, sep, BlockParts,
            stackalloc float[] { titleShown ? pill : -1, headerShown ? pill : -1, 0, footShown ? pill : -1 }, parts);
        var (tr, headRow, footRow) = (parts[0], parts[1], parts[3]);
        p.TitledPanel(whole, titleShown ? tr : RectangleF.Empty);
        box = parts[2];
        if (titleShown)
        {
            p.TitleText(tr, cycleClass != int.MinValue ? ClassName(f, cycleClass) : "Standings", f.SessionKind == SessionKind.Race ? RelativeWidget.Remaining(v) : PooledText.Concat(v.Race.SessionLabel, " · ", RelativeWidget.Remaining(v)));
            HudTable.BlockSeam(p, whole, tr);
            p.Region("title", tr);
            if (o.Bool("progress") && Progress(f) is { } done)
                p.Bar(new RectangleF(tr.X + 1, tr.Bottom - 3 * p.Density, tr.Width - 2, 3 * p.Density), done, p.P.Accent, HudPalette.Alpha(p.P.LineStrong, 70));
        }
        if (headerShown)
        {
            Strips.HeaderLine(p, v, headerItems, headRow);
            HudTable.BlockSeam(p, whole, headRow);
        }
        if (footShown)
        {
            Strips.FooterLine(p, v, footerItems, footRow);
            HudTable.BlockSeam(p, whole, footRow);
        }
        var area = split ? new RectangleF(box.X + pad, box.Y, box.Width - pad * 2, box.Height) : box.Inflated(-pad, -pad);
        bool race = f.SessionKind == SessionKind.Race;
        bool multi = f.Session.NumCarClasses > 1;
        bool group = o.Bool("group") && (multi || tiers);
        string gapTo = o.Choice("gapTo");
        if (o.Bool("gapClick") && _swapGap) gapTo = gapTo == "interval" ? "leader" : "interval";
        int me = f.PlayerCarIdx;
        bool retired = o.Bool("retired");
        var standings = _shown;
        standings.Clear();
        var all = v.Race.Standings;
        for (int i = 0; i < all.Count; i++)
        {
            var s = all[i];
            if (v.ClassShown(s.CarIdx) && (retired || f.CarActive(s.CarIdx)) && (cycleClass == int.MinValue || FieldOrder.ClassOf(f, s.CarIdx) == cycleClass)) standings.Add(s);
        }
        var None = Cell.Empty(p.P);

        Cell Gap(int car)
        {
            var s = v.Race.StandingOf(car);
            if (s is not { } st) return None;
            int decimals = o.Int("decimals");
            double? g;
            int laps;
            if (gapTo == "player")
            {
                if (car == me || v.Race.StandingOf(me) is null) return None;
                bool aheadOfMe = IndexOf(v, car) < IndexOf(v, me);
                var (gg, l) = aheadOfMe ? FieldOrder.Behind(f, me, car, race) : FieldOrder.Behind(f, car, me, race);
                g = gg is { } x ? (aheadOfMe ? -x : x) : null;
                if (l > 0) return new Cell(HudTable.LapsText(p, aheadOfMe ? -l : l), p.P.Slate);
                laps = 0;
            }
            else if (gapTo == "interval") { g = group ? st.ClassInterval : st.Interval; laps = 0; }
            else { g = group ? st.GapToClassLeader : st.GapToLeader; laps = group ? st.ClassLapsDown : st.LapsDown; }
            bool leader = gapTo == "leader" && (group ? st.ClassPosition == 1 : st.Position == 1);
            if (group && tiers && gapTo == "leader")
            {
                int tierPos = FieldColumns.TierPosition(v, car, modes);
                leader = tierPos == 1;
                if (!leader && TierLeader(v, car, modes) is { } top)
                {
                    g = g is { } mine && top.GapToClassLeader is { } theirs ? mine - theirs : null;
                    laps = Math.Max(0, st.ClassLapsDown - top.ClassLapsDown);
                }
            }
            if (leader) return new Cell(race ? "Leader" : RaceFormat.LapTime(f.CarBestLap[car] > 0 ? f.CarBestLap[car] : null), p.P.Muted);
            if (laps > 0 && gapTo != "interval") return new Cell(HudTable.LapsText(p, laps), p.P.Slate);
            if (g is null) return new Cell(RaceFormat.Missing, p.P.Faint);
            return new Cell(gapTo == "player" ? RaceFormat.Gap(g, Math.Max(1, decimals)) : RaceFormat.Plus(g, decimals), gapTo == "leader" ? p.P.Heading : RowLooks.GapInk(p, v, g.Value, p.P.Heading), true);
        }

        string look = o.Choice("style");
        _fx.Begin(p, v, multi, look is Table or Tower);
        TableLooks.Begin(p, v);
        if (look is Tower or GapLine)
        {
            var inner = box.Inflated(-pad, -pad);
            p.Region("rows", inner);
            float below = pad + (footShown ? pill + sep : 0);
            if (look == Tower)
            {
                List<List<StandingRow>> towerBlocks;
                if (group) towerBlocks = Blocks(f, standings, o.Choice("classOrder") == "fastest", tiers ? modes : default);
                else
                {
                    _single.Clear();
                    _single.Add(standings);
                    towerBlocks = _single;
                }
                DrawTower(p, v, inner, towerBlocks, Gap, below, tiers ? modes : default);
            }
            else DrawGapLine(p, v, inner, standings, below);
            return;
        }
        bool brackets = o.Bool("brackets") && race;
        if (brackets) area = new RectangleF(area.X, area.Y, area.Width - MathF.Round(7 * p.Density), area.Height);

        var cols = _cols;
        cols.Clear();
        foreach (var id in o.Columns("columns"))
        {
            Column? c = id switch
            {
                "int" => new Column(id, "INT", PlusTemplates[Math.Clamp(o.Int("decimals"), 0, PlusTemplates.Length - 1)], HAlign.Right, car => v.Race.StandingOf(car) is { } s && (group ? s.ClassInterval : s.Interval) is { } i
                    ? new Cell(RaceFormat.Plus(i, o.Int("decimals")), RowLooks.GapInk(p, v, i, p.P.Muted)) : None),
                "gapme" => new Column(id, "YOU", "+00.0", HAlign.Right, car => car == me || (uint)me >= TelemetryFrame.MaxCars ? None
                    : FieldOrder.GapSeconds(f, me, car, v.Race.Profile) is { } g2 ? new Cell(RaceFormat.Gap(-g2), RowLooks.GapInk(p, v, g2, p.P.Muted)) : new Cell(RaceFormat.Missing, p.P.Faint)),
                _ => FieldColumns.Make(id, p, v, Gap, gapTo == "interval" ? "INT" : gapTo == "player" ? "TO YOU" : "GAP S"),
            };
            if (c is null) continue;
            if (id == "gap" && gapTo != "player") c = c with { Template = GapTemplates[Math.Clamp(o.Int("decimals"), 0, GapTemplates.Length - 1)] };
            if (id == "name")
            {
                bool pitShown = o.Columns("columns").Contains("pit");
                c = c with
                {
                    PitTag = _fx.PitTags && !pitShown ? car => f.CarOnPitRoad[car] ? "PIT" : null : null,
                    PitTagShown = _fx.PitShown,
                    Moved = _fx.Moved,
                };
            }
            cols.Add(c);
        }
        FieldColumns.InlineBadge(cols, p, v);
        TableLooks.Apply(cols, p, v);
        var font = p.Body;
        var fitFont = RowLooks.OwnFont(v) ? RowLooks.MyFont(p, v, font) : font;
        float natural = FieldColumns.AddOlderLaps(cols, p, v, fitFont, area.Width);
        var fitted = HudTable.Fit(p, cols, area.Width, fitFont);
        var style = RowStyle.Of(v);
        float rowH = p.LineHeight(font) * 1.38f * TableLooks.RowScale(v) * p.Density;
        float y = area.Y;
        float headH = o.Bool("showHeader") ? p.LineHeight(p.Tiny) + 4 : 0;
        p.Region("rows", area);
        if (headH > 0 && !group)
        {
            HudTable.Header(p, fitted, new RectangleF(area.X, y, area.Width, headH));
            _gapHead = HudTable.ColumnBox(fitted, new RectangleF(area.X, y, area.Width, headH), "gap");
            p.Region("headings", new RectangleF(area.X, y, area.Width, headH));
            y += headH;
        }
        float blockGap = p.PieceGap, blockPad = 5 * p.Density;
        bool fastestFirst = o.Choice("classOrder") == "fastest";
        List<List<StandingRow>> blocks;
        if (group) blocks = Blocks(f, standings, fastestFirst, tiers ? modes : default);
        else
        {
            _single.Clear();
            _single.Add(standings);
            blocks = _single;
        }
        float classHead = group ? p.LineHeight(p.SmallBold) + 9 * p.Density : 0;
        float underHead = group ? blockPad : 0;
        int otherRows = o.Int("otherRows");
        var pickFrom = group && otherRows > 0
            ? blocks.Select(b => b.Any(s => s.CarIdx == me) ? b : b.Take(otherRows).ToList()).ToList()
            : blocks;
        int top = o.Int("top"), otherTop = o.Int("otherTop"), around = o.Int("around");
        int fit = top + around + 1;
        int mineAt = -1, filled = 0;
        for (int b = 0; b < pickFrom.Count; b++)
        {
            var block = pickFrom[b];
            bool mine = false;
            foreach (var s in block) if (s.CarIdx == me) { mine = true; break; }
            if (block.Count > 0) filled++;
            if (mine) mineAt = b;
            else if (group) fit += Math.Min(otherTop, block.Count);
        }
        bool mineFound = mineAt >= 0;
        if (!mineFound && group && pickFrom.Count > 0) fit -= Math.Min(otherTop, pickFrom[0].Count);
        float dividers = o.Choice("divider") != "none" ? BreakRoom(p) : 0;
        float classRoom = classHead + underHead + blockPad * 2, rowsRoom = area.Height - headH - dividers;
        int roomRows = (int)((rowsRoom - (group ? filled * classRoom : 0)) / rowH);
        if (group && filled > 1)
        {
            int floor = Math.Min(otherTop, MinPerClass);
            float least = area.Y - whole.Y + whole.Bottom - area.Bottom + headH + dividers;
            for (int b = 0; b < pickFrom.Count; b++)
                if (pickFrom[b].Count > 0) least += classRoom + rowH * Math.Min(b == mineAt ? MinPerClass : floor, pickFrom[b].Count);
            p.NeedAtLeast(least);
        }
        if (group && mineFound && filled > 1)
        {
            _blockCars.Clear();
            foreach (var block in pickFrom) _blockCars.Add(block.Count);
            if (_stays.Length < pickFrom.Count) _stays = new bool[pickFrom.Count];
            otherTop = FitClasses(_blockCars, mineAt, rowsRoom, rowH, classRoom, p.FillHeight ? top + 2 : 2, otherTop, _stays);
            fit = top + around + 1;
            filled = 0;
            _fitted.Clear();
            for (int b = 0; b < pickFrom.Count; b++)
            {
                _fitted.Add(_stays[b] ? pickFrom[b] : NoRows);
                if (!_stays[b]) continue;
                filled++;
                if (b != mineAt) fit += Math.Min(otherTop, pickFrom[b].Count);
            }
            pickFrom = _fitted;
            roomRows = (int)((rowsRoom - filled * classRoom) / rowH);
        }
        if ((p.FillHeight || roomRows < fit) && roomRows > 0 && roomRows != fit)
        {
            around = Math.Max(0, around + roomRows - fit);
            fit = roomRows;
        }
        var shown = Pick(pickFrom, Math.Max(1, fit), top, otherTop, me, around);
        if (PinnedRows.Any(v))
            shown = PinnedRows.Standings(v, shown, blocks, pickFrom, less => Pick(pickFrom, Math.Max(1, fit - less), top, otherTop, me, Math.Max(0, around - less)),
                o.Choice("divider") != "none" ? BreakRoom(p) / rowH : 0);
        bool highlight = o.Bool("highlightMe"), stripes = o.Bool("stripes");
        bool multiclass = f.Session.NumCarClasses > 1;
        bool classRows = multiclass && o.Bool("classRows"), classBorder = multiclass && o.Bool("classBorder");
        var myPalette = _fx.MyPalette(p);
        var myFont = RowLooks.MyFont(p, v, font);
        int listedCount = 0;
        foreach (var block in shown) listedCount += block.Count;
        Span<int> listed = stackalloc int[Math.Min(listedCount, TelemetryFrame.MaxCars * 2)];
        listedCount = 0;
        foreach (var block in shown)
            foreach (var (row, _) in block)
                if (listedCount < listed.Length) listed[listedCount++] = row.CarIdx;
        int closing = ClosingFast.Car(p, v, listed);
        int drawn = 0;
        bool firstBlock = true;
        for (int b = 0; b < blocks.Count; b++)
        {
            if (shown[b].Count == 0) continue;
            if (group && y + blockPad * 2 + classHead + underHead + rowH > area.Bottom + 1) break;
            if (group)
            {
                var first = blocks[b][0];
                var d = f.Session.ByCar.GetValueOrDefault(first.CarIdx);
                var cc = p.ClassColor(f.Session, d?.ClassId ?? 0);
                float rowsH = (firstBlock ? headH : 0);
                int lastI = -1;
                foreach (var (_, idx) in shown[b])
                {
                    if (lastI >= 0 && idx > lastI + 1 && o.Choice("divider") != "none") rowsH += BreakRoom(p);
                    rowsH += rowH;
                    lastI = idx;
                }
                rowsH = Math.Min(rowsH, area.Bottom - y - classHead - underHead - blockPad * 2);
                var panel = new RectangleF(box.X, y, box.Width, classHead + underHead + rowsH + blockPad * 2);
                if (!firstBlock) p.Seam(whole, y);
                if (classBorder) HudTable.ClassOutline(p, panel, cc, p.Look.Corner);
                y += blockPad;
                if (firstBlock && headH > 0)
                {
                    HudTable.Header(p, fitted, new RectangleF(area.X, y, area.Width, headH));
                    _gapHead = HudTable.ColumnBox(fitted, new RectangleF(area.X, y, area.Width, headH), "gap");
                    p.Region("headings", new RectangleF(area.X, y, area.Width, headH));
                    y += headH;
                }
                var hr = new RectangleF(area.X, y + 2, area.Width, classHead - 4);
                p.Region("classhead", hr);
                string className = d?.ClassLabel is { Length: > 0 } cn ? cn : "Class";
                var tier = tiers ? ProAm.TierOf(f.Session, first.CarIdx, modes) : LeagueTier.None;
                string tierName = ProAm.Tier(tier);
                string name = p.LabelText(tier == LeagueTier.None ? className : multi ? PooledText.Concat(className, " ", tierName) : tierName);
                ClassHead(p, v, hr, blocks[b], name, multi ? cc : HudTable.MedalColor(tier) ?? p.P.Heading, HudTable.MedalColor(tier) ?? cc);
                y += classHead + underHead;
                firstBlock = false;
            }
            int last = -1;
            for (int i = 0; i < shown[b].Count; i++)
            {
                var (row, index) = shown[b][i];
                bool classBreak = classBorder && !group && i > 0 && FieldOrder.ClassOf(f, shown[b][i - 1].Row.CarIdx) != FieldOrder.ClassOf(f, row.CarIdx);
                if (last >= 0 && index > last + 1 && !classBreak && o.Choice("divider") is var divider && divider != "none")
                {
                    float room = BreakRoom(p);
                    if (y + room + rowH > area.Bottom + 1) break;
                    var color = divider == "accent" ? p.P.Accent : p.P.LineStrong;
                    float h = divider == "accent" ? 2 * p.Density : Math.Max(1, p.Density);
                    float inset = divider == "accent" ? 0 : 12 * p.Density;
                    p.Line(area.X + inset, y + room / 2, area.Right - inset, y + room / 2, color, h);
                    p.Region("divider", new RectangleF(area.X, y, area.Width, room));
                    y += room;
                }
                last = index;
                if (y + rowH > area.Bottom + 1) break;
                int car = row.CarIdx;
                var rowBox = new RectangleF(area.X, _fx.RowY(car, y, rowH, area, rowH - p.RowGap), area.Width, rowH - p.RowGap);
                int emphasis = car == me && highlight ? 1 : car == v.Race.SelectedCar ? 2 : 0;
                int lapsOnMe = race ? LapsOnMe(f, car) : 0;
                bool dim = !f.CarActive(car) || _fx.Dim(car, f.CarOnPitRoad[car]) || _fx.LapDim(lapsOnMe, car == me);
                Color? tint = _fx.LapTint(p, v, lapsOnMe, car == me);
                int classId = FieldOrder.ClassOf(f, car);
                var cls = p.ClassColor(f.Session, classId);
                bool outlined = classBorder && !group;
                bool runTop = outlined && (i == 0 || FieldOrder.ClassOf(f, shown[b][i - 1].Row.CarIdx) != classId);
                bool runBottom = outlined && (i == shown[b].Count - 1 || FieldOrder.ClassOf(f, shown[b][i + 1].Row.CarIdx) != classId);
                if (outlined) rowBox = HudTable.ClassGap(p, rowBox, runTop && i > 0, runBottom && i < shown[b].Count - 1);
                var clip = p.ClipEnds(rowBox, HudTable.ClassRadius(p), runTop, runBottom);
                if (classRows) HudTable.ClassFill(p, rowBox, cls, dim);
                _fx.Under(p, v, rowBox, car, lapsOnMe, car == me, dim);
                if (car == closing) ClosingFast.Under(p, rowBox, dim);
                if (_fx.LapHatch(p, v, lapsOnMe, car == me) is { } hatch) RelativeWidget.Hatch(p, rowBox, hatch, dim);
                var basis = p.P;
                if (emphasis == 1 && myPalette is not null) p.P = myPalette;
                HudTable.Row(p, fitted, rowBox, car, cls, emphasis, dim, car == me ? myFont : font, tint, stripes && drawn++ % 2 == 1, style, classRows, !outlined, multiclass && !classRows);
                if (i > 0) TableLooks.Divide(p, rowBox);
                _fx.Over(p, rowBox, car, car == me);
                if (car == closing) ClosingFast.Over(p, rowBox, dim);
                p.P = basis;
                p.Unclip(clip);
                if (classBorder && !group) _runs.Add(classId, cls, rowBox);
                if (car == me) p.Region("myrow", rowBox);
                _hits.Add((car, rowBox));
                if (brackets) _drawn.Add((row, rowBox, b, index));
                y += rowH;
            }
            if (group) y += blockPad + blockGap;
        }
        if (brackets) Brackets(p, f, o.Number("bracketGap"), area.Right);
        _runs.Outline(p);
        float footH = footShown ? pill + sep : 0;
        p.Need(natural + pad * 2, y + (group ? 0 : pad) + footH);
        HudTable.Track(p, fitted, RectangleF.FromLTRB(area.X, area.Y, area.Right, Math.Max(y, area.Y + rowH)));
    }

    private static readonly string[] BlockParts = { "title", "header", "table", "footer" };

    private readonly List<(StandingRow Row, RectangleF Box, int Block, int Index)> _drawn = new();
    private RectangleF _gapHead;
    private bool _swapGap;
    private readonly int[] _cycleClasses = new int[16];

    private int CycleClass(HudView v)
    {
        var f = v.Frame;
        if (!v.Options.Bool("cycle") || f.Session.NumCarClasses < 2) return int.MinValue;
        int count = 0;
        var all = v.Race.Standings;
        for (int i = 0; i < all.Count && count < _cycleClasses.Length; i++)
        {
            int cls = FieldOrder.ClassOf(f, all[i].CarIdx);
            if (v.ClassShown(all[i].CarIdx) && Array.IndexOf(_cycleClasses, cls, 0, count) < 0) _cycleClasses[count++] = cls;
        }
        if (count < 2) return int.MinValue;
        return _cycleClasses[ClassCycle.Index(Environment.TickCount64, v.Options.Int("cycleSeconds"), count)];
    }

    private static string ClassName(TelemetryFrame f, int classId)
    {
        var drivers = f.Session.Drivers;
        for (int i = 0; i < drivers.Count; i++)
            if (drivers[i].ClassId == classId && drivers[i].Races && drivers[i].ClassLabel.Length > 0) return drivers[i].ClassLabel;
        return "Standings";
    }

    private bool[] _joined = new bool[TelemetryFrame.MaxCars];
    private readonly (int First, int Last)[] _bracketRuns = new (int, int)[TelemetryFrame.MaxCars];

    private void Brackets(HudPainter p, TelemetryFrame f, double within, float x0)
    {
        int n = _drawn.Count;
        if (n < 2) return;
        if (_joined.Length < n) _joined = new bool[n];
        static double? Gap(StandingRow s) => s.ClassPosition == 1 ? 0 : s.GapToClassLeader;
        for (int i = 0; i < n - 1; i++)
        {
            var (a, _, ba, ia) = _drawn[i];
            var (b, _, bb, ib) = _drawn[i + 1];
            _joined[i] = ba == bb && ib == ia + 1 && FieldOrder.ClassOf(f, a.CarIdx) == FieldOrder.ClassOf(f, b.CarIdx)
                && f.CarActive(a.CarIdx) && f.CarActive(b.CarIdx) && GapGroups.Joined(Gap(a), Gap(b), a.ClassLapsDown, b.ClassLapsDown, within);
        }
        int runs = GapGroups.Runs(_joined.AsSpan(0, n - 1), _bracketRuns);
        float d = p.Density, w = MathF.Max(1.5f, MathF.Round(2 * d)), x = x0 + MathF.Round(4 * d), tick = MathF.Round(3 * d), inset = MathF.Round(3 * d);
        var c = p.P.Warn;
        for (int k = 0; k < runs; k++)
        {
            var (first, last) = _bracketRuns[k];
            float top = _drawn[first].Box.Y + inset, bottom = _drawn[last].Box.Bottom - inset;
            p.Fill(new RectangleF(x, top, w, bottom - top), c);
            p.Fill(new RectangleF(x - tick, top, tick, w), c);
            p.Fill(new RectangleF(x - tick, bottom - w, tick, w), c);
        }
    }

    [ThreadStatic] private static Dictionary<string, (string Full, string Three)>? _towerNames;

    private static (string Full, string Three) TowerName(HudPainter p, TelemetryFrame f, int car)
    {
        if (!f.Session.ByCar.TryGetValue(car, out var d)) return (RaceFormat.Missing, RaceFormat.Missing);
        string name = d.Name.Length > 0 ? d.Name : d.TeamName;
        var known = _towerNames ??= new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        if (known.TryGetValue(name, out var both)) return both;
        if (known.Count >= 512) known.Clear();
        string last = RaceFormat.Name(name, "last", true);
        if (last.Length == 0) last = name;
        string three = last.Length <= 3 ? last : last[..3];
        return known[name] = (p.LabelText(last), p.LabelText(three));
    }

    private void DrawTower(HudPainter p, HudView v, RectangleF area, List<List<StandingRow>> blocks, Func<int, Cell> gap, float below, TierModes modes)
    {
        var f = v.Frame;
        var o = v.Options;
        var pal = p.P;
        float d = p.Density;
        var bold = p.Bold;
        var font = p.Body;
        float rowH = MathF.Round(p.LineHeight(bold) * 1.3f * d);
        float posW = MathF.Ceiling(p.Measure("00", bold) + 14 * d), edge = MathF.Round(4 * d);
        float gapW = Math.Max(p.Measure("+00.00", font), p.Measure("Leader", font));
        float natural = posW + edge + 10 * d + p.Measure("WWW", bold) + 16 * d + gapW + 8 * d;
        int filled = 0, total = 0;
        foreach (var b in blocks) if (b.Count > 0) { filled++; total += b.Count; }
        bool bands = filled > 1;
        float bandH = bands ? MathF.Round(p.LineHeight(p.Label) + 7 * d) : 0, breakH = MathF.Round(6 * d);
        int top = o.Int("top"), otherTop = o.Int("otherTop"), around = o.Int("around");
        int want = Math.Min(total, top + around + 1 + (filled - 1) * otherTop);
        p.Need(natural + 12 * d, area.Y + filled * bandH + Math.Max(1, want) * rowH + breakH * 2 + below);
        p.NeedWidth(natural + 12 * d);
        int fit = Math.Max(1, (int)((area.Height - filled * bandH - breakH * 2) / rowH));
        var shown = Pick(blocks, fit, top, otherTop, f.PlayerCarIdx, around);
        bool multi = f.Session.NumCarClasses > 1, grouped = o.Bool("group") && (multi || modes.Any);
        bool marks = o.Bool("marks");
        float y = area.Y;
        int k = 0;
        for (int b = 0; b < blocks.Count; b++)
        {
            if (shown[b].Count == 0) continue;
            if (bands)
            {
                if (y + bandH + rowH > area.Bottom + 1) break;
                int lead = blocks[b][0].CarIdx;
                var bc = p.ClassColor(f.Session, FieldOrder.ClassOf(f, lead));
                var tier = modes.Any ? ProAm.TierOf(f.Session, lead, modes) : LeagueTier.None;
                string cname = ClassName(f, FieldOrder.ClassOf(f, lead));
                string label = p.LabelText(tier == LeagueTier.None ? cname : multi ? PooledText.Concat(cname, " ", ProAm.Tier(tier)) : ProAm.Tier(tier));
                var band = new RectangleF(area.X, y, area.Width, bandH - Math.Max(1, p.RowGap));
                p.Fill(band, HudPalette.Alpha(bc, 45));
                p.Fill(new RectangleF(band.X, band.Y, posW + edge, band.Height), HudPalette.Alpha(HudTable.MedalColor(tier) ?? bc, 200));
                p.Text(label, p.Label, HudPalette.Mix(bc, pal.Heading, 0.35), new RectangleF(band.X + posW + edge + 10 * d, band.Y, band.Width - posW - edge - 14 * d, band.Height), HAlign.Left, VAlign.Center);
                p.Region("classhead", band);
                y += bandH;
            }
            int last = -1;
            foreach (var (s, index) in shown[b])
            {
                if (last >= 0 && index > last + 1)
                {
                    p.Line(area.X + posW, y + breakH / 2 - 1, area.Right, y + breakH / 2 - 1, HudPalette.Alpha(pal.LineStrong, 140), 1);
                    y += breakH;
                }
                last = index;
                if (y + rowH > area.Bottom + 1) break;
                float rowY = _fx.RowY(s.CarIdx, y, rowH, area, rowH - Math.Max(1, p.RowGap));
                TowerRow(p, v, new RectangleF(area.X, rowY, area.Width, rowH - Math.Max(1, p.RowGap)), s, gap, posW, edge, grouped, modes, marks, k++);
                y += rowH;
            }
        }
    }

    private void TowerRow(HudPainter p, HudView v, RectangleF row, StandingRow s, Func<int, Cell> gap, float posW, float edge, bool grouped, TierModes modes, bool marks, int k)
    {
        var f = v.Frame;
        var pal = p.P;
        float d = p.Density;
        var bold = p.Bold;
        var font = p.Body;
        int car = s.CarIdx;
        bool mine = car == f.PlayerCarIdx;
        bool dim = !f.CarActive(car) || f.CarOnPitRoad[car];
        Color A(Color c) => dim ? HudPalette.Alpha(c, 150) : c;
        if (mine) p.YouRow(row);
        else p.Fill(row, HudPalette.Alpha(pal.Heading, k % 2 == 0 ? 10 : 5));
        var posBox = new RectangleF(row.X, row.Y, posW, row.Height);
        var block = mine ? pal.Player : HudPalette.Alpha(pal.Heading, 225);
        p.Fill(posBox, A(block));
        int pos = !grouped ? s.Position : modes.Any ? FieldColumns.TierPosition(v, car, modes) : s.ClassPosition;
        p.Text(pos > 0 ? PooledText.Number("", pos) : RaceFormat.Missing, bold, HudPalette.On(block), posBox, HAlign.Center, VAlign.Center, false);
        var cls = p.ClassColor(f.Session, FieldOrder.ClassOf(f, car));
        p.Fill(new RectangleF(posBox.Right, row.Y, edge, row.Height), A(cls));
        float x = posBox.Right + edge + 10 * d;
        var cell = gap(car);
        bool inPit = f.CarOnPitRoad[car];
        string tail = inPit ? "PIT" : cell.Text;
        float tw = inPit ? HudTable.TagWidth(p, "PIT") : p.Measure(tail, font);
        float tailX = row.Right - 8 * d - tw;
        if (inPit)
        {
            float th = HudTable.TagHeight(p, row.Height);
            HudTable.Tag(p, new RectangleF(tailX, row.Y + (row.Height - th) / 2, tw, th), "PIT", HudPalette.Alpha(pal.Heading, dim ? 170 : 225), HudPalette.On(pal.Heading));
        }
        else p.Text(tail, font, A(mine ? pal.PlayerText : cell.Color == pal.Heading ? pal.Text : cell.Color), new RectangleF(tailX - 2, row.Y, tw + 2, row.Height), HAlign.Right, VAlign.Center, false);
        var (full, three) = TowerName(p, f, car);
        float room = tailX - 10 * d - x;
        string name = p.Measure(full, bold) <= room ? full : three;
        if (room > 8 * d) p.Text(name, bold, A(mine ? pal.PlayerText : pal.Heading), new RectangleF(x, row.Y, room, row.Height), HAlign.Left, VAlign.Center);
        if (marks && f.CarBestLap[car] > 0 && FieldColumns.Fastest(f, f.Session.NumCarClasses > 1 ? FieldOrder.ClassOf(f, car) : null) is { } fl && fl.Car == car)
            p.Fill(new RectangleF(row.Right - MathF.Round(3 * d), row.Y, MathF.Round(3 * d), row.Height), pal.Fastest);
        _fx.Over(p, row, car, mine);
        if (mine) p.Region("myrow", row);
        _hits.Add((car, row));
    }

    private void DrawGapLine(HudPainter p, HudView v, RectangleF area, List<StandingRow> standings, float below)
    {
        var f = v.Frame;
        var pal = p.P;
        float d = p.Density;
        int count = 0;
        for (int i = 0; i < standings.Count && count < _cycleClasses.Length; i++)
        {
            int cls = FieldOrder.ClassOf(f, standings[i].CarIdx);
            if (Array.IndexOf(_cycleClasses, cls, 0, count) < 0) _cycleClasses[count++] = cls;
        }
        float tinyH = p.LineHeight(p.Tiny);
        float lineH = MathF.Round(tinyH * 2 + 22 * d);
        float gapY = MathF.Round(4 * d);
        bool multi = f.Session.NumCarClasses > 1;
        p.Need(320, area.Y + Math.Max(1, count) * lineH + Math.Max(0, count - 1) * gapY + below);
        p.NeedWidth(260);
        if (count == 0) return;
        int myClass = FieldOrder.ClassOf(f, f.PlayerCarIdx);
        int lines = Math.Clamp((int)((area.Height + gapY) / (lineH + gapY)), 1, count);
        if (lines < count)
        {
            int mine = Array.IndexOf(_cycleClasses, myClass, 0, count);
            if (mine >= lines) _cycleClasses[lines - 1] = myClass;
        }
        float pillW = 0;
        if (multi)
            for (int k = 0; k < lines; k++) pillW = Math.Max(pillW, p.Measure(ClassName(f, _cycleClasses[k]), p.Label));
        if (pillW > 0) pillW += 12 * d;
        float top = area.Y + Math.Max(0, (area.Height - lines * lineH - (lines - 1) * gapY) / 2);
        for (int k = 0; k < lines; k++)
            GapLineRow(p, v, new RectangleF(area.X, top + k * (lineH + gapY), area.Width, lineH), _cycleClasses[k], pillW, standings);
    }

    private void GapLineRow(HudPainter p, HudView v, RectangleF line, int classId, float pillW, List<StandingRow> standings)
    {
        var f = v.Frame;
        var pal = p.P;
        float d = p.Density;
        var color = p.ClassColor(f.Session, classId);
        p.Fill(line, HudPalette.Alpha(pal.Heading, 6));
        float x0 = line.X + 8 * d;
        if (pillW > 0)
        {
            float ph = p.LineHeight(p.Label) + 4 * d;
            p.Pill(new RectangleF(x0, line.Y + (line.Height - ph) / 2, pillW, ph), ClassName(f, classId), color, p.Label);
            x0 += pillW + 10 * d;
        }
        bool race = f.SessionKind == SessionKind.Race;
        double most = 0;
        int lapped = 0;
        for (int i = 0; i < standings.Count; i++)
        {
            var s = standings[i];
            if (FieldOrder.ClassOf(f, s.CarIdx) != classId) continue;
            if (race && s.ClassLapsDown > 0) { lapped++; continue; }
            if (s.GapToClassLeader is { } g) most = Math.Max(most, g);
        }
        double range = Math.Max(5, Math.Ceiling(_rangeGlide.To(classId & 63, most, p.ReducedMotion)));
        string end = PooledText.Concat(PooledText.Number("+", (long)range), PooledText.Concat(" ", Units.S));
        float lapZone = lapped > 0 ? p.Measure("+00L", p.Tiny) + 14 * d : 0;
        float endW = p.Measure(end, p.Tiny);
        float x1 = line.Right - 10 * d - lapZone - endW - 8 * d;
        if (x1 - x0 < 40 * d) return;
        float cy = MathF.Round(line.Y + line.Height / 2);
        float tinyH = p.LineHeight(p.Tiny);
        p.Line(x0, cy, x1, cy, HudPalette.Alpha(pal.LineStrong, 160), Math.Max(1, d));
        p.Line(x0, cy - 3 * d, x0, cy + 3 * d, HudPalette.Alpha(pal.LineStrong, 160), 1);
        p.Line(x1, cy - 3 * d, x1, cy + 3 * d, HudPalette.Alpha(pal.LineStrong, 160), 1);
        p.Text(end, p.Tiny, pal.Faint, new RectangleF(x1 + 6 * d, cy - tinyH / 2, endW + 2, tinyH), HAlign.Left, VAlign.Center, false);
        int me = f.PlayerCarIdx;
        float r = MathF.Round(3.5f * d);
        float aboveRight = float.NegativeInfinity, belowRight = float.NegativeInfinity;
        int side = 0;
        float meX = float.NaN;
        var youFont = p.SmallBold;
        float youW = p.Measure("You", youFont) + 8 * d;
        for (int i = 0; i < standings.Count; i++)
        {
            var s = standings[i];
            if (s.CarIdx != me || FieldOrder.ClassOf(f, me) != classId) continue;
            bool down = race && s.ClassLapsDown > 0;
            double g = s.ClassPosition == 1 ? 0 : s.GapToClassLeader ?? -1;
            if (down || g >= 0) meX = _gapGlide.To(me, down ? x1 + endW + 14 * d + lapZone / 2 : x0 + (float)(Math.Min(1, g / range) * (x1 - x0)), p.ReducedMotion);
        }
        float youL = float.IsNaN(meX) ? float.NaN : meX - youW / 2, youR = youL + youW;
        for (int i = 0; i < standings.Count; i++)
        {
            var s = standings[i];
            if (FieldOrder.ClassOf(f, s.CarIdx) != classId) continue;
            int car = s.CarIdx;
            bool down = race && s.ClassLapsDown > 0;
            double g = s.ClassPosition == 1 ? 0 : s.GapToClassLeader ?? -1;
            if (!down && g < 0) continue;
            float x = _gapGlide.To(car, down ? x1 + endW + 14 * d + lapZone / 2 : x0 + (float)(Math.Min(1, g / range) * (x1 - x0)), p.ReducedMotion);
            bool dim = !f.CarActive(car) || f.CarOnPitRoad[car];
            if (car == me) continue;
            p.Dot(x, cy, r, dim ? HudPalette.Alpha(color, 140) : color);
            string label = down ? HudTable.LapsText(p, s.ClassLapsDown) : f.Session.ByCar.TryGetValue(car, out var dr) && dr.CarNumber.Length > 0 ? PooledText.Concat("#", dr.CarNumber) : "";
            if (label.Length == 0) continue;
            float lw = p.Measure(label, p.Tiny);
            bool up = side % 2 == 0;
            float left = x - lw / 2;
            ref float right = ref up ? ref aboveRight : ref belowRight;
            if (left < right + 3 * d) continue;
            if (!up && !float.IsNaN(youL) && left < youR + 3 * d && left + lw > youL - 3 * d) continue;
            right = left + lw;
            side++;
            float ly = up ? cy - r - 2 * d - tinyH : cy + r + 2 * d;
            p.Text(label, p.Tiny, dim ? pal.Faint : pal.Muted, new RectangleF(left, ly, lw + 2, tinyH), HAlign.Left, VAlign.Center, false);
        }
        if (!float.IsNaN(meX))
        {
            p.Dot(meX, cy, r + 2 * d, pal.Accent);
            p.Dot(meX, cy, r - 0.5f * d, pal.PlayerText);
            var you = new RectangleF(youL, cy + r + 2 * d, youW, p.LineHeight(youFont));
            p.Fill(you, pal.Player);
            p.Text("You", p.SmallBold, pal.PlayerText, you, HAlign.Center, VAlign.Center, false);
            p.Region("myrow", you);
        }
    }

    internal static int LapsOnMe(TelemetryFrame f, int car)
    {
        int me = f.PlayerCarIdx;
        if (car == me || (uint)me >= TelemetryFrame.MaxCars || (uint)car >= TelemetryFrame.MaxCars || FieldOrder.ClassOf(f, car) != FieldOrder.ClassOf(f, me)) return 0;
        if (FieldOrder.Distance(f, car) is not { } dc || FieldOrder.Distance(f, me) is not { } dm) return 0;
        return (int)Math.Truncate(dc - dm);
    }

    private static StandingRow? TierLeader(HudView v, int car, TierModes modes)
    {
        var f = v.Frame;
        int cls = FieldOrder.ClassOf(f, car);
        var tier = ProAm.TierOf(f.Session, car, modes);
        foreach (var s in v.Race.Standings)
            if (FieldOrder.ClassOf(f, s.CarIdx) == cls && ProAm.TierOf(f.Session, s.CarIdx, modes) == tier) return s;
        return null;
    }

    private static double? Progress(TelemetryFrame f)
    {
        if (f.CurrentSession?.Laps is > 0 && f.SessionLapsTotal is > 0 and var total && f.SessionLapsRemain is { } left) return Math.Clamp(1 - (double)left / total, 0, 1);
        if (f.CurrentSession?.TimeSeconds is not null && f.SessionTimeTotal is > 0 and var all && f.SessionTimeRemain is { } rest) return Math.Clamp(1 - rest / all, 0, 1);
        return null;
    }

    private static void ClassHead(HudPainter p, HudView v, RectangleF hr, List<StandingRow> block, string name, Color ink, Color bar)
    {
        float d = p.Density, gap = 8 * d;
        var f = v.Frame;
        var show = v.Options.Columns("classInfo");
        float x = TableLooks.ClassName(p, v, hr, name, ink, bar);
        float right = hr.Right;
        if (show.Contains("fastest") && FieldColumns.Fastest(f, FieldOrder.ClassOf(f, block[0].CarIdx)) is { } fl)
        {
            string time = RaceFormat.LapTime(fl.Time);
            float tw = p.Measure(time, p.SmallBold), lw = p.Measure("fastest", p.Small);
            if (right - tw - lw - 4 * d >= x + 20 * d)
            {
                p.Text(time, p.SmallBold, p.P.Fastest, new RectangleF(right - tw - 1, hr.Y, tw + 1, hr.Height), HAlign.Right, VAlign.Center, false);
                p.Text("fastest", p.Small, p.P.Faint, new RectangleF(right - tw - lw - 5 * d, hr.Y, lw + 1, hr.Height), HAlign.Left, VAlign.Center, false);
                right -= tw + lw + 4 * d + gap * 1.5f;
            }
        }
        string more = ClassInfo(v, block, false);
        if (more.Length > 0)
        {
            float mw = p.Measure(more, p.Small);
            if (right - mw >= x + 20 * d)
            {
                p.Text(more, p.Small, p.P.Muted, new RectangleF(right - mw - 1, hr.Y, mw + 1, hr.Height), HAlign.Right, VAlign.Center, false);
                right -= mw + gap * 1.5f;
            }
        }
        string cars = ClassInfo(v, block, true);
        if (cars.Length > 0 && right - x > 20 * d) p.Text(cars, p.Small, p.P.Faint, new RectangleF(x, hr.Y, right - x, hr.Height), HAlign.Left, VAlign.Center);
    }

    private static string ClassInfo(HudView v, List<StandingRow> block, bool cars)
    {
        var f = v.Frame;
        var show = v.Options.Columns("classInfo");
        int classId = FieldOrder.ClassOf(f, block[0].CarIdx);
        var t = new PooledBuilder(stackalloc char[PooledText.Room]);
        bool any = false;
        foreach (var id in show)
        {
            if ((id == "cars") != cars) continue;
            string? part = null;
            switch (id)
            {
                case "cars": part = RaceFormat.Count(block.Count, "car"); break;
                case "sof": if (Strips.StrengthOfFieldCached(f.Session, classId) is { } sof) part = PooledText.Concat("SOF ", RaceFormat.IRating(sof)); break;
                case "laps":
                    int leader = block[0].CarIdx;
                    if (f.CurrentSession?.Laps is not > 0 && f.SessionTimeRemain is { } left && LeaderTotalLaps(f.CarLapCompleted[leader], left, v.Race.PaceOf(leader)) is { } total)
                        part = RaceFormat.About(RaceFormat.Count(total, "lap"));
                    break;
            }
            if (part is null) continue;
            if (any) t.Add(" · ");
            t.Add(part);
            any = true;
        }
        return t.Done();
    }

    internal static long? LeaderTotalLaps(int lapsDone, double timeLeft, double? pace) =>
        lapsDone >= 0 && pace is > 0 ? lapsDone + (long)Math.Ceiling(timeLeft / pace.Value) + 1 : null;

    private static int IndexOf(HudView v, int car)
    {
        var list = v.Race.Standings;
        for (int i = 0; i < list.Count; i++) if (list[i].CarIdx == car) return i;
        return int.MaxValue;
    }

    private static float BreakRoom(HudPainter p) => 7 * p.Density;

    internal const int MinPerClass = 3;

    public static int FitClasses(IReadOnlyList<int> cars, int mine, float room, float rowHeight, float classRoom, int wantMine, int otherTop, bool[] stays)
    {
        for (int i = 0; i < cars.Count; i++) stays[i] = cars[i] > 0;
        int want = Math.Min(cars[mine], wantMine), least = Math.Min(want, MinPerClass);
        int floor = Math.Max(1, Math.Min(otherTop, MinPerClass));
        for (int each = Math.Max(floor, otherTop); each >= floor; each--)
            if (RowsLeftForMine(cars, mine, room, rowHeight, classRoom, each, stays) >= want) return each;
        if (RowsLeftForMine(cars, mine, room, rowHeight, classRoom, floor, stays) >= least) return floor;
        while (RowsLeftForMine(cars, mine, room, rowHeight, classRoom, floor, stays) < least)
        {
            int farthest = -1;
            for (int i = 0; i < cars.Count; i++)
                if (i != mine && stays[i] && (farthest < 0 || Math.Abs(i - mine) >= Math.Abs(farthest - mine))) farthest = i;
            if (farthest < 0) break;
            stays[farthest] = false;
        }
        return floor;
    }

    private static int RowsLeftForMine(IReadOnlyList<int> cars, int mine, float room, float rowHeight, float classRoom, int each, bool[] stays)
    {
        int classes = 0, others = 0;
        for (int i = 0; i < cars.Count; i++)
        {
            if (!stays[i]) continue;
            classes++;
            if (i != mine) others += Math.Min(each, cars[i]);
        }
        return (int)((room - classes * classRoom) / rowHeight) - others;
    }

    public static List<List<(StandingRow Row, int Index)>> Pick(List<List<StandingRow>> blocks, int fit, int top, int otherTop, int player, int around = -1)
    {
        var result = blocks.Select(_ => new List<(StandingRow, int)>()).ToList();
        int total = blocks.Sum(b => b.Count);
        if (total <= fit)
        {
            for (int b = 0; b < blocks.Count; b++) result[b].AddRange(blocks[b].Select((r, i) => (r, i)));
            return result;
        }
        int playerBlock = blocks.FindIndex(b => b.Any(r => r.CarIdx == player));
        var shares = new int[blocks.Count];
        for (int b = 0; b < blocks.Count; b++)
            if (b != playerBlock) shares[b] = Math.Min(otherTop, blocks[b].Count);
        int room = fit - (playerBlock >= 0 ? 1 : 0);
        while (shares.Sum() > room)
        {
            int widest = Array.IndexOf(shares, shares.Max());
            shares[widest]--;
        }
        int left = fit - shares.Sum();
        if (playerBlock >= 0)
        {
            int count = blocks[playerBlock].Count;
            shares[playerBlock] = Math.Min(left, Math.Min(count, around >= 0 ? top + around + 1 : Math.Max(top + 3, (int)Math.Round((double)fit * count / total))));
            left -= shares[playerBlock];
        }
        int others = blocks.Where((_, b) => b != playerBlock).Sum(b => b.Count);
        int rest = left;
        for (int b = 0; b < blocks.Count && left > 0; b++)
        {
            if (b == playerBlock) continue;
            int more = others == 0 ? 0 : (int)Math.Floor((double)rest * blocks[b].Count / others);
            int add = Math.Min(left, Math.Min(blocks[b].Count - shares[b], more));
            shares[b] += add;
            left -= add;
        }
        var take = _marks ??= new Marks();
        for (int b = 0; b < blocks.Count; b++)
        {
            var block = blocks[b];
            int share = shares[b];
            take.Reset(block.Count);
            int keep = b == playerBlock ? top : otherTop;
            for (int i = 0; i < Math.Min(keep, block.Count) && take.Count < share; i++) take.Add(i);
            if (b == playerBlock)
            {
                int at = -1;
                for (int i = 0; i < block.Count; i++) if (block[i].CarIdx == player) { at = i; break; }
                if (share > 0 && take.Count >= share && !take.Contains(at)) take.RemoveMax();
                for (int d = 0; take.Count < share && (at - d >= 0 || at + d < block.Count); d++)
                {
                    if (at - d >= 0) take.Add(at - d);
                    if (take.Count < share && at + d < block.Count) take.Add(at + d);
                }
            }
            for (int i = 0; take.Count < share && i < block.Count; i++) take.Add(i);
            for (int i = 0; i < block.Count; i++) if (take.Contains(i)) result[b].Add((block[i], i));
        }
        return result;
    }

    private sealed class Marks
    {
        private bool[] _on = new bool[TelemetryFrame.MaxCars];
        private int _size;
        public int Count { get; private set; }

        public void Reset(int size)
        {
            if (_on.Length < size) _on = new bool[size];
            Array.Clear(_on, 0, size);
            _size = size;
            Count = 0;
        }

        public bool Contains(int i) => (uint)i < (uint)_size && _on[i];

        public void Add(int i)
        {
            if (_on[i]) return;
            _on[i] = true;
            Count++;
        }

        public void RemoveMax()
        {
            for (int i = _size - 1; i >= 0; i--)
                if (_on[i]) { _on[i] = false; Count--; return; }
        }
    }

    [ThreadStatic] private static Marks? _marks;

    public override bool Click(PointF at, HudView v)
    {
        if (v.Options.Bool("gapClick") && _gapHead.Width > 0 && _gapHead.Contains(at))
        {
            _swapGap = !_swapGap;
            return true;
        }
        foreach (var (car, row) in _hits)
            if (row.Contains(at))
            {
                v.Race.SelectedCar = v.Race.SelectedCar == car || car == v.Frame.PlayerCarIdx ? -1 : car;
                return true;
            }
        return false;
    }
}

internal static class Strips
{
    public static readonly HudChoice[] Items =
    {
        new("session", "Session"), new("remain", "Time left"), new("lapsleft", "Laps left", "Timed races: estimated from the pace"), new("pos", "Your position"), new("cpos", "Your class position"),
        new("leader", "Gap to the leader"), new("ahead", "Nearest ahead"), new("behind", "Nearest behind"),
        new("lap", "Your lap"), new("last", "Your last lap"), new("best", "Your best lap"), new("delta", "Delta to your best", "Live, iRacing's own"),
        new("fastest", "Fastest lap"), new("classFastest", "Fastest lap in your class"),
        new("fuel", "Laps of fuel"), new("inc", "Your incidents"),
        new("sof", "Strength of field", "The field's iRating, as iRacing works it out"), new("csof", "Your class's strength of field"), new("cars", "Cars (in your class / all)"),
        new("air", "Air temperature"), new("track", "Track temperature"), new("wind", "Wind (speed and where it blows)"), new("windarrow", "Wind arrow", "Turns with your car: up = a tailwind, down = a headwind"), new("humidity", "Humidity"), new("wetness", "Track wetness"),
        new("clock", "Clock (this PC)"),
        new("bias", "Brake bias"), new("trackname", "Track"), new("fuellevel", "Fuel in the tank"), new("rain", "Rain"),
        new("classpos", "Your place in class (P3 / 14)"),
    };

    public static readonly HudChoice[] Header = Items, Footer = Items;

    public static void HeaderLine(HudPainter p, HudView v, IReadOnlyList<string> fields, RectangleF r) => Line(p, v, fields, r, "header");

    public static void FooterLine(HudPainter p, HudView v, IReadOnlyList<string> fields, RectangleF r) => Line(p, v, fields, r, "footer");

    private static void Line(HudPainter p, HudView v, IReadOnlyList<string> fields, RectangleF r, string key)
    {
        var f = v.Frame;
        var items = _items ??= new List<(string, string, Color?)>();
        var ids = _ids ??= new List<string>();
        var pointers = _pointers ??= new List<(double, Color)?>();
        items.Clear();
        ids.Clear();
        pointers.Clear();
        int me = f.PlayerCarIdx;
        bool mine = (uint)me < TelemetryFrame.MaxCars;
        string missing = RaceFormat.Missing;
        foreach (var id in fields)
        {
            int before = items.Count;
            switch (id)
            {
                case "session": items.Add(("", v.Race.SessionLabel, p.P.AccentText)); break;
                case "remain": items.Add(("TIME LEFT", TimeLeft(v) ?? missing, null)); break;
                case "lapsleft": items.Add(("LAPS LEFT", LapsLeft(v) ?? missing, null)); break;
                case "pos": items.Add(("POS", mine && f.CarPosition[me] > 0 ? RaceFormat.Pos(f.CarPosition[me]) : missing, null)); break;
                case "cpos":
                    items.Add((p.LabelText(f.Session.Player?.ClassLabel is { Length: > 0 } cn ? cn : "CLASS"),
                        mine && v.Race.StandingOf(me) is { ClassPosition: > 0 } s ? PooledText.Number("P", s.ClassPosition) : missing, null));
                    break;
                case "leader":
                    var standing = mine ? v.Race.StandingOf(me) : null;
                    items.Add(("LEADER", standing is not { } st ? missing : st.Position == 1 ? "You" : st.LapsDown > 0 ? PooledText.Number("+", st.LapsDown, "L") : RaceFormat.Gap(st.GapToLeader), null));
                    break;
                case "ahead":
                case "behind":
                    var rows = FieldOrder.Relative(f, id == "ahead" ? 1 : 0, id == "behind" ? 1 : 0, profile: v.Race.Profile);
                    var near = rows.FirstOrDefault(x => !x.IsPlayer);
                    string arrow = id == "ahead" ? "▲" : "▼";
                    items.Add(!near.IsPlayer && near.Gap is { } g && rows.Count > 1 ? (arrow, PooledText.Concat(RaceFormat.Abs(g), " ", Short(f, near.CarIdx)), null) : (arrow, missing, p.P.Faint));
                    break;
                case "lap":
                    items.Add(("LAP", f.Lap is > 0 and var lap ? (f.SessionLapsTotal is { } total && f.CurrentSession?.Laps is > 0 ? PooledText.Number("", lap, " / ", total) : PooledText.Number("", lap)) : missing, null));
                    break;
                case "last": items.Add(("LAST", f.LapLast is { } last ? RaceFormat.LapTime(last) : missing, null)); break;
                case "best": items.Add(("BEST", f.LapBest is { } best ? RaceFormat.LapTime(best) : missing, null)); break;
                case "delta":
                    items.Add(f.DeltaBestOk && f.DeltaBest is { } d
                        ? ("Δ", RaceFormat.Delta(d), d < 0 ? p.P.GoodText : d > 0 ? p.P.DangerText : null)
                        : ("Δ", missing, p.P.Faint));
                    break;
                case "fastest":
                    items.Add(FieldColumns.Fastest(f, null) is { } fl ? ("FL", PooledText.Concat(RaceFormat.LapTime(fl.Time), " ", Short(f, fl.Car)), p.P.Fastest) : ("FL", missing, p.P.Faint));
                    break;
                case "classFastest":
                    const string classFl = "CLASS FASTEST";
                    items.Add(f.Session.Player is { } pl && FieldColumns.Fastest(f, pl.ClassId) is { } cfl ? (classFl, RaceFormat.LapTime(cfl.Time), p.P.Fastest) : (classFl, missing, p.P.Faint));
                    break;
                case "fuel": items.Add(("FUEL", v.Race.Fuel is { } plan ? PooledText.Number("", plan.LapsOfFuel, "0.0", CultureInfo.InvariantCulture, " LAPS") : missing, null)); break;
                case "inc":
                    if (f.Incidents is { } inc)
                    {
                        int? nextLimit = f.Session.NextIncidentLimit(inc);
                        bool close = nextLimit is { } l && inc >= l - v.Race.Alerts.Threshold("incidents.limit");
                        items.Add(("INC", nextLimit is { } lim ? PooledText.Number("", inc, "x / ", lim, "x") : PooledText.Number("", inc, "x"), close ? p.P.DangerText : null));
                    }
                    else items.Add(("INC", missing, p.P.Faint));
                    break;
                case "sof": items.Add(("SOF", RaceFormat.IRating(StrengthOfFieldCached(f.Session, null)), null)); break;
                case "csof":
                    items.Add((f.Session.Player?.ClassLabel is { Length: > 0 } scn ? PooledText.Concat(p.LabelText(scn), " SOF") : "SOF",
                        f.Session.Player is { } sp ? RaceFormat.IRating(StrengthOfFieldCached(f.Session, sp.ClassId)) : missing, null));
                    break;
                case "cars":
                    int all = 0, same = 0, myClass = f.Session.Player?.ClassId ?? int.MinValue;
                    foreach (var dr in f.Session.Drivers)
                        if (dr.Races) { all++; if (dr.ClassId == myClass) same++; }
                    items.Add(("CARS", all == 0 ? missing : f.Session.NumCarClasses > 1 && same > 0 ? PooledText.Number("", same, " / ", all) : all.ToString(CultureInfo.InvariantCulture), null));
                    break;
                case "air": items.Add(("AIR", f.AirTemp is { } air ? RaceFormat.Temp(air, v.TempUnits) : missing, null)); break;
                case "track": items.Add(("TRACK", f.TrackTemp is { } tt ? RaceFormat.Temp(tt, v.TempUnits) : missing, null)); break;
                case "wind":
                    double? to = f.WindDir is { } from ? from + Math.PI : null;
                    items.Add(("WIND", f.WindSpeed is { } ws ? PooledText.Concat(PooledText.Number("", RaceFormat.SpeedValue(ws, v.PlainSpeedUnits), "0", CultureInfo.CurrentCulture, " "), RaceFormat.SpeedUnit(v.PlainSpeedUnits), PooledText.Concat(" ", RaceFormat.Compass(to))) : missing, null));
                    break;
                case "windarrow":
                    string windSpeed = f.WindSpeed is { } wsp ? PooledText.Concat(PooledText.Number("", RaceFormat.SpeedValue(wsp, v.PlainSpeedUnits), "0", CultureInfo.CurrentCulture, " "), RaceFormat.SpeedUnit(v.PlainSpeedUnits)) : missing;
                    if (f.WindDir is { } blowsFrom && f.YawNorth is { } heading && f.WindSpeed is > WindArrow.CalmBelow)
                    {
                        while (pointers.Count < items.Count) pointers.Add(null);
                        pointers.Add((blowsFrom + Math.PI - heading, WindArrow.ColorOf(p, WindArrow.Relation(f.WindSpeed, blowsFrom + Math.PI, heading), "headtail")));
                    }
                    items.Add(("", windSpeed, f.WindSpeed is null ? p.P.Faint : null));
                    break;
                case "humidity": items.Add(("HUMIDITY", f.Humidity is { } h ? PooledText.Number("", h * 100, "0", CultureInfo.CurrentCulture, "%") : missing, null)); break;
                case "wetness": items.Add(("SURFACE", f.TrackWetness is { } w and > 0 ? RaceFormat.Wetness(w) : missing, f.TrackWetness is > 1 ? p.P.WarnText : null)); break;
                case "clock": items.Add(("", RaceFormat.TimeOfDay(DateTime.Now, v.Settings.Clock24h), null)); break;
                case "bias": items.Add(("BB", f.BrakeBias is { } bb ? PooledText.Number("", bb, "0.0", CultureInfo.InvariantCulture, "%") : missing, null)); break;
                case "trackname": items.Add(("", f.Session.TrackDisplayName is { Length: > 0 } tn ? tn : f.Session.TrackName is { Length: > 0 } tn2 ? tn2 : missing, null)); break;
                case "fuellevel": items.Add(("FUEL", f.Fuel is { } inTank ? RaceFormat.Fuel(inTank, v.FuelUnits) : missing, null)); break;
                case "rain": items.Add(("RAIN", f.Precipitation is { } pr ? PooledText.Number("", pr * 100, "0", CultureInfo.CurrentCulture, "%") : missing, f.Precipitation is > 0 ? p.P.ClutchInput : null)); break;
                case "classpos":
                    int inClass = 0, myCls = f.Session.Player?.ClassId ?? int.MinValue;
                    foreach (var dr in f.Session.Drivers) if (dr.Races && dr.ClassId == myCls) inClass++;
                    items.Add(("CLASS", mine && v.Race.StandingOf(me) is { ClassPosition: > 0 } cs ? PooledText.Number("P", cs.ClassPosition, " / ", inClass) : missing, null));
                    break;
            }
            if (items.Count > before) ids.Add(id);
        }
        p.Strip(r, items, key, ids, pointers.Count > 0 ? pointers : null);
    }

    [ThreadStatic] private static List<(string, string, Color?)>? _items;
    [ThreadStatic] private static List<(double, Color)?>? _pointers;
    [ThreadStatic] private static List<string>? _ids;
    [ThreadStatic] private static SessionInfo? _sofSession;
    [ThreadStatic] private static Dictionary<int, int?>? _sofs;

    internal static int? StrengthOfFieldCached(SessionInfo session, int? classId)
    {
        if (classId == int.MinValue) return StrengthOfField(session, classId);
        var known = _sofs ??= new Dictionary<int, int?>();
        if (!ReferenceEquals(_sofSession, session)) { _sofSession = session; known.Clear(); }
        int key = classId ?? int.MinValue;
        if (!known.TryGetValue(key, out var sof)) known[key] = sof = StrengthOfField(session, classId);
        return sof;
    }

    internal static int? StrengthOfField(SessionInfo session, int? classId)
    {
        const double K = 1600 / 0.69314718055994531;
        double sum = 0;
        int n = 0;
        foreach (var d in session.Drivers)
        {
            if (!d.Races || d.IRating is not > 0 || classId is { } c && d.ClassId != c) continue;
            sum += Math.Exp(-d.IRating.Value / K);
            n++;
        }
        return n == 0 ? null : (int)Math.Round(K * Math.Log(n / sum));
    }

    public static string Remaining(HudView v)
    {
        var f = v.Frame;
        if (f.CurrentSession?.Laps is > 0 && f.SessionLapsRemain is { } laps) return laps <= 0 ? "Final lap" : PooledText.Concat(RaceFormat.Count(laps, "lap"), " left");
        if (f.SessionTimeRemain is { } t && f.CurrentSession?.TimeSeconds is not null) return PooledText.Concat(RaceFormat.Clock(t), " left");
        return f.SessionTime is { } el ? RaceFormat.Clock(el) : "";
    }

    public static string? TimeLeft(HudView v)
    {
        var f = v.Frame;
        if (f.CurrentSession is not { } session) return null;
        if (session.TimeSeconds is not null && f.SessionTimeRemain is { } t) return RaceFormat.Clock(t);
        return session.Laps is > 0 ? null : "Unlimited";
    }

    public static string? LapsLeft(HudView v)
    {
        var f = v.Frame;
        if (f.CurrentSession?.Laps is > 0 && f.SessionLapsRemain is { } laps) return laps <= 0 ? "Final" : laps.ToString(CultureInfo.InvariantCulture);
        return v.Race.LapsToGo(f) is { } togo ? PooledText.Number("≈", Math.Ceiling(togo), "G", CultureInfo.InvariantCulture) : null;
    }

    [ThreadStatic] private static Dictionary<string, string>? _shortNames;

    public static string Short(TelemetryFrame f, int car)
    {
        if (!f.Session.ByCar.TryGetValue(car, out var d)) return "";
        var names = _shortNames ??= new Dictionary<string, string>(StringComparer.Ordinal);
        if (names.TryGetValue(d.Name, out var known)) return known;
        if (names.Count >= 1024) names.Clear();
        return names[d.Name] = d.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? d.Name;
    }
}
