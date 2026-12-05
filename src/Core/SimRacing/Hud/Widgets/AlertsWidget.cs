using System.Drawing;
using Core.SimRacing.Race;
using Units = Core.Services.CapsUnits;

namespace Core.SimRacing.Hud.Widgets;

internal sealed partial class AlertsWidget : HudWidget
{
    public const string Headline = "headline", Stripes = "stripes", Log = "log", Banner = "banner", Glow = "glow", Icons = "icons";
    private const double EntranceSeconds = 0.38, PulseSeconds = 3;

    public static IReadOnlyList<HudOption> Options { get; } = new[]
    {
        HudOption.Choice("style", "Style", Headline,
            new HudChoice(Headline, "Headline", "The most urgent alert large in its own color, the rest as tags under it, or stacked when there's room"),
            new HudChoice(Stripes, "Stripe stack", "One colored card per alert"),
            new HudChoice(Log, "Race log", "Lap and age; cleared alerts stay dimmed"),
            new HudChoice(Banner, "Edge banner", "One long thin strip: make the widget wide and low and place it along a screen edge"),
            new HudChoice(Glow, "Edge glow", "The widget's own edges glow in the alert color for warnings and critical alerts, with nothing in the middle. Size it to the screen or along an edge"),
            new HudChoice(Icons, "Icon stack", "Only icons in a row, each with how many times it came up")),
        HudOption.Int("max", "Alerts at once", 3, 1, 8),
        HudOption.Bool("repeats", "Repeat count", true, "×2, ×3 on an alert raised again while it still shows"),
        HudOption.Bool("timeBar", "Time left bar", true),
        HudOption.Set("urgent", "Always first", "", "These go before every other alert and push them off when there's no room", AlertChoices()),
        HudOption.Set("quiet", "Stay quiet", "", "These never take the top spot and are the first left out when there's no room", AlertChoices()),
        HudOption.Choice("flashSpeed", "Flash speed", "normal", new HudChoice("slow", "Slow"), new HudChoice("normal", "Normal"), new HudChoice("fast", "Fast")),
        HudOption.Color("flashColor", "Flash color", "Alerts that stay until they're dealt with flash in this color. Empty: their own color. Night mode keeps its one color"),
        ArriveChoice(),
    };

    private double _flashPeriod = 1.4;
    private Color? _flashColor;

    private static HudChoice[] AlertChoices()
    {
        var list = new List<HudChoice>();
        foreach (var (_, title, _, ids) in AlertCatalog.Groups)
            foreach (var id in ids)
                if (AlertCatalog.Find(id) is { } def) list.Add(new HudChoice(def.Id, def.Title, null, title));
        return list.ToArray();
    }

    internal static int PriorityOf(string id, IReadOnlyList<string> urgent, IReadOnlyList<string> quiet)
    {
        for (int i = 0; i < urgent.Count; i++) if (urgent[i] == id) return 0;
        for (int i = 0; i < quiet.Count; i++) if (quiet[i] == id) return 2;
        return 1;
    }

    private float _fade = 1, _bar = TimeBar;
    private bool _repeatCount = true, _timeLeft = true;
    private readonly List<HudAlert> _rows = new(), _merged = new();
    private readonly List<int> _repeats = new();

    public override bool HasContent(HudView v) => v.Race.Alerts.Visible(v.Now).Count > 0;

    public override void Draw(HudPainter p, HudView v)
    {
        var list = Merge(v.Race.Alerts.Visible(v.Now));
        Prioritize(v.Options.Columns("urgent"), v.Options.Columns("quiet"));
        int max = v.Options.Int("max");
        string style = v.Options.Choice("style");
        _repeatCount = v.Options.Bool("repeats");
        _flashPeriod = v.Options.Choice("flashSpeed") switch { "slow" => 2.2, "fast" => 0.8, _ => 1.4 };
        _flashColor = v.Options.ColorOf("flashColor");
        _timeLeft = v.Options.Bool("timeBar");
        TrackArrival(v, list);
        _bar = _timeLeft ? TimeBar : 0;
        float pad = 6 * p.Density;
        if (style is Banner or Glow or Icons)
        {
            _fade = 1;
            if (style == Banner) DrawBanner(p, v, list, max);
            else if (style == Glow) DrawGlow(p, v, list);
            else DrawIcons(p, v, list, max);
            _fade = 1;
            return;
        }
        if (p.Terminal)
        {
            p.Need(p.Bounds.Width, TerminalHeight(p, max) + pad * 2);
            if (list.Count == 0 && !p.IsPreview) return;
            var box = p.Bounds.Inflated(-pad, -pad);
            float h = DrawTerminal(p, v, box, list, max, true);
            p.Panel(new RectangleF(0, 0, p.Bounds.Width, Math.Min(p.Bounds.Height, h + pad * 2)));
            DrawTerminal(p, v, box, list, max, false);
            _fade = 1;
            return;
        }
        float natural = style switch
        {
            Stripes => StripeRowHeight(p) * max + 5 * p.Density * (max - 1),
            Log => LogRowHeight(p, true) * (max + 1) + 4 * p.Density,
            _ => HeroHeight(p, true) + _bar * p.Density + (max > 1 ? ChipRowHeight(p) : 0),
        };
        p.Need(p.Bounds.Width, natural + pad * 2);
        if (list.Count == 0 && !p.IsPreview) return;
        var area = p.Bounds.Inflated(-pad, -pad);
        _fade = 1;
        float used = style switch
        {
            Stripes => list.Count == 0 ? StripesQuiet(p, v, area, true) : DrawStripes(p, v, area, list, max, true),
            Log => list.Count == 0 ? LogQuiet(p, v, area, true) : DrawLog(p, v, area, list, max, true),
            _ => list.Count == 0 ? HeadlineQuiet(p, v, area, true) : DrawHeadline(p, v, area, list, max, true),
        };
        p.Panel(new RectangleF(0, 0, p.Bounds.Width, Math.Min(p.Bounds.Height, used + pad * 2)));
        _fade = 1;
        switch (style)
        {
            case Stripes:
                if (list.Count == 0) StripesQuiet(p, v, area, false); else DrawStripes(p, v, area, list, max, false);
                break;
            case Log:
                if (list.Count == 0) LogQuiet(p, v, area, false); else DrawLog(p, v, area, list, max, false);
                break;
            default:
                if (list.Count == 0) HeadlineQuiet(p, v, area, false); else DrawHeadline(p, v, area, list, max, false);
                break;
        }
        _fade = 1;
    }

    private static float TerminalHeader(HudPainter p) => p.LineHeight(p.Small) + 6 * p.Density;

    private static float TerminalBlock(HudPainter p) => p.LineHeight(p.Font(14f, true)) + 12 * p.Density;

    private static float TerminalLine(HudPainter p) => p.LineHeight(p.Font(12.5f, false)) + 4 * p.Density;

    private static float TerminalHeight(HudPainter p, int max) =>
        TerminalHeader(p) + TerminalBlock(p) + 4 * p.Density + TerminalLine(p) * Math.Max(0, max - 1);

    private string TerminalText(HudAlert a)
    {
        string text = a.Detail is { Length: > 0 } detail ? PooledText.Concat(a.Title, " · ", detail) : a.Title;
        return Repeats(a) is { } times ? PooledText.Concat(text, " ", times) : text;
    }

    private static Font Fit(HudPainter p, string text, float px, bool bold, float width)
    {
        var font = p.Font(px, bold);
        while (px > 9f && p.Measure(text, font) > width)
        {
            px -= 0.5f;
            font = p.Font(px, bold);
        }
        return font;
    }

    private float DrawTerminal(HudPainter p, HudView v, RectangleF area, IReadOnlyList<HudAlert> list, int max, bool measure)
    {
        float d = p.Density, headH = TerminalHeader(p), blockH = TerminalBlock(p), lineH = TerminalLine(p);
        int lines = 0;
        float y = area.Y + headH + blockH + 4 * d;
        for (int i = 1; i < list.Count && i < max && y + lineH <= area.Bottom + 0.5f; i++, y += lineH) lines++;
        float used = Math.Min(area.Height, headH + blockH + (lines > 0 ? 4 * d + lines * lineH : 0));
        if (measure) return used;
        var head = new RectangleF(area.X, area.Y, area.Width, headH - 6 * d);
        p.Text("Alerts", p.Small, p.P.Muted, head, HAlign.Left, VAlign.Center, false);
        if (list.Count > 0)
            p.Text(PooledText.Number("", list.Count, " ACTIVE"), p.Font(11f, true), Level(p, list[0]).Edge, head, HAlign.Right, VAlign.Center, false);
        var block = new RectangleF(area.X, area.Y + headH, area.Width, Math.Min(blockH, area.Bottom - area.Y - headH));
        var bold = p.Font(14f, true);
        if (list.Count == 0)
        {
            p.Outline(block, p.P.LineStrong);
            bool cursor = p.NoFlash || (long)(v.Now * 2) % 2 == 0;
            p.Text(cursor ? "> all clear_" : "> all clear", bold, p.P.Faint, block.Inflated(-8 * d, 0), HAlign.Left, VAlign.Center, false);
            return used;
        }
        var top = list[0];
        var edge = Level(p, top).Edge;
        _fade = Entrance(p, v, top) * (top.Sticky ? Pulse(p, v, top) : 1);
        if (_timeLeft && Remaining(v, top) is { } left)
        {
            p.Fill(block, F(HudPalette.Alpha(edge, 120)));
            p.Fill(new RectangleF(block.X, block.Y, block.Width * (float)left, block.Height), F(edge));
        }
        else p.Fill(block, F(edge));
        var ink = HudPalette.Alpha(p.PanelColor, 255);
        string topText = TerminalText(top);
        var inner = block.Inflated(-8 * d, 0);
        p.Text(topText, Fit(p, topText, 14f, true, inner.Width), F(ink), inner, HAlign.Left, VAlign.Center);
        y = block.Bottom + 4 * d;
        for (int i = 1; i <= lines; i++, y += lineH)
        {
            _fade = Entrance(p, v, list[i]);
            string text = TerminalText(list[i]);
            var c = Level(p, list[i]).Edge;
            float mark = 8 * d, tx = area.X + mark + 8 * d;
            p.Fill(new RectangleF(area.X, y + (lineH - lineH * 0.7f) / 2, mark, lineH * 0.7f), F(c));
            p.Text(text, Fit(p, text, 12.5f, false, area.Right - tx), F(c), new RectangleF(tx, y, area.Right - tx, lineH), HAlign.Left, VAlign.Center);
        }
        _fade = 1;
        return used;
    }

    private List<HudAlert> Merge(IReadOnlyList<HudAlert> list)
    {
        _merged.Clear();
        _repeats.Clear();
        for (int i = 0; i < list.Count; i++)
        {
            int at = IndexOf(_merged, list[i].Id);
            if (at >= 0) _repeats[at]++;
            else
            {
                _merged.Add(list[i]);
                _repeats.Add(1);
            }
        }
        return _merged;
    }

    private void Prioritize(IReadOnlyList<string> urgent, IReadOnlyList<string> quiet)
    {
        if (urgent.Count == 0 && quiet.Count == 0) return;
        for (int i = 1; i < _merged.Count; i++)
        {
            var a = _merged[i];
            int n = _repeats[i], rank = PriorityOf(a.Id, urgent, quiet), j = i - 1;
            while (j >= 0 && PriorityOf(_merged[j].Id, urgent, quiet) > rank)
            {
                _merged[j + 1] = _merged[j];
                _repeats[j + 1] = _repeats[j];
                j--;
            }
            _merged[j + 1] = a;
            _repeats[j + 1] = n;
        }
    }

    private static int IndexOf(List<HudAlert> list, string id)
    {
        for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return i;
        return -1;
    }

    private string? Repeats(HudAlert a)
    {
        int at = _merged.IndexOf(a);
        return _repeatCount && at >= 0 && _repeats[at] > 1 ? PooledText.Number("×", _repeats[at]) : null;
    }

    private static double TintOf(HudPainter p, AlertLevel level) => p.P.Night ? 0.1 : level switch
    {
        AlertLevel.Critical => 0.3,
        AlertLevel.Warning => 0.24,
        _ => 0.16,
    };

    private (Color Edge, Color Text) Level(HudPainter p, HudAlert a) => a.Sticky && !p.P.Night && _flashColor is { } flash ? (flash, p.P.Heading) : a.Id switch
    {
        "flag.blue" => (HudPalette.FlagBlue, p.P.Text),
        "flag.yellow" => (HudPalette.FlagYellow, p.P.WarnText),
        "flag.white" => (HudPalette.FlagWhite, p.P.Heading),
        "flag.penalty" => (HudPalette.FlagRed, p.P.DangerText),
        "incident.new" or "lap.unclean" => (p.P.Warn, p.P.WarnText),
        "traffic.faster" => (p.P.Lapping, p.P.Text),
        "traffic.slower" => (p.P.Lapped, p.P.Text),
        "position.change" or "pace.drop" => (p.P.Slate, p.P.Text),
        "weather.wet" or "weather.trend" => (p.P.ClutchInput, p.P.Text),
        _ => Level(p, a.Level),
    };

    private static (Color Edge, Color Text) Level(HudPainter p, AlertLevel level) => level switch
    {
        AlertLevel.Critical => (p.P.Danger, p.P.DangerText),
        AlertLevel.Warning => (p.P.Warn, p.P.WarnText),
        AlertLevel.Good => (p.P.Good, p.P.GoodText),
        _ => (p.P.Accent, p.P.Text),
    };

    private Color F(Color c) => _fade >= 0.999f ? c : HudPalette.Alpha(c, (int)Math.Round(c.A * _fade));

    private static float Entrance(HudPainter p, HudView v, HudAlert a)
    {
        if (p.ReducedMotion) return 1;
        double x = Math.Clamp((v.Now - a.RaisedAt) / EntranceSeconds, 0, 1);
        return (float)(1 - Math.Pow(1 - x, 3));
    }

    private static double? Remaining(HudView v, HudAlert a)
    {
        if (a.Sticky) return null;
        double duration = v.Race.Alerts.ChoiceFor(a.Id).Duration;
        return duration > 0 ? Math.Clamp(1 - (v.Now - a.RaisedAt) / duration, 0, 1) : null;
    }

    private static float Wave(HudPainter p, HudView v, double period, double delay = 0) =>
        p.NoFlash ? 1 : (float)(0.5 - 0.5 * Math.Cos((v.Now - delay) * Math.PI * 2 / period));

    private float Pulse(HudPainter p, HudView v, HudAlert a) =>
        p.NoFlash || v.Now - a.RaisedAt > PulseSeconds || v.Now < a.RaisedAt ? 1
        : p.P.Night ? 0.7f + 0.3f * (1 - Wave(p, v, _flashPeriod, a.RaisedAt)) : 0.45f + 0.55f * (1 - Wave(p, v, _flashPeriod, a.RaisedAt));

    private static float Round(HudPainter p, float r) => p.Look.Corner > 0 ? r * p.Density : 0;

    private static Color Tint(HudPainter p, Color c, double amount) => p.Solid(HudPalette.Mix(p.PanelColor, c, amount));

    private Font DetailFont(HudPainter p) => p.Font(13f, false);

    private static float CapHeight(HudPainter p, float px) => p.DisplaySize("H", px).Height;

    private float HeroHeight(HudPainter p, bool detail)
    {
        float d = p.Density;
        float text = CapHeight(p, 26f) + (detail ? 7 * d + p.LineHeight(DetailFont(p)) : 0);
        return 10 * d + Math.Max(30 * d, text) + 12 * d;
    }

    private const float TimeBar = 3;

    private static float ChipRowHeight(HudPainter p) => 34 * p.Density;

    private float CardHeight(HudPainter p, HudAlert a) =>
        12 * p.Density + p.LineHeight(p.Font(15f, true)) + (a.Detail is { Length: > 0 } ? p.LineHeight(p.Font(12f, false)) : 0);

    private static readonly string[] HeadlineParts = { "top", "others" };

    private float StackHeight(HudPainter p, IReadOnlyList<HudAlert> list, int max, float room)
    {
        float d = p.Density, h = 6 * d;
        int n = 0;
        for (int i = 1; i < list.Count && i < max; i++)
        {
            float c = CardHeight(p, list[i]) + (n > 0 ? 5 * d : 0);
            if (h + c > room) break;
            h += c;
            n++;
        }
        return n >= 2 || n == list.Count - 1 && n > 0 ? h : 0;
    }

    private void Stripe(HudPainter p, RectangleF r, Color edge, float width, float alpha = 1)
    {
        var s = new RectangleF(r.X, r.Y, width, r.Height);
        var c = F(HudPalette.Alpha(edge, (int)(255 * alpha)));
        if (p.P.Dark && !p.ReducedGlow) p.Fill(new RectangleF(s.X, s.Y, s.Width + 3 * p.Density, s.Height), F(HudPalette.Alpha(edge, (int)(60 * alpha))));
        p.Fill(s, c);
    }

    private void CardBack(HudPainter p, RectangleF r, Color edge, AlertLevel level, float radius)
    {
        p.Fill(r, F(Tint(p, edge, TintOf(p, level) * 0.5)), radius);
        var state = p.ClipEnds(r, radius, true, true);
        p.Gradient(new RectangleF(r.X, r.Y, r.Width * 0.7f, r.Height), F(HudPalette.Alpha(edge, p.P.Night ? 30 : 70)), F(HudPalette.Alpha(edge, 0)));
        p.Unclip(state);
    }

    private float DrawHeadline(HudPainter p, HudView v, RectangleF area, IReadOnlyList<HudAlert> list, int max, bool measure)
    {
        float d = p.Density;
        var top = list[0];
        bool detail = top.Detail is { Length: > 0 } && area.Height >= HeroHeight(p, true) + _bar * d;
        float heroH = Math.Min(area.Height, HeroHeight(p, detail) + _bar * d);
        float stack = list.Count > 1 && max > 1 ? StackHeight(p, list, max, area.Height - heroH) : 0;
        bool chips = stack <= 0 && list.Count > 1 && max > 1 && area.Height >= heroH + ChipRowHeight(p);
        float othersH = stack > 0 ? stack : chips ? ChipRowHeight(p) : 0;
        float used = heroH + othersH;
        if (measure) return used;
        var hero = new RectangleF(area.X, area.Y, area.Width, heroH);
        var others = RectangleF.Empty;
        if (othersH > 0)
        {
            Span<RectangleF> boxes = stackalloc RectangleF[2];
            p.Arrange(v, "alerts.headline", new RectangleF(area.X, area.Y, area.Width, used), false, 0, HeadlineParts, stackalloc float[] { heroH, othersH }, boxes);
            hero = boxes[0];
            others = boxes[1];
        }
        var (edge, _) = Level(p, top);
        _fade = Entrance(p, v, top);
        float radius = Round(p, 6);
        var card = new RectangleF(hero.X, hero.Y, hero.Width, hero.Height - _bar * d);
        var arrived = Arrive(p, v, top, hero);
        CardBack(p, card, edge, top.Level, radius);
        var clip = p.ClipEnds(card, radius, true, true);
        Stripe(p, card, edge, 6 * d, top.Sticky ? Pulse(p, v, top) : 1);
        p.Unclip(clip);
        if (_timeLeft)
        {
            var bar = new RectangleF(hero.X, card.Bottom, hero.Width, _bar * d);
            p.Fill(bar, F(HudPalette.Alpha(p.P.Heading, 18)));
            if (Remaining(v, top) is { } left) p.Fill(new RectangleF(bar.X, bar.Y, bar.Width * (float)left, bar.Height), F(edge));
            else p.Fill(bar, F(HudPalette.Alpha(edge, 150)));
        }
        if (p.P.Night) p.Outline(new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1, card.Height - 1), F(HudPalette.Alpha(edge, 200)), 1, radius);
        float x = card.X + 6 * d + 12 * d, w = Math.Max(0, card.Right - 12 * d - x);
        if (Repeats(top) is { } times)
        {
            var size = p.DisplaySize(times, 26f);
            if (w - size.Width - 10 * d >= 80 * d)
            {
                p.Display(times, 26f, F(Level(p, top).Text), new RectangleF(card.Right - 12 * d - size.Width - 1, card.Y, size.Width + 1, card.Height), HAlign.Right, VAlign.Center);
                w -= size.Width + 10 * d;
            }
        }
        float cap = CapHeight(p, 26f), detailH = detail ? 7 * d + p.LineHeight(DetailFont(p)) : 0;
        float y = card.Y + (card.Height - cap - detailH) / 2;
        float px = 26f;
        while (px > 18f && p.DisplaySize(top.Title, px).Width > w) px -= 2f;
        if (p.DisplaySize(top.Title, px).Width <= w) p.Display(top.Title, px, F(p.P.Heading), new RectangleF(x, y, w, cap), HAlign.Left, VAlign.Center);
        else p.Text(top.Title, p.Big, F(p.P.Heading), new RectangleF(x, y - 4 * d, w, cap + 8 * d), HAlign.Left, VAlign.Center);
        if (detail) p.Text(top.Detail!, DetailFont(p), F(p.P.Muted), new RectangleF(x, y + cap + 4 * d, w, p.LineHeight(DetailFont(p))), HAlign.Left, VAlign.Top);
        Arrived(p, arrived);
        if (stack > 0) DrawStack(p, v, others, list, max);
        else if (chips) DrawTags(p, v, others, list, max);
        _fade = 1;
        return used;
    }

    private void DrawTags(HudPainter p, HudView v, RectangleF r, IReadOnlyList<HudAlert> list, int max)
    {
        float d = p.Density;
        var chipFont = p.Font(11.5f, true);
        float cx = r.X, ch = 22 * d, cy = r.Y + (r.Height - ch) / 2;
        for (int i = 1; i < list.Count && i < max; i++)
        {
            var a = list[i];
            string title = Repeats(a) is { } more ? PooledText.Concat(a.Title, " ", more) : a.Title;
            float cw = 9 * d + 6 * d + 6 * d + p.Measure(title, chipFont) + 9 * d;
            if (cx + cw > r.Right + 0.5f) break;
            var (c, _) = Level(p, a);
            _fade = Entrance(p, v, a);
            var arrived = Arrive(p, v, a, new RectangleF(cx, cy, cw, ch));
            p.Fill(new RectangleF(cx, cy, cw, ch), F(HudPalette.Alpha(c, p.P.Dark ? 46 : 38)), Round(p, 5));
            p.Dot(cx + 9 * d + 3 * d, cy + ch / 2, 3 * d, F(c));
            p.Text(title, chipFont, F(HudPalette.Mix(c, p.P.Heading, 0.45)), new RectangleF(cx + 9 * d + 6 * d + 6 * d, cy, cw - 21 * d, ch), HAlign.Left, VAlign.Center, false);
            Arrived(p, arrived);
            cx += cw + 5 * d;
        }
        _fade = 1;
    }

    private void DrawStack(HudPainter p, HudView v, RectangleF r, IReadOnlyList<HudAlert> list, int max)
    {
        float d = p.Density, y = r.Y + 6 * d;
        var titleFont = p.Font(15f, true);
        var detailFont = p.Font(12f, false);
        for (int i = 1; i < list.Count && i < max; i++)
        {
            var a = list[i];
            float h = CardHeight(p, a);
            if (y + h > r.Bottom + 1) break;
            var card = new RectangleF(r.X, y, r.Width, h);
            var (edge, text) = Level(p, a);
            _fade = Entrance(p, v, a);
            var arrived = Arrive(p, v, a, card);
            float radius = Round(p, 6);
            p.Fill(card, F(p.Solid(p.Raised(p.P.Dark ? 0.035 : 0.03))), radius);
            var clip = p.ClipEnds(card, radius, true, true);
            Stripe(p, card, edge, 4 * d, a.Sticky ? Pulse(p, v, a) : 1);
            p.Unclip(clip);
            float x = card.X + 4 * d + 10 * d, right = card.Right - 10 * d;
            if (Repeats(a) is { } times)
            {
                float tw = p.Measure(times, p.Bold) + 2;
                p.Text(times, p.Bold, F(text), new RectangleF(right - tw, card.Y, tw, h), HAlign.Right, VAlign.Center, false);
                right -= tw + 8 * d;
            }
            bool detail = a.Detail is { Length: > 0 };
            float block = p.LineHeight(titleFont) + (detail ? p.LineHeight(detailFont) : 0), ty = card.Y + (h - block) / 2;
            p.Text(a.Title, titleFont, F(p.P.Heading), new RectangleF(x, ty, Math.Max(0, right - x), p.LineHeight(titleFont)), HAlign.Left, VAlign.Top);
            if (detail) p.Text(a.Detail!, detailFont, F(p.P.Muted), new RectangleF(x, ty + p.LineHeight(titleFont), Math.Max(0, right - x), p.LineHeight(detailFont)), HAlign.Left, VAlign.Top);
            Arrived(p, arrived);
            y += h + 5 * d;
        }
        _fade = 1;
    }

    private float HeadlineQuiet(HudPainter p, HudView v, RectangleF area, bool measure)
    {
        float d = p.Density;
        float h = Math.Min(area.Height, 62 * d);
        if (measure) return h;
        var r = new RectangleF(area.X, area.Y, area.Width, h);
        AlertIcons.Dashed(p, r, p.P.LineStrong, Round(p, 6));
        var font = p.Font(13f, false);
        const string label = "Alerts show here";
        float dot = 8 * d, gap = 6 * d, dots = dot * 4 + gap * 3, total = dots + 14 * d + p.Measure(label, font);
        float x = r.X + (r.Width - total) / 2, cy = r.Y + h / 2;
        Span<AlertLevel> order = stackalloc[] { AlertLevel.Critical, AlertLevel.Warning, AlertLevel.Info, AlertLevel.Good };
        for (int i = 0; i < 4; i++)
        {
            float k = Wave(p, v, 2.7, i * 0.45);
            var (c, _) = Level(p, order[i]);
            p.Dot(x + i * (dot + gap) + dot / 2, cy, dot / 2 * (0.85f + 0.15f * k), HudPalette.Alpha(c, (int)(255 * (0.35f + 0.65f * k))));
        }
        p.Text(label, font, p.P.Faint, new RectangleF(x + dots + 14 * d, r.Y, r.Right - x - dots - 14 * d, h), HAlign.Left, VAlign.Center);
        return h;
    }

    private static float StripeRowHeight(HudPainter p) =>
        Math.Max(30 * p.Density, p.LineHeight(p.Font(16f, true)) + p.LineHeight(p.Font(12f, false))) + 14 * p.Density;

    private float DrawStripes(HudPainter p, HudView v, RectangleF area, IReadOnlyList<HudAlert> list, int max, bool measure)
    {
        float d = p.Density, rowH = StripeRowHeight(p), gap = 5 * d;
        int rows = Math.Max(1, Math.Min(Math.Min(max, list.Count), (int)((area.Height + gap) / (rowH + gap))));
        if (measure) return Math.Min(area.Height, rows * rowH + (rows - 1) * gap);
        var titleFont = p.Font(16f, true);
        var detailFont = p.Font(12f, false);
        var sideFont = p.Font(11f, true);
        for (int i = 0; i < rows; i++)
        {
            var a = list[i];
            var r = new RectangleF(area.X, area.Y + i * (rowH + gap), area.Width, Math.Min(rowH, area.Bottom - area.Y - i * (rowH + gap)));
            var (edge, text) = Level(p, a);
            _fade = Entrance(p, v, a);
            var arrived = Arrive(p, v, a, r);
            float radius = Round(p, 6);
            CardBack(p, r, edge, a.Level, radius);
            var clip = p.ClipEnds(r, radius, true, true);
            Stripe(p, r, edge, 5 * d, a.Sticky ? Pulse(p, v, a) : 1);
            if (_timeLeft && Remaining(v, a) is { } left)
                p.Fill(new RectangleF(r.X, r.Bottom - 2 * d, r.Width * (float)left, 2 * d), F(HudPalette.Alpha(edge, 200)));
            p.Unclip(clip);
            float x = r.X + 5 * d + 12 * d, right = r.Right - 10 * d;
            if (Repeats(a) is { } times)
            {
                float tw = p.Measure(times, p.Bold);
                p.Text(times, p.Bold, F(text), new RectangleF(right - tw, r.Y, tw, r.Height), HAlign.Right, VAlign.Center, false);
                right -= tw + 10 * d;
            }
            if (a.Sticky)
            {
                const string held = "Held";
                float hw = p.Measure(held, sideFont);
                p.Text(held, sideFont, F(p.P.Faint), new RectangleF(right - hw, r.Y, hw, r.Height), HAlign.Right, VAlign.Center, false);
                right -= hw + 10 * d;
            }
            bool detail = a.Detail is { Length: > 0 };
            float block = p.LineHeight(titleFont) + (detail ? p.LineHeight(detailFont) : 0), ty = r.Y + (r.Height - block) / 2;
            p.Text(a.Title, titleFont, F(p.P.Heading), new RectangleF(x, ty, Math.Max(0, right - x), p.LineHeight(titleFont)), HAlign.Left, VAlign.Top);
            if (detail) p.Text(a.Detail!, detailFont, F(p.P.Muted), new RectangleF(x, ty + p.LineHeight(titleFont), Math.Max(0, right - x), p.LineHeight(detailFont)), HAlign.Left, VAlign.Top);
            Arrived(p, arrived);
        }
        _fade = 1;
        return rows * rowH + (rows - 1) * gap;
    }

    private static float StripesQuiet(HudPainter p, HudView v, RectangleF area, bool measure)
    {
        float d = p.Density, h = Math.Min(area.Height, 40 * d);
        if (measure) return h;
        float k = Wave(p, v, 2.4), cy = area.Y + h / 2, dot = 8 * d;
        p.Dot(area.X + 12 * d + dot / 2, cy, dot / 2 * (0.85f + 0.15f * k), HudPalette.Alpha(p.P.Good, (int)(255 * (0.35f + 0.65f * k))));
        var label = p.Font(14f, true);
        float x = area.X + 12 * d + dot + 10 * d;
        const string clear = "All clear";
        float lw = p.Measure(clear, label);
        p.Text(clear, label, p.P.GoodText, new RectangleF(x, area.Y, lw + 2, h), HAlign.Left, VAlign.Center, false);
        int watched = 0;
        foreach (var def in AlertCatalog.All) if (v.Race.Alerts.ChoiceFor(def.Id).Enabled) watched++;
        float mx = x + lw + 12 * d;
        p.Text(PooledText.Concat("Watching ", RaceFormat.Count(watched, "alert")), p.Small, p.P.Faint, new RectangleF(mx, area.Y, Math.Max(0, area.Right - 10 * d - mx), h), HAlign.Right, VAlign.Center);
        return h;
    }

    private static float LogRowHeight(HudPainter p, bool detail) =>
        10 * p.Density + p.LineHeight(p.Font(15f, true)) + (detail ? p.LineHeight(p.Font(12f, false)) : 0);

    private float DrawLog(HudPainter p, HudView v, RectangleF area, IReadOnlyList<HudAlert> list, int max, bool measure)
    {
        _rows.Clear();
        for (int i = 0; i < list.Count && i < max; i++) _rows.Add(list[i]);
        var history = v.Race.Alerts.History;
        int cleared = 0;
        for (int i = history.Count - 1; i >= 0 && cleared < 2 && _rows.Count < max + 1; i--)
        {
            var h = history[i];
            bool live = false;
            for (int j = 0; j < list.Count; j++) if (ReferenceEquals(list[j], h)) { live = true; break; }
            if (live || IndexOf(_rows, h.Id) >= 0) continue;
            _rows.Add(h);
            cleared++;
        }
        return LogRows(p, v, area, _rows, list, measure, null);
    }

    private float LogRows(HudPainter p, HudView v, RectangleF area, List<HudAlert> rows, IReadOnlyList<HudAlert> live, bool measure, float? dim)
    {
        float d = p.Density;
        var titleFont = p.Font(15f, true);
        var detailFont = p.Font(12f, false);
        var whenFont = p.Font(11f, true);
        float top = area.Y + 2 * d, y = top;
        int shown = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            float h = LogRowHeight(p, rows[i].Detail is { Length: > 0 });
            if (shown > 0 && y + h > area.Bottom - 2 * d) break;
            y += h;
            shown++;
        }
        float used = y - area.Y + 2 * d;
        if (measure) return Math.Min(area.Height, used);
        float whenW = area.Width >= 250 * d ? 74 * d + 6 * d : 0;
        float nodeX = area.X + whenW + 3 * d + 4.5f * d;
        float titleLine = p.LineHeight(titleFont), nodeR = 4.5f * d, clearance = nodeR + 3 * d;
        y = top;
        for (int i = 0; i + 1 < shown; i++)
        {
            float h = LogRowHeight(p, rows[i].Detail is { Length: > 0 });
            float from = y + 5 * d + titleLine / 2 + clearance, to = y + h + 5 * d + titleLine / 2 - clearance;
            if (to > from) p.Line(nodeX, from, nodeX, to, p.P.Line);
            y += h;
        }
        y = top;
        for (int i = 0; i < shown; i++)
        {
            var a = rows[i];
            bool isLive = false;
            for (int j = 0; j < live.Count; j++) if (ReferenceEquals(live[j], a)) { isLive = true; break; }
            bool detail = a.Detail is { Length: > 0 };
            float h = LogRowHeight(p, detail);
            var (edge, _) = Level(p, a);
            _fade = (dim ?? (isLive ? 1f : 0.42f)) * (isLive ? Entrance(p, v, a) : 1f);
            float titleH = p.LineHeight(titleFont), lineY = y + 5 * d;
            if (whenW > 0) p.Text(When(v, a), whenFont, F(p.P.Faint), new RectangleF(area.X, lineY, 74 * d, titleH), HAlign.Right, VAlign.Center, false);
            float cy = lineY + titleH / 2, nr = 4.5f * d;
            if (isLive) p.Dot(nodeX, cy, nr, F(HudPalette.Alpha(edge, (int)(255 * (a.Sticky ? Pulse(p, v, a) : 1)))));
            else p.G.DrawEllipse(p.Pen(F(edge), 2 * d), nodeX - nr + d, cy - nr + d, nr * 2 - 2 * d, nr * 2 - 2 * d);
            float x = area.X + whenW + 16 * d + 6 * d, w = Math.Max(0, area.Right - 4 * d - x);
            p.Text(a.Title, titleFont, F(isLive ? p.P.Heading : p.P.Muted), new RectangleF(x, lineY, w, titleH), HAlign.Left, VAlign.Top);
            if (detail) p.Text(a.Detail!, detailFont, F(p.P.Muted), new RectangleF(x, lineY + titleH, w, p.LineHeight(detailFont)), HAlign.Left, VAlign.Top);
            y += h;
        }
        _fade = 1;
        return used;
    }

    private static string When(HudView v, HudAlert a)
    {
        double age = Math.Max(0, v.Now - a.RaisedAt);
        if (a.Lap is not { } lap) return age < 5 ? "NOW" : age < 60 ? PooledText.Number("", (long)age, Seconds) : PooledText.Number("", (long)(age / 60), Minutes);
        return age < 5 ? PooledText.Number("L", lap, " · NOW") : age < 60 ? PooledText.Number("L", lap, " · ", (long)age, Seconds) : PooledText.Number("L", lap, " · ", (long)(age / 60), Minutes);
    }

    private const string Seconds = " " + Units.S, Minutes = " MIN";

    private float LogQuiet(HudPainter p, HudView v, RectangleF area, bool measure)
    {
        _rows.Clear();
        var history = v.Race.Alerts.History;
        for (int i = history.Count - 1; i >= 0 && _rows.Count < 2; i--) _rows.Add(history[i]);
        if (_rows.Count == 0)
        {
            _rows.Add(new("pit.window", "pit.window", "Pit window open", "One stop reaches the flag", AlertLevel.Info, v.Now - 120, false, 22));
            _rows.Add(new("lap.pb", "lap.pb", "Personal best", "1:42.318 · −0.214", AlertLevel.Good, v.Now - 360, false, 19));
        }
        return LogRows(p, v, area, _rows, Array.Empty<HudAlert>(), measure, 0.5f);
    }
}

internal static partial class AlertIcons
{
    private static readonly PointF[] Octagon = { new(8.5f, 3), new(15.5f, 3), new(21, 8.5f), new(21, 15.5f), new(15.5f, 21), new(8.5f, 21), new(3, 15.5f), new(3, 8.5f) };
    private static readonly PointF[] Triangle = { new(12, 4), new(21, 20), new(3, 20) };
    private static readonly PointF[] Tick = { new(8, 12.5f), new(10.7f, 15.2f), new(16, 9.8f) };

    public static void Level(HudPainter p, AlertLevel level, RectangleF box, Color c, float stroke)
    {
        var g = p.G;
        var state = g.Save();
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(box.Width / 24f, box.Height / 24f);
        var pen = p.Pen(c, stroke);
        switch (level)
        {
            case AlertLevel.Critical:
                g.DrawPolygon(pen, Octagon);
                g.DrawLine(pen, 9.5f, 9.5f, 14.5f, 14.5f);
                g.DrawLine(pen, 14.5f, 9.5f, 9.5f, 14.5f);
                break;
            case AlertLevel.Warning:
                g.DrawPolygon(pen, Triangle);
                g.DrawLine(pen, 12, 10, 12, 14);
                g.DrawLine(pen, 12, 17, 12, 17.4f);
                break;
            case AlertLevel.Good:
                g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                g.DrawLines(pen, Tick);
                break;
            default:
                g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                g.DrawLine(pen, 12, 11, 12, 16);
                g.DrawLine(pen, 12, 8, 12, 8.4f);
                break;
        }
        g.Restore(state);
    }

    public static void Dashed(HudPainter p, RectangleF r, Color c, float radius)
    {
        var g = p.G;
        var pen = p.Pen(c, 1);
        float x0 = r.X + 0.5f, y0 = r.Y + 0.5f, x1 = r.Right - 0.5f, y1 = r.Bottom - 0.5f, rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        if (rad > 0.5f)
        {
            float dd = rad * 2;
            g.DrawArc(pen, x0, y0, dd, dd, 180, 90);
            g.DrawArc(pen, x1 - dd, y0, dd, dd, 270, 90);
            g.DrawArc(pen, x1 - dd, y1 - dd, dd, dd, 0, 90);
            g.DrawArc(pen, x0, y1 - dd, dd, dd, 90, 90);
        }
        float dash = 3 * p.Density, gap = 3 * p.Density;
        for (float x = x0 + rad; x < x1 - rad; x += dash + gap)
        {
            float e = Math.Min(x + dash, x1 - rad);
            g.DrawLine(pen, x, y0, e, y0);
            g.DrawLine(pen, x, y1, e, y1);
        }
        for (float y = y0 + rad; y < y1 - rad; y += dash + gap)
        {
            float e = Math.Min(y + dash, y1 - rad);
            g.DrawLine(pen, x0, y, x0, e);
            g.DrawLine(pen, x1, y, x1, e);
        }
    }
}
