using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Core.SimRacing.Race;
using Core.SimRacing.Telemetry;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal static class ElementDraw
{
    public static string Num(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);

    public static void Row(HudPainter p, RectangleF r, string left, string right, Color leftColor, Color rightColor, float share = 0.58f)
    {
        float px = MathF.Max(6, MathF.Min(18, MathF.Round(r.Height * share * 2) / 2));
        var font = p.Font(px, true);
        float need = p.Measure(left, font) + p.Measure(right, font) + 10;
        if (need > r.Width && r.Width > 0)
        {
            float size = MathF.Max(6, MathF.Floor(px * r.Width / need * 2) / 2);
            font = p.Font(size, true);
            if (p.Measure(left, font) + p.Measure(right, font) + 10 > r.Width) right = "";
        }
        float rw = right.Length == 0 ? 0 : p.Measure(right, font) + 4;
        p.Text(left, font, leftColor, RectangleF.FromLTRB(r.Left, r.Top, r.Right - rw - 6, r.Bottom), HAlign.Left);
        p.Text(right, font, rightColor, r, HAlign.Right, ellipsis: false);
    }

    public static void Chip(HudPainter p, RectangleF r, string label, string value, Color tone)
    {
        p.Fill(r, p.Raised(0.08), 4);
        float lh = r.Height * 0.38f;
        p.Text(label, HudElements.Fit(p, new RectangleF(r.X, r.Y + 1, r.Width, lh), 0.8f, true, 11), p.LabelColor, new RectangleF(r.X, r.Y + 1, r.Width, lh), HAlign.Center);
        var low = RectangleF.FromLTRB(r.Left, r.Top + lh, r.Right, r.Bottom - 1);
        p.Text(value, HudElements.Fit(p, low, 0.75f, true, 18), tone, low, HAlign.Center);
    }

    public static (int Car, double Gap)? Near(HudView v, bool ahead)
    {
        var f = v.Frame;
        if (f.PlayerCarIdx < 0) return null;
        var rows = FieldOrder.Relative(f, 1, 1, true, profile: v.Race.Profile);
        int me = rows.FindIndex(r => r.IsPlayer), at = ahead ? me - 1 : me + 1;
        return me >= 0 && at >= 0 && at < rows.Count && rows[at].Gap is { } g ? (rows[at].CarIdx, Math.Abs(g)) : null;
    }

    public static Color ClassColor(HudPainter p, TelemetryFrame f, int car) => p.ClassColor(f.Session, FieldOrder.ClassOf(f, car));

    public static RectangleF Head(HudPainter p, RectangleF box, string title, string? right, Color mark)
    {
        float h = Math.Clamp(box.Height * 0.18f, 14, 20);
        if (box.Height - h < 30) return box;
        var r = new RectangleF(box.X, box.Y, box.Width, h);
        p.Fill(new RectangleF(r.X + 2, r.Y + h * 0.22f, 3, h * 0.56f), mark, 1.5f);
        var font = p.Font(MathF.Max(7, h * 0.55f), true);
        p.Text(title, font, p.LabelColor, RectangleF.FromLTRB(r.Left + 10, r.Top, r.Right, r.Bottom), HAlign.Left, ellipsis: false);
        if (right is { Length: > 0 }) p.Text(right, font, mark, RectangleF.FromLTRB(r.Left + 10 + p.Measure(title, font) + 8, r.Top, r.Right - 2, r.Bottom), HAlign.Right);
        p.Line(box.Left, r.Bottom + 1.5f, box.Right, r.Bottom + 1.5f, p.Raised(0.12), 1);
        return RectangleF.FromLTRB(box.Left, r.Bottom + 4, box.Right, box.Bottom);
    }

    public static float Number(HudPainter p, TelemetryFrame f, int car, RectangleF row, float x, bool you)
    {
        if (!f.Session.ByCar.TryGetValue(car, out var d) || d.CarNumber.Length == 0) return x;
        string text = "#" + d.CarNumber;
        var font = p.Font(MathF.Max(7, row.Height * 0.42f), true);
        float w = p.Measure("#000", font) + 6;
        var chip = new RectangleF(x, row.Y + row.Height * 0.18f, w, row.Height * 0.64f);
        p.Fill(chip, you ? HudPalette.Alpha(p.P.PlayerText, 40) : p.Raised(0.1), 3);
        p.Text(text, font, you ? p.P.PlayerText : p.P.Text, chip, HAlign.Center, ellipsis: false);
        return chip.Right + 6;
    }

    public static void Waiting(HudPainter p, string text)
    {
        if (!p.IsPreview) return;
        var font = HudElements.Fit(p, p.Bounds, 0.36f, false, 13);
        for (float size = font.Size; size > 7 && p.Measure(text, font) > p.Bounds.Width - 8; size -= 0.5f) font = p.Font(size - 0.5f, false);
        p.Text(text, font, p.P.Muted, RectangleF.Inflate(p.Bounds, -4, 0), HAlign.Center);
    }
}

internal sealed class SectorsElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var laps = v.Race.Laps;
        int n = Math.Max(3, laps.SectorCount);
        var best = LapMath.BestSectors(laps.Laps, n);
        var current = laps.CurrentSectors;
        var bestLap = laps.Laps.Where(l => l.Clean && l.Sectors.Count == n).OrderBy(l => l.Time).FirstOrDefault();
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        float gap = 3, w = (box.Width - gap * (n - 1)) / n;
        for (int i = 0; i < n; i++)
        {
            var r = new RectangleF(box.X + i * (w + gap), box.Y, w, box.Height);
            double? t = i < current.Count ? current[i] : null;
            Color c = p.Raised(0.08);
            if (t is { } s)
            {
                if (best.Length > i && best[i] is { } b && s <= b) c = p.P.Fastest;
                else if (bestLap?.Sectors[i] is { } mine && s <= mine) c = p.P.Good;
                else c = p.P.Warn;
            }
            else if (i == laps.CurrentSector) c = p.Raised(0.18);
            p.Fill(r, c, 3);
            if (i == laps.CurrentSector && t is null) p.Fill(new RectangleF(r.X + 2, r.Bottom - 3, r.Width - 4, 2), p.P.Accent, 1);
            string show = v.Options.Choice("show");
            string text = t is not { } x || show == "names" ? "S" + (i + 1)
                : show == "delta" && bestLap?.Sectors[i] is { } ref0 ? (x - ref0 <= 0 ? "-" : "+") + ElementDraw.Num(Math.Abs(x - ref0), "0.00")
                : Num(x);
            p.Text(text, HudElements.Fit(p, r, 0.5f, true, 15), t is null ? p.P.Muted : HudPalette.On(c), r, HAlign.Center);
        }
    }

    private static string Num(double s) => ElementDraw.Num(s, s < 60 ? "0.00" : "0.0");
}

internal sealed partial class LapHistoryElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -6, -2);
        if (v.Options.Bool("head")) box = Head(p, box, v);
        int n = Math.Max(2, (int)(box.Height / Math.Max(10, v.Options.Int("row"))));
        var laps = v.Race.Laps.Laps;
        double? best = laps.Where(l => l.Clean).Select(l => (double?)l.Time).Min();
        float h = box.Height / n;
        var shown = laps.Skip(Math.Max(0, laps.Count - n)).Reverse().ToList();
        if (shown.Count == 0) { ElementDraw.Waiting(p, "Laps show here as you drive"); return; }
        for (int i = 0; i < shown.Count; i++)
        {
            var lap = shown[i];
            var r = new RectangleF(box.X, box.Y + i * h, box.Width, h);
            var font = HudElements.Fit(p, r, 0.58f, true, 16);
            string label = "L" + lap.Lap, time = RaceFormat.LapTime(lap.Time);
            string? gap = best is { } bb && lap.Clean ? lap.Time - bb <= 0 ? "best" : "+" + ElementDraw.Num(lap.Time - bb, "0.000") : null;
            float lw = p.Measure(label, font) + 6, tw = p.Measure(time, font) + 6, gw = gap is null ? 0 : p.Measure(gap, font) + 4;
            if (lw + tw + gw > r.Width) gap = null;
            if (lw + tw > r.Width) lw = 0;
            if (lw > 0) p.Text(label, font, p.LabelColor, new RectangleF(r.X, r.Y, lw, r.Height), HAlign.Left, ellipsis: false);
            var timeColor = !lap.Clean ? p.P.Muted : best is { } b && lap.Time <= b ? p.P.Fastest : p.P.Heading;
            p.Text(time, font, timeColor, RectangleF.FromLTRB(r.Left + lw, r.Top, r.Right, r.Bottom), HAlign.Left);
            if (gap is not null) p.Text(gap, font, gap == "best" ? p.P.Fastest : p.P.Danger, r, HAlign.Right, ellipsis: false);
        }
    }
}

internal sealed partial class LapHistoryElement
{
    private static RectangleF Head(HudPainter p, RectangleF box, HudView v)
    {
        var laps = v.Race.Laps.Laps;
        double? best = laps.Where(l => l.Clean).Select(l => (double?)l.Time).Min();
        return ElementDraw.Head(p, box, "LAP HISTORY", best is { } b ? RaceFormat.LapTime(b) : null, p.P.Fastest);
    }
}

internal sealed class SpreadElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var laps = v.Race.Laps.Laps.Where(l => l.Clean && !l.PitLap).ToList();
        var stats = LapMath.Stats(laps, 10);
        var box = RectangleF.Inflate(p.Bounds, -6, -3);
        if (stats is null && p.IsPreview)
        {
            laps = Sample();
            stats = LapMath.Stats(laps, 10);
        }
        if (stats is null) { ElementDraw.Waiting(p, "Needs a few clean laps"); return; }
        float top = box.Height * 0.48f;
        float w = box.Width / 3;
        (string, string, Color)[] cells = { ("BEST", RaceFormat.LapTime(stats.Best), p.P.Fastest), ("AVERAGE", RaceFormat.LapTime(stats.Average), p.P.Heading), ("SPREAD", "±" + ElementDraw.Num(stats.Spread, "0.00"), stats.Spread < 0.5 ? p.P.Good : stats.Spread < 1 ? p.P.Warn : p.P.Danger) };
        for (int i = 0; i < 3; i++)
        {
            var r = new RectangleF(box.X + i * w, box.Y, w, top);
            p.Text(cells[i].Item1, HudElements.Fit(p, r, 0.3f, true, 11), p.LabelColor, new RectangleF(r.X, r.Y, r.Width, r.Height * 0.4f), HAlign.Center);
            p.Text(cells[i].Item2, HudElements.Fit(p, r, 0.42f, true, 16), cells[i].Item3, RectangleF.FromLTRB(r.Left, r.Top + r.Height * 0.38f, r.Right, r.Bottom), HAlign.Center);
        }
        var strip = RectangleF.FromLTRB(box.Left, box.Top + top + 3, box.Right, box.Bottom);
        p.Fill(strip, p.Sunken(0.25), 3);
        double lo = stats.Best, hi = Math.Max(lo + 0.5, stats.Best + stats.Spread * 2.5);
        float cy = strip.Y + strip.Height / 2, rad = MathF.Max(2, MathF.Min(5, strip.Height * 0.22f));
        foreach (var lap in laps.Skip(Math.Max(0, laps.Count - 10)))
        {
            float x = strip.Left + 6 + (float)Math.Clamp((lap.Time - lo) / (hi - lo), 0, 1) * (strip.Width - 12);
            p.Dot(x, cy, rad, lap.Time <= stats.Best ? p.P.Fastest : p.P.Accent);
        }
    }

    private static List<LapRecord> Sample() =>
        new[] { 107.42, 107.18, 107.61, 107.35, 107.88, 107.29, 107.50 }
            .Select((t, i) => new LapRecord(i + 1, t, true, false, false, 0, null, Array.Empty<double?>())).ToList();
}

internal sealed class SessionElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -6, 0);
        var f = v.Frame;
        string show = v.Options.Choice("show");
        bool lapsOk = f.SessionLapsRemain is > 0 and < 10000, timeOk = f.SessionTimeRemain is < 1e6;
        bool useLaps = show == "laps" ? lapsOk : show == "time" ? false : lapsOk && !timeOk;
        string right = useLaps ? RaceFormat.Count(f.SessionLapsRemain!.Value, "lap") + " left"
            : timeOk ? RaceFormat.Clock(f.SessionTimeRemain) + " left" : RaceFormat.Missing;
        if (!v.Options.Bool("label"))
        {
            p.Fill(new RectangleF(p.Bounds.X + 2, p.Bounds.Y + p.Bounds.Height * 0.22f, 3, p.Bounds.Height * 0.56f), p.P.Accent, 1.5f);
            p.Text(right, HudElements.Fit(p, box, 0.5f, true, 18), p.P.Heading, box, HAlign.Center);
            return;
        }
        p.Fill(new RectangleF(p.Bounds.X + 2, p.Bounds.Y + p.Bounds.Height * 0.22f, 3, p.Bounds.Height * 0.56f), p.P.Accent, 1.5f);
        ElementDraw.Row(p, RectangleF.FromLTRB(box.Left + 6, box.Top, box.Right, box.Bottom), Caps(v.Race.SessionLabel), right, p.P.Heading, p.P.Text, 0.5f);
    }
}

internal sealed class ControlsElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var o = v.Options;
        var chips = new List<(string, string, Color)>();
        if (o.Bool("bias")) chips.Add(("BIAS", f.BrakeBias is { } b ? ElementDraw.Num(b, "0.0") : RaceFormat.Missing, p.P.Heading));
        if (o.Bool("tc")) chips.Add(("TC", f.TractionControl is { } t ? ElementDraw.Num(t, "0") : RaceFormat.Missing, p.P.Heading));
        if (o.Bool("abs")) chips.Add(("ABS", f.Abs is { } a ? ElementDraw.Num(a, "0") : RaceFormat.Missing, f.AbsActive == true ? p.P.Warn : p.P.Heading));
        if (o.Bool("map")) chips.Add(("MAP", f.EngineMap is { } m ? ElementDraw.Num(m, "0") : RaceFormat.Missing, p.P.Heading));
        if (chips.Count == 0) return;
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        float gap = 4, w = (box.Width - gap * (chips.Count - 1)) / chips.Count;
        for (int i = 0; i < chips.Count; i++)
            ElementDraw.Chip(p, new RectangleF(box.X + i * (w + gap), box.Y, w, box.Height), chips[i].Item1, chips[i].Item2, chips[i].Item3);
    }
}

internal sealed class ErsElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        float barH = MathF.Max(4, box.Height * 0.34f);
        var top = RectangleF.FromLTRB(box.Left, box.Top, box.Right, box.Bottom - barH - 3);
        string mode = f.DeployMode is { } d ? "MODE " + ElementDraw.Num(d, "0") : f.PushToPassCount is { } ptp ? "P2P " + ElementDraw.Num(ptp, "0") : "";
        ElementDraw.Row(p, top, "BATTERY " + (f.BatteryPct is { } b ? ElementDraw.Num(b * 100, "0") + "%" : RaceFormat.Missing), mode, p.P.Heading, f.PushToPassActive == true || f.DrsActive == true ? p.P.Good : p.P.Muted, 0.6f);
        p.Bar(RectangleF.FromLTRB(box.Left, box.Bottom - barH, box.Right, box.Bottom), f.BatteryPct ?? 0, f.BatteryPct is < 0.2 ? p.P.Danger : p.P.Slate);
    }
}

internal sealed class SidesElement : ElementWidget
{
    public override bool Animating => true;

    public override void Draw(HudPainter p, HudView v)
    {
        var s = v.Frame.Sides;
        bool left = s is CarSides.Left or CarSides.LeftRight or CarSides.TwoLeft, right = s is CarSides.Right or CarSides.LeftRight or CarSides.TwoRight;
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        float bw = MathF.Max(4, box.Width * 0.14f);
        p.Fill(new RectangleF(box.X, box.Y, bw, box.Height), left ? p.P.Danger : p.Raised(0.08), 3);
        p.Fill(new RectangleF(box.Right - bw, box.Y, bw, box.Height), right ? p.P.Danger : p.Raised(0.08), 3);
        float cw = MathF.Min(box.Width - bw * 4, box.Height * 0.45f), ch = cw * 1.9f;
        if (ch > box.Height) { ch = box.Height; cw = ch / 1.9f; }
        p.Fill(new RectangleF(box.X + (box.Width - cw) / 2, box.Y + (box.Height - ch) / 2, cw, ch), p.P.Accent, cw * 0.3f);
    }
}

internal sealed class StandingsElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        bool all = v.Options.Choice("classes") == "all", interval = v.Options.Choice("gap") == "interval";
        if (v.Options.Bool("head")) box = ElementDraw.Head(p, box, "STANDINGS", all ? "ALL CLASSES" : f.Session.ByCar.TryGetValue(f.PlayerCarIdx, out var d) ? d.ClassName : null, all ? p.P.Accent : ElementDraw.ClassColor(p, f, f.PlayerCarIdx));
        int n = Math.Max(3, (int)(box.Height / Math.Max(10, v.Options.Int("row"))));
        float h = box.Height / n;
        var mine = v.Race.StandingOf(f.PlayerCarIdx);
        int cls = FieldOrder.ClassOf(f, f.PlayerCarIdx);
        var rows = all ? v.Race.Standings.OrderBy(r => r.Position).ToList() : v.Race.Standings.Where(r => FieldOrder.ClassOf(f, r.CarIdx) == cls).OrderBy(r => r.ClassPosition).ToList();
        if (rows.Count == 0) { ElementDraw.Waiting(p, "Standings show once the session starts"); return; }
        var shown = rows.Take(n).ToList();
        if (mine is { } me && shown.All(r => r.CarIdx != me.CarIdx) && n > 1) shown[^1] = me;
        for (int i = 0; i < shown.Count; i++)
        {
            var row = shown[i];
            var r = new RectangleF(box.X, box.Y + i * h, box.Width, h);
            bool you = row.CarIdx == f.PlayerCarIdx;
            if (you) p.Fill(r, p.Solid(p.P.Player), 3);
            var font = HudElements.Fit(p, r, 0.56f, true, 16);
            p.Fill(new RectangleF(r.X, r.Y + 2, 3, r.Height - 4), ElementDraw.ClassColor(p, f, row.CarIdx), 1);
            float pw = p.Measure("00", font) + 4;
            int place = all ? row.Position : row.ClassPosition;
            var posColor = you ? p.P.PlayerText : row.ClassPosition == 1 ? p.P.Fastest : p.P.Muted;
            p.Text(place.ToString(CultureInfo.InvariantCulture), font, posColor, new RectangleF(r.X + 6, r.Y, pw, r.Height), HAlign.Right, ellipsis: false);
            float nx = v.Options.Bool("numbers") ? ElementDraw.Number(p, f, row.CarIdx, r, r.Left + pw + 12, you) : r.Left + pw + 12;
            double? gapValue = all ? interval ? row.Interval : row.GapToLeader : interval ? row.ClassInterval : row.GapToClassLeader;
            int down = all ? row.LapsDown : row.ClassLapsDown;
            string gap = place == 1 ? "Leader" : down > 0 ? "+" + down + "L" : gapValue is { } g ? "+" + ElementDraw.Num(g, "0.0") : "";
            float gw = p.Measure(gap, font) + 10;
            p.Text(RaceState.Name(f, row.CarIdx), font, you ? p.P.PlayerText : p.P.Heading, RectangleF.FromLTRB(nx, r.Top, r.Right - gw, r.Bottom), HAlign.Left);
            p.Text(gap, font, you ? p.P.PlayerText : p.P.Text, RectangleF.FromLTRB(r.Left, r.Top, r.Right - 4, r.Bottom), HAlign.Right, ellipsis: false);
        }
    }
}

internal sealed class StripElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        int n = Math.Max(3, (int)(box.Width / Math.Max(30, v.Options.Int("cell"))));
        int cls = FieldOrder.ClassOf(f, f.PlayerCarIdx);
        bool all = v.Options.Choice("classes") == "all";
        var rows = all ? v.Race.Standings.OrderBy(r => r.Position).ToList() : v.Race.Standings.Where(r => FieldOrder.ClassOf(f, r.CarIdx) == cls).OrderBy(r => r.ClassPosition).ToList();
        if (rows.Count == 0) { ElementDraw.Waiting(p, "Standings show once the session starts"); return; }
        int me = Math.Max(0, rows.FindIndex(r => r.CarIdx == f.PlayerCarIdx));
        int start = Math.Clamp(me - n / 2, 0, Math.Max(0, rows.Count - n));
        float gap = 3, w = (box.Width - gap * (n - 1)) / n;
        for (int i = 0; i < n && start + i < rows.Count; i++)
        {
            var row = rows[start + i];
            var r = new RectangleF(box.X + i * (w + gap), box.Y, w, box.Height);
            bool you = row.CarIdx == f.PlayerCarIdx;
            p.Fill(r, you ? p.Solid(p.P.Player) : p.Raised(0.06), 3);
            p.Fill(new RectangleF(r.X + 3, r.Bottom - 3, r.Width - 6, 2), ElementDraw.ClassColor(p, f, row.CarIdx), 1);
            var font = HudElements.Fit(p, r, 0.48f, true, 15);
            float pw = MathF.Min(r.Width * 0.3f, p.Measure("P00", font) + 6);
            p.Text("P" + (all ? row.Position : row.ClassPosition), font, you ? p.P.PlayerText : p.P.Muted, new RectangleF(r.X + 4, r.Y, pw, r.Height), HAlign.Left);
            string name = RaceState.Name(f, row.CarIdx);
            int space = name.LastIndexOf(' ');
            p.Text(space > 0 ? name[(space + 1)..] : name, font, you ? p.P.PlayerText : p.P.Heading, RectangleF.FromLTRB(r.Left + pw + 4, r.Top, r.Right - 3, r.Bottom), HAlign.Left);
        }
    }
}

internal sealed class BattleElement : ElementWidget
{
    private readonly double?[] _was = new double?[2];
    private readonly double[] _trend = new double[2];
    private double _at;

    public override void Draw(HudPainter p, HudView v)
    {
        var box = RectangleF.Inflate(p.Bounds, -6, -2);
        if (v.Options.Bool("head")) box = ElementDraw.Head(p, box, "HEAD TO HEAD", null, p.P.Accent);
        float h = box.Height / 2;
        bool step = v.Now - _at > 1;
        if (step) _at = v.Now;
        for (int i = 0; i < 2; i++)
        {
            var near = ElementDraw.Near(v, i == 0);
            var r = new RectangleF(box.X, box.Y + i * h, box.Width, h);
            var color = i == 0 ? p.P.Attack : p.P.Defend;
            p.Fill(new RectangleF(r.X - 4, r.Y + r.Height * 0.2f, 3, r.Height * 0.6f), color, 1);
            if (near is not { } n)
            {
                p.Text(i == 0 ? "No car ahead" : "No car behind", HudElements.Fit(p, r, 0.5f, false, 15), p.P.Muted, r, HAlign.Left);
                continue;
            }
            if (step)
            {
                if (_was[i] is { } before) _trend[i] = _trend[i] * 0.6 + (n.Gap - before) * 0.4;
                _was[i] = n.Gap;
            }
            bool still = Math.Abs(_trend[i]) < 0.02, good = i == 0 ? _trend[i] < 0 : _trend[i] > 0;
            var tone = still ? color : good ? p.P.Good : p.P.Danger;
            var row = r;
            if (v.Options.Bool("trend"))
            {
                var small = p.Font(MathF.Max(7, r.Height * 0.34f), true);
                string per = still ? "steady" : (_trend[i] > 0 ? "+" : "-") + ElementDraw.Num(Math.Abs(_trend[i]) * (v.Frame.LapBest ?? v.Frame.LapLast ?? 100), "0.0") + "/lap";
                float pw = p.Measure("+0.0/lap", small) + 6;
                var tr = RectangleF.FromLTRB(r.Right - pw, r.Top, r.Right, r.Bottom);
                p.Text(per, small, tone, tr, HAlign.Right, ellipsis: false);
                if (!still)
                {
                    float cx = tr.Left - 6, cy = r.Y + r.Height / 2, s = MathF.Min(5, r.Height * 0.18f);
                    bool up = _trend[i] > 0;
                    var pts = up ? new[] { new PointF(cx - s, cy + s * 0.6f), new PointF(cx + s, cy + s * 0.6f), new PointF(cx, cy - s * 0.8f) } : new[] { new PointF(cx - s, cy - s * 0.6f), new PointF(cx + s, cy - s * 0.6f), new PointF(cx, cy + s * 0.8f) };
                    p.G.FillPolygon(p.Brush(tone), pts);
                }
                row = RectangleF.FromLTRB(r.Left, r.Top, tr.Left - 14, r.Bottom);
            }
            ElementDraw.Row(p, row, RaceState.Name(v.Frame, n.Car), ElementDraw.Num(n.Gap, "0.0"), p.P.Heading, tone, 0.55f);
        }
    }
}

internal sealed class TrafficElement : ElementWidget
{
    private static (int Car, double Gap)? Faster(HudView v)
    {
        var f = v.Frame;
        if (f.PlayerCarIdx < 0 || !f.HasCarLapTimes) return null;
        double mine = f.CarBestLap[f.PlayerCarIdx];
        foreach (var row in FieldOrder.Relative(f, 0, 4, true, profile: v.Race.Profile))
        {
            if (row.IsPlayer || row.Gap is not { } g || Math.Abs(g) > 4) continue;
            double theirs = f.CarBestLap[row.CarIdx];
            if (mine > 0 && theirs > 0 && theirs < mine * 0.97) return (row.CarIdx, Math.Abs(g));
        }
        return null;
    }

    public override bool HasContent(HudView v) => Faster(v) is not null;

    public override void Draw(HudPainter p, HudView v)
    {
        if (Faster(v) is not { } car) { ElementDraw.Waiting(p, "Shows when a faster class closes in"); return; }
        var f = v.Frame;
        var cc = ElementDraw.ClassColor(p, f, car.Car);
        p.Fill(p.Bounds, p.Solid(HudPalette.Mix(p.PanelColor, cc, 0.3)), 4);
        p.Fill(new RectangleF(p.Bounds.X, p.Bounds.Y, 4, p.Bounds.Height), cc, 2);
        var r = RectangleF.Inflate(p.Bounds, -8, 0);
        float x = r.Left + 2;
        if (v.Options.Bool("cls") && f.Session.ByCar.TryGetValue(car.Car, out var d) && d.ClassName.Length > 0)
        {
            var small = p.Font(MathF.Max(7, r.Height * 0.36f), true);
            float w = p.Measure(d.ClassName, small) + 10;
            var chip = new RectangleF(x, r.Y + r.Height * 0.2f, w, r.Height * 0.6f);
            p.Fill(chip, cc, 3);
            p.Text(d.ClassName, small, HudPalette.On(cc), chip, HAlign.Center, ellipsis: false);
            x = chip.Right + 6;
        }
        x = ElementDraw.Number(p, f, car.Car, r, x, false);
        ElementDraw.Row(p, RectangleF.FromLTRB(x, r.Top, r.Right, r.Bottom), RaceState.Name(f, car.Car), ElementDraw.Num(car.Gap, "0.0") + " " + Units.S, p.P.Heading, p.P.Heading, 0.5f);
    }
}

internal sealed class IncidentsElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        int count = f.Incidents ?? 0;
        int? limit = f.Session.IncidentLimit;
        var box = RectangleF.Inflate(p.Bounds, -4, -2);
        var c = limit is { } l && count >= l * 0.75 ? p.P.Danger : count > 0 ? p.P.Warn : p.P.Heading;
        string text = f.Incidents is null ? RaceFormat.Missing : count + "x" + (limit is { } lim ? " / " + lim : "");
        float lh = box.Height * 0.32f;
        bool bar = v.Options.Bool("bar") && limit is > 0 && box.Height > 34;
        float bh = bar ? MathF.Max(3, box.Height * 0.1f) : 0;
        p.Text("INCIDENTS", HudElements.Fit(p, box, 0.24f, true, 11), p.LabelColor, new RectangleF(box.X, box.Y, box.Width, lh), HAlign.Center);
        ValueElement.Number(p, text, "", c, RectangleF.FromLTRB(box.Left, box.Top + lh, box.Right, box.Bottom - bh - (bar ? 3 : 0)), HAlign.Center, 0.85f);
        if (bar) p.Bar(RectangleF.FromLTRB(box.Left + 4, box.Bottom - bh, box.Right - 4, box.Bottom), Math.Clamp(count / (double)limit!.Value, 0, 1), c);
    }
}

internal sealed class AlertsElement : ElementWidget
{
    public override bool HasContent(HudView v) => v.Race.Alerts.Visible(v.Now).Count > 0;

    public override void Draw(HudPainter p, HudView v)
    {
        var alerts = v.Race.Alerts.Visible(v.Now);
        if (alerts.Count == 0) { ElementDraw.Waiting(p, "The latest alert shows here"); return; }
        var a = alerts[^1];
        var c = a.Level switch { AlertLevel.Critical => p.P.Danger, AlertLevel.Warning => p.P.Warn, AlertLevel.Good => p.P.Good, _ => p.P.Slate };
        p.Fill(p.Bounds, p.Solid(HudPalette.Mix(p.PanelColor, c, 0.25)), 4);
        p.Fill(new RectangleF(p.Bounds.X, p.Bounds.Y, 4, p.Bounds.Height), c, 2);
        var r = RectangleF.FromLTRB(p.Bounds.Left + 10, p.Bounds.Top, p.Bounds.Right - 6, p.Bounds.Bottom);
        p.Text(a.Title + (v.Options.Bool("detail") && a.Detail is { Length: > 0 } d ? " · " + d : ""), HudElements.Fit(p, r, 0.48f, true, 16), p.P.Heading, r, HAlign.Left);
    }
}

internal sealed class OvertakeElement : ElementWidget
{
    public override bool HasContent(HudView v) => v.Frame.Sides is not (CarSides.Off or CarSides.Clear);

    public override void Draw(HudPainter p, HudView v)
    {
        var s = v.Frame.Sides;
        string? text = s switch
        {
            CarSides.Left => "Car left",
            CarSides.Right => "Car right",
            CarSides.LeftRight => "Cars both sides",
            CarSides.TwoLeft => "Two cars left",
            CarSides.TwoRight => "Two cars right",
            _ => null,
        };
        if (text is null) { ElementDraw.Waiting(p, "Shows when a car is alongside"); return; }
        bool left = s is CarSides.Left or CarSides.LeftRight or CarSides.TwoLeft, right = s is CarSides.Right or CarSides.LeftRight or CarSides.TwoRight;
        if (v.Options.Choice("look") == "sides")
        {
            var b = p.Bounds;
            float aw = MathF.Min(b.Width * 0.3f, b.Height * 1.2f);
            Arrow(p, new RectangleF(b.X + 2, b.Y + 2, aw, b.Height - 4), true, left ? p.P.Danger : p.Raised(0.1));
            Arrow(p, new RectangleF(b.Right - aw - 2, b.Y + 2, aw, b.Height - 4), false, right ? p.P.Danger : p.Raised(0.1));
            var mid = RectangleF.FromLTRB(b.Left + aw + 6, b.Top, b.Right - aw - 6, b.Bottom);
            p.Text(Caps(text), HudElements.Fit(p, mid, 0.42f, true, 16), p.P.Heading, mid, HAlign.Center);
            return;
        }
        p.Fill(p.Bounds, p.P.Danger, 4);
        var on = HudPalette.On(p.P.Danger);
        float sw = MathF.Min(p.Bounds.Height * 0.6f, p.Bounds.Width * 0.12f);
        if (left) Arrow(p, new RectangleF(p.Bounds.X + 6, p.Bounds.Y + p.Bounds.Height * 0.25f, sw, p.Bounds.Height * 0.5f), true, on);
        if (right) Arrow(p, new RectangleF(p.Bounds.Right - 6 - sw, p.Bounds.Y + p.Bounds.Height * 0.25f, sw, p.Bounds.Height * 0.5f), false, on);
        var inner = RectangleF.Inflate(p.Bounds, -(sw + 10), 0);
        p.Text(Caps(text), HudElements.Fit(p, inner, 0.5f, true, 18), on, inner, HAlign.Center);
    }

    private static void Arrow(HudPainter p, RectangleF r, bool left, Color c)
    {
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        PointF[] pts = left
            ? new[] { new PointF(r.Left, r.Y + r.Height / 2), new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom) }
            : new[] { new PointF(r.Right, r.Y + r.Height / 2), new PointF(r.Left, r.Top), new PointF(r.Left, r.Bottom) };
        p.G.FillPolygon(p.Brush(c), pts);
        p.G.Restore(state);
    }
}

internal sealed class RejoinElement : ElementWidget
{
    private static bool Off(HudView v) => v.Frame.PlayerSurface is TrackSurface.OffTrack;

    public override bool HasContent(HudView v) => Off(v);

    public override void Draw(HudPainter p, HudView v)
    {
        if (!Off(v)) { ElementDraw.Waiting(p, "Shows while you're off track"); return; }
        var behind = ElementDraw.Near(v, false);
        double limit = v.Options.Number("wait");
        bool wait = behind is { } bh && bh.Gap < limit;
        var c = wait ? p.P.Danger : p.P.Good;
        p.Fill(p.Bounds, c, 4);
        string text = wait ? $"WAIT · CAR {ElementDraw.Num(behind!.Value.Gap, "0.0")} S" : "CLEAR TO REJOIN";
        float barH = p.Bounds.Height > 32 ? MathF.Max(3, p.Bounds.Height * 0.1f) : 0;
        var top = RectangleF.FromLTRB(p.Bounds.Left, p.Bounds.Top, p.Bounds.Right, p.Bounds.Bottom - barH - (barH > 0 ? 4 : 0));
        p.Text(text, HudElements.Fit(p, top, 0.45f, true, 18), HudPalette.On(c), top, HAlign.Center);
        if (barH > 0 && behind is { } car)
        {
            var track = RectangleF.FromLTRB(p.Bounds.Left + 8, p.Bounds.Bottom - barH - 4, p.Bounds.Right - 8, p.Bounds.Bottom - 4);
            p.Fill(track, HudPalette.Alpha(HudPalette.On(c), 50), barH / 2);
            p.Fill(new RectangleF(track.X, track.Y, track.Width * (float)Math.Clamp(car.Gap / (limit * 2), 0, 1), track.Height), HudPalette.On(c), barH / 2);
        }
    }
}

internal sealed class WindElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        var box = p.Bounds;
        float text = MathF.Min(18, box.Height * 0.22f);
        float size = MathF.Min(box.Width, box.Height - text) - 4;
        var ring = new RectangleF(box.X + (box.Width - size) / 2, box.Y + 2, size, size);
        var state = p.G.Save();
        p.G.SmoothingMode = SmoothingMode.AntiAlias;
        p.G.FillEllipse(p.Brush(p.Sunken(0.25)), ring);
        p.G.DrawEllipse(p.Pen(p.P.LineStrong, 1), ring);
        if (f.WindDir is { } dir)
        {
            double a = dir - (f.YawNorth ?? 0) + Math.PI;
            float cx = ring.X + size / 2, cy = ring.Y + size / 2, r = size * 0.38f;
            var tip = new PointF(cx + (float)(Math.Sin(a) * r), cy - (float)(Math.Cos(a) * r));
            var tail = new PointF(cx - (float)(Math.Sin(a) * r), cy + (float)(Math.Cos(a) * r));
            p.G.DrawLine(p.Pen(p.P.Accent, MathF.Max(2, size * 0.05f)), tail, tip);
            float hs = size * 0.14f;
            var l = new PointF(tip.X - (float)(Math.Sin(a - 0.5) * hs), tip.Y + (float)(Math.Cos(a - 0.5) * hs));
            var rr = new PointF(tip.X - (float)(Math.Sin(a + 0.5) * hs), tip.Y + (float)(Math.Cos(a + 0.5) * hs));
            p.G.FillPolygon(p.Brush(p.P.Accent), new[] { tip, l, rr });
        }
        p.G.Restore(state);
        var src = HudElements.Source("wind");
        p.Text(HudElements.Text(src, v, src.Get(v)) + " " + src.Unit!(v), p.Font(MathF.Max(7, text * 0.8f), true), p.P.Text, RectangleF.FromLTRB(box.Left, box.Bottom - text, box.Right, box.Bottom), HAlign.Center);
    }
}

internal sealed class WeatherElement : ElementWidget
{
    public override void Draw(HudPainter p, HudView v)
    {
        var f = v.Frame;
        string wet = f.TrackWetness switch { null => RaceFormat.Missing, <= 1 => "Dry", 2 => "Mostly dry", 3 => "Damp", 4 => "Light wet", 5 => "Wet", _ => "Very wet" };
        var t = HudElements.Source("trackTemp");
        var a = HudElements.Source("airTemp");
        var o = v.Options;
        var chips = new List<(string, string, Color)>();
        if (o.Bool("track")) chips.Add(("TRACK", HudElements.Text(t, v, t.Get(v)) + "°", p.P.Heading));
        if (o.Bool("air")) chips.Add(("AIR", HudElements.Text(a, v, a.Get(v)) + "°", p.P.Heading));
        if (o.Bool("surface")) chips.Add(("SURFACE", wet, f.TrackWetness is > 2 ? p.P.Slate : p.P.Heading));
        if (o.Bool("humidity"))
        {
            var hu = HudElements.Source("humidity");
            chips.Add(("HUMIDITY", HudElements.Text(hu, v, hu.Get(v)), p.P.Heading));
        }
        if (chips.Count == 0) return;
        var box = RectangleF.Inflate(p.Bounds, -2, -2);
        float gap = 4, w = (box.Width - gap * (chips.Count - 1)) / chips.Count;
        for (int i = 0; i < chips.Count; i++)
            ElementDraw.Chip(p, new RectangleF(box.X + i * (w + gap), box.Y, w, box.Height), chips[i].Item1, chips[i].Item2, chips[i].Item3);
    }
}
