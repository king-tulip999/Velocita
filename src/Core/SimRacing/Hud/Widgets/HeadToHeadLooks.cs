using System.Drawing;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class HeadToHeadWidget
{
    private const double TugScale = 0.5;
    private static readonly string[] TugParts = { "duel", "bar" };
    private static readonly string[] GridParts = { "who", "sectors" };
    private static readonly string[] FaceParts = { "you", "gap", "them" };
    private const string SectorPrefix = "S";

    internal static double TugPosition(double? trend, double scale) => trend is { } t && scale > 0 ? Math.Clamp(-t / scale, -1, 1) : 0;

    internal static int SectorWinner(DuelValue delta) =>
        delta.State is DuelState.Done or DuelState.Live or DuelState.Ghost ? delta.Value <= -Even ? 1 : delta.Value >= Even ? -1 : 0 : 0;

    private float TugRowHeight(HudPainter p) => MathF.Ceiling(TagHeight(p) + 6 * p.Density + 22 * p.Density + p.LineHeight(p.Tiny) + 8 * p.Density);

    private void DrawTug(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density, rowH = TugRowHeight(p);
        if (ShownCount == 0)
        {
            DrawEmpty(p, v, "Tug of war");
            return;
        }
        p.NeedWidth(300 * d);
        p.NeedBelow(p.HeaderBody(), rowH * ShownCount);
        var area = p.Header("Tug of war", LapOf(v) ?? WithinText(v), null, rowH * ShownCount);
        float th = TagHeight(p), barH = rowH - th - 6 * d;
        float y = area.Y;
        bool first = true;
        Span<RectangleF> parts = stackalloc RectangleF[2];
        Span<float> sizes = stackalloc float[2];
        for (int k = 0; k < 2; k++)
        {
            var role = Roles[k];
            if (!Shown(role)) continue;
            var s = Of(role);
            var r = new RectangleF(area.X, y, area.Width, rowH);
            y += rowH;
            sizes[0] = th + 6 * d;
            sizes[1] = barH;
            Place(p, v, "headtohead.tug", r, false, 0, TugParts, sizes, parts, first);
            first = false;
            var color = RoleColor(p, role);
            float top = parts[0].Y + 3 * d;
            float tx = Tag(p, role, r.X, top + th / 2) + 6 * d;
            string num = Number(f, s.Car), gap = GapText(role, s.Gap);
            float gw = p.Measure(gap, p.Bold) + 2;
            p.Text(gap, p.Bold, p.P.Heading, new RectangleF(r.Right - gw, top, gw, th), HAlign.Right, VAlign.Center, false);
            Run(num, p.SmallBold, p.P.Heading);
            DuelRuns(p, s, role, null, false);
            DrawRuns(p, new RectangleF(tx, top, Math.Max(0, r.Right - gw - 8 * d - tx), th));
            float barY = parts[1].Y + 11 * d;
            string me = p.LabelText("You");
            float mw = p.Measure(me, p.Label) + 2, nw = p.Measure(num, p.SmallBold) + 2;
            float left = r.X + mw + 10 * d, right = r.Right - nw - 10 * d;
            if (right - left < 60 * d) continue;
            p.Text(me, p.Label, p.P.AccentText, new RectangleF(r.X, barY - 8 * d, mw, 16 * d), HAlign.Left, VAlign.Center, false);
            p.Text(num, p.SmallBold, color, new RectangleF(r.Right - nw, barY - 8 * d, nw, 16 * d), HAlign.Right, VAlign.Center, false);
            float cx = (left + right) / 2, half = (right - left) / 2;
            p.Fill(new RectangleF(left, barY - 3 * d, right - left, 6 * d), HudPalette.Alpha(p.P.LineStrong, 150), 3 * d);
            p.Fill(new RectangleF(cx - d, barY - 9 * d, 2 * d, 18 * d), HudPalette.Alpha(p.P.Muted, 160));
            double pull = TugPosition(s.Trend, TugScale);
            float kx = cx - (float)pull * half;
            var pullColor = s.TrendLaps == 0 || Math.Abs(pull) < 0.02 ? p.P.Muted : pull > 0 ? p.P.Good : p.P.Danger;
            if (Math.Abs(kx - cx) > d)
                p.Fill(RectangleF.FromLTRB(Math.Min(cx, kx), barY - 3 * d, Math.Max(cx, kx), barY + 3 * d), pullColor, 3 * d);
            if (p.P.Dark && Math.Abs(pull) > 0.5 && !p.ReducedGlow) p.Dot(kx, barY, 11 * d, HudPalette.Alpha(pullColor, 60));
            p.Dot(kx, barY, 8 * d, p.P.Bg);
            p.Dot(kx, barY, 6.5f * d, pullColor);
            var tiny = p.Tiny;
            float tyy = barY + 10 * d, tlh = p.LineHeight(tiny);
            string scaleText = PooledText.Number("", TugScale, "0.0", Inv, PerLap);
            p.Text(scaleText, tiny, p.P.Faint, new RectangleF(left, tyy, half, tlh), HAlign.Left, VAlign.Center, false);
            p.Text(scaleText, tiny, p.P.Faint, new RectangleF(cx, tyy, half, tlh), HAlign.Right, VAlign.Center, false);
        }
    }

    private void DrawGrid(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density;
        if (ShownCount == 0)
        {
            DrawEmpty(p, v, "Sector grid");
            return;
        }
        int n = Math.Max(1, _starts.Count);
        var cellFont = p.SmallBold;
        float headH = MathF.Ceiling(p.LineHeight(p.Tiny) + 4 * d);
        float rowH = MathF.Ceiling(p.LineHeight(cellFont) + 12 * d), rowGap = 4 * d;
        int rowsN = 1 + ShownCount;
        float content = headH + rowsN * rowH + (rowsN - 1) * rowGap;
        float whoW = MathF.Ceiling(WidestTag(p) + 6 * d + p.Measure("#000", p.SmallBold) + 4 * d);
        float cellMin = MathF.Ceiling(p.Measure("00.00", cellFont) + 12 * d);
        p.NeedWidth(whoW + 8 * d + n * (cellMin + 3 * d) + 16 * d);
        p.NeedBelow(p.HeaderBody(), headH + 3 * rowH + 2 * rowGap);
        var area = p.Header("Sector grid", LapOf(v) ?? WithinText(v), null, content);
        Span<RectangleF> parts = stackalloc RectangleF[2];
        p.Arrange(v, "headtohead.grid", new RectangleF(area.X, area.Y, area.Width, content), true, 8 * d, GridParts, stackalloc float[] { whoW, 0 }, parts);
        var who = parts[0];
        var cells = parts[1];
        float cellGap = 3 * d, cellW = Math.Max(10 * d, (cells.Width - cellGap * (n - 1)) / n);
        var tiny = p.Tiny;
        for (int i = 0; i < n; i++)
            p.Text(PooledText.Number(SectorPrefix, i + 1), tiny, p.LabelColor, new RectangleF(cells.X + i * (cellW + cellGap), area.Y, cellW, headH), HAlign.Center, VAlign.Center, false);
        float y = area.Y + headH;
        if (_showAhead) { GridRow(p, v, f, DuelRole.Ahead, who, cells, y, rowH, cellW, cellGap, n); y += rowH + rowGap; }
        GridMine(p, f, who, cells, y, rowH, cellW, cellGap, n, v.Now);
        y += rowH + rowGap;
        if (_showBehind) GridRow(p, v, f, DuelRole.Behind, who, cells, y, rowH, cellW, cellGap, n);
    }

    private void GridRow(HudPainter p, HudView v, Telemetry.TelemetryFrame f, DuelRole role, RectangleF who, RectangleF cells, float y, float rowH, float cellW, float cellGap, int n)
    {
        float d = p.Density;
        var s = Of(role);
        var color = RoleColor(p, role);
        float tx = Tag(p, role, who.X, y + rowH / 2) + 6 * d;
        p.Text(Number(f, s.Car), p.SmallBold, p.P.Heading, new RectangleF(tx, y, Math.Max(0, who.Right - tx), rowH), HAlign.Left, VAlign.Center);
        for (int i = 0; i < n; i++)
        {
            var r = new RectangleF(cells.X + i * (cellW + cellGap), y, cellW, rowH);
            var delta = i < s.Sectors ? s.Sector[i] : DuelValue.Empty;
            var mine = i < _mine.Count ? _mine.Sector[i] : DuelValue.Empty;
            bool won = SectorWinner(delta) < 0;
            GridCell(p, r, delta.State == DuelState.None || mine.State == DuelState.None ? DuelValue.Empty : new DuelValue(mine.Value - delta.Value, delta.State), won ? color : null, v.Now);
        }
    }

    private void GridMine(HudPainter p, Telemetry.TelemetryFrame f, RectangleF who, RectangleF cells, float y, float rowH, float cellW, float cellGap, int n, double now)
    {
        float d = p.Density;
        p.Text(p.LabelText("You"), p.Label, p.P.AccentText, new RectangleF(who.X + 4 * d, y, Math.Max(0, who.Width - 4 * d), rowH), HAlign.Left, VAlign.Center, false);
        for (int i = 0; i < n; i++)
        {
            var r = new RectangleF(cells.X + i * (cellW + cellGap), y, cellW, rowH);
            var mine = i < _mine.Count ? _mine.Sector[i] : DuelValue.Empty;
            bool beatAll = mine.State != DuelState.None;
            int rivals = 0;
            foreach (var role in Roles)
            {
                if (!Shown(role)) continue;
                var s = Of(role);
                var delta = i < s.Sectors ? s.Sector[i] : DuelValue.Empty;
                if (delta.State == DuelState.None) continue;
                rivals++;
                if (SectorWinner(delta) <= 0) beatAll = false;
            }
            GridCell(p, r, mine, beatAll && rivals > 0 ? p.P.Accent : null, now);
        }
    }

    private void GridCell(HudPainter p, RectangleF r, DuelValue value, Color? lit, double now)
    {
        var tile = p.Solid(p.Raised(p.P.Dark ? 0.1 : 0.07), 220);
        if (value.State == DuelState.None)
        {
            p.Fill(r, HudPalette.Alpha(tile, 110));
            p.Text(RaceFormat.Missing, p.SmallBold, p.P.Faint, r, HAlign.Center, VAlign.Center, false);
            return;
        }
        bool ghost = value.State == DuelState.Ghost;
        if (lit is { } faint && ghost)
        {
            p.Fill(r, HudPalette.Alpha(faint, p.P.Dark ? 80 : 70));
            p.Text(Seconds(value.Value), p.SmallBold, HudPalette.Alpha(p.P.Heading, 200), r, HAlign.Center, VAlign.Center, false);
            return;
        }
        if (lit is { } c)
        {
            if (p.P.Dark && !p.ReducedGlow) p.Glow(r, c);
            p.Fill(r, c);
            p.Text(Seconds(value.Value), p.SmallBold, HudPalette.On(c), r, HAlign.Center, VAlign.Center, false);
            return;
        }
        p.Fill(r, ghost ? HudPalette.Alpha(tile, 100) : tile);
        if (value.State == DuelState.Live)
        {
            p.Outline(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), p.P.Accent, 1);
            int alpha = p.NoFlash ? 255 : (int)(150 + 105 * Math.Abs(Math.Sin(now * Math.PI)));
            p.Dot(r.Right - 4 * p.Density, r.Y + 4 * p.Density, 2 * p.Density, HudPalette.Alpha(p.P.AccentText, alpha));
        }
        p.Text(Seconds(value.Value), p.SmallBold, ghost ? HudPalette.Alpha(p.P.Heading, 120) : p.P.Heading, r, HAlign.Center, VAlign.Center, false);
    }

    private float FaceRowHeight(HudPainter p) => MathF.Ceiling(p.DisplaySize("0", 30f).Height + 8 * p.Density + p.LineHeight(p.Label) + 10 * p.Density);

    private void DrawFaceOff(HudPainter p, HudView v)
    {
        var f = v.Frame;
        float d = p.Density, rowH = FaceRowHeight(p), rowGap = 6 * d;
        if (ShownCount == 0)
        {
            DrawEmpty(p, v, "Face-off");
            return;
        }
        float content = rowH * ShownCount + rowGap * (ShownCount - 1);
        p.NeedWidth(320 * d);
        p.NeedBelow(p.HeaderBody(), content);
        var area = p.Header("Face-off", LapOf(v) ?? WithinText(v), null, content);
        float y = area.Y;
        bool first = true;
        Span<RectangleF> parts = stackalloc RectangleF[3];
        Span<float> sizes = stackalloc float[3];
        foreach (var role in Roles)
        {
            if (!Shown(role)) continue;
            var s = Of(role);
            var row = new RectangleF(area.X, y, area.Width, rowH);
            float sideW = Math.Max(70 * d, row.Width * 0.3f);
            sizes[0] = sideW;
            sizes[1] = 0;
            sizes[2] = sideW;
            Place(p, v, "headtohead.faceoff", row, true, 6 * d, FaceParts, sizes, parts, first);
            first = false;
            p.Fill(row, HudPalette.Alpha(p.P.Text, p.P.Dark ? 10 : 14));
            FaceSide(p, parts[0], Number(f, f.PlayerCarIdx), PooledText.Concat("P", Position(f, f.PlayerCarIdx), " · you"), p.P.Accent, p.P.AccentText);
            FaceSide(p, parts[2], Number(f, s.Car), PooledText.Concat("P", Position(f, s.Car), role == DuelRole.Ahead ? " · ahead" : " · behind"), RoleColor(p, role), RoleColor(p, role));
            var mid = parts[1];
            string gap = GapText(role, s.Gap);
            const float gapPx = 24f;
            float gh = p.DisplaySize("0", gapPx).Height, lh = p.LineHeight(p.Small);
            float block = gh + 4 * d + lh, top = mid.Y + (mid.Height - block) / 2;
            p.Display(gap, gapPx, p.P.Heading, new RectangleF(mid.X, top, mid.Width, gh), HAlign.Center, VAlign.Bottom);
            DuelRuns(p, s, role, null, false);
            float rw = RunsWidth(p);
            DrawRuns(p, new RectangleF(mid.X + Math.Max(0, (mid.Width - rw) / 2), top + gh + 4 * d, Math.Min(mid.Width, rw + 4 * d), lh));
            y += rowH + rowGap;
        }
    }

    private void FaceSide(HudPainter p, RectangleF r, string number, string sub, Color bar, Color ink)
    {
        float d = p.Density;
        float px = 30f, nh = p.DisplaySize("0", px).Height, lh = p.LineHeight(p.Label);
        float nw = p.DisplaySize(number, px).Width;
        if (nw > r.Width - 12 * d && nw > 0) { px *= (r.Width - 12 * d) / nw; nh = p.DisplaySize("0", px).Height; }
        float block = nh + 4 * d + lh, top = r.Y + (r.Height - block) / 2;
        p.Fill(new RectangleF(r.X, r.Y, r.Width, 3 * d), bar);
        p.Display(number, px, ink, new RectangleF(r.X, top, r.Width, nh), HAlign.Center, VAlign.Bottom);
        p.Text(p.LabelText(sub), p.Label, p.P.Muted, new RectangleF(r.X, top + nh + 4 * d, r.Width, lh), HAlign.Center, VAlign.Center);
    }
}
