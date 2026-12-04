using System.Drawing;
using Core.Config;

namespace Core.SimRacing.Hud.Widgets;

internal sealed class CustomWidget : HudWidget
{
    public const string Kind = "custom";
    public const double StartW = 400, StartH = 170;

    private readonly Dictionary<string, (HudWidgetConfig Config, HudWidget Widget, HudOptions Options)> _parts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private bool _animating;

    public static IEnumerable<HudWidgetDef> Pieces => HudCatalog.All.Where(d => d.Kind != Kind);

    public static bool CanHold(string? kind) => kind is not null && kind != Kind && HudCatalog.Find(kind) is not null;

    public static List<HudWidgetConfig> Starter() => new()
    {
        Part("el.shift", 0.03, 0.06, 0.94, 0.1),
        Part("el.gear", 0.03, 0.24, 0.3, 0.7),
        Part("el.pedals", 0.36, 0.24, 0.2, 0.7),
        Part("el.delta", 0.6, 0.24, 0.37, 0.3),
        Part("el.value", 0.6, 0.6, 0.37, 0.34, new Dictionary<string, string> { ["src"] = "lapLast", ["look"] = "number" }),
    };

    private static readonly List<HudWidgetConfig> StarterShown = Starter();

    public static HudWidgetConfig Part(string kind, double x, double y, double w, double h, IReadOnlyDictionary<string, string>? options = null)
    {
        var part = new HudWidgetConfig { Id = HudWidgetConfig.NewId(kind), Kind = kind, X = x, Y = y, W = w, H = h };
        if (options is not null && HudCatalog.Find(kind) is { } def)
            foreach (var (key, value) in options)
                if (def.Option(key) is { } option && value != option.Default) part.Options[key] = value;
        part.ClampPart();
        return part;
    }

    public static void Resize(HudWidgetConfig config, double width, double height)
    {
        double oldW = Math.Max(1, config.W), oldH = Math.Max(1, config.H);
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        double dx = width - oldW, dy = height - oldH;
        foreach (var part in config.Parts ?? new())
        {
            if (part.ResizeWith == "stretch") continue;
            string with = part.ResizeWith ?? "none";
            double x = part.X * oldW, y = part.Y * oldH, w = part.W * oldW, h = part.H * oldH;
            if (with is "right" or "br") x += dx;
            if (with is "bottom" or "br") y += dy;
            if (with == "wide") w += dx;
            w = Math.Clamp(w, 1, width);
            h = Math.Clamp(h, 1, height);
            x = Math.Clamp(x, 0, width - w);
            y = Math.Clamp(y, 0, height - h);
            part.X = x / width;
            part.Y = y / height;
            part.W = w / width;
            part.H = h / height;
        }
        config.W = width;
        config.H = height;
    }

    public static IReadOnlyList<HudWidgetConfig> PartsOf(HudWidgetConfig config) => config.Parts ?? StarterShown;

    public static RectangleF Box(HudWidgetConfig part, SizeF size) =>
        new((float)(part.X * size.Width), (float)(part.Y * size.Height), (float)(part.W * size.Width), (float)(part.H * size.Height));

    public static (double W, double H) MinFraction(HudWidgetConfig part, double widgetW, double widgetH)
    {
        var def = HudCatalog.Find(part.Kind);
        double w = Math.Min(1, Math.Max(HudWidgetConfig.MinPart, (def?.MinW ?? 40) / Math.Max(1, widgetW)));
        double h = Math.Min(1, Math.Max(HudWidgetConfig.MinPart, (def?.MinH ?? 30) / Math.Max(1, widgetH)));
        return (w, h);
    }

    public override void Dispose()
    {
        foreach (var part in _parts.Values) part.Widget.Dispose();
        _parts.Clear();
    }

    private (HudWidgetConfig Config, HudWidget Widget, HudOptions Options)? Slot(HudWidgetConfig part)
    {
        if (!CanHold(part.Kind) || HudCatalog.Find(part.Kind) is not { } def) return null;
        if (_parts.TryGetValue(part.Id, out var had) && string.Equals(had.Config.Kind, part.Kind, StringComparison.OrdinalIgnoreCase))
        {
            if (!ReferenceEquals(had.Config, part)) _parts[part.Id] = had = (part, had.Widget, new HudOptions(def, part));
            return had;
        }
        if (_parts.Remove(part.Id, out var old)) old.Widget.Dispose();
        var slot = (part, def.Create(), new HudOptions(def, part));
        _parts[part.Id] = slot;
        return slot;
    }

    private HudView ViewOf(HudView v, HudWidgetConfig part, HudOptions options) =>
        new() { Frame = v.Frame, Race = v.Race, Settings = v.Settings, Config = part, Options = options, Def = HudCatalog.Find(part.Kind)! };

    private static bool Shows(HudWidgetConfig part, HudWidget widget, HudView view) =>
        !view.Def.Hides(part) || widget.HasContent(view);

    public override void Draw(HudPainter p, HudView v)
    {
        var parts = PartsOf(v.Config);
        var size = p.Bounds.Size;
        if (parts.Count == 0)
        {
            if (!p.IsPreview) return;
            p.Panel();
            p.Text("Add parts to this widget", p.Body, p.P.Muted, p.Bounds, HAlign.Center, VAlign.Center);
            return;
        }
        var items = p.Items;
        var regions = p.Regions;
        var overflow = p.Overflow;
        int? background = p.Background;
        p.Panel();
        p.Items = null;
        p.Regions = null;
        p.Overflow = null;
        _seen.Clear();
        _animating = false;
        try
        {
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part.Hidden || Slot(part) is not { } slot) continue;
                _seen.Add(part.Id);
                var view = ViewOf(v, part, slot.Options);
                if (!Shows(part, slot.Widget, view) || (!p.IsPreview && !PartRules.Met(part, v))) continue;
                var box = p.Snap(Box(part, size));
                if (box.Width < 2 || box.Height < 2) continue;
                var state = p.G.Save();
                try
                {
                    p.G.IntersectClip(box);
                    p.Inset(box.X, box.Y, size.Width - box.Right, size.Height - box.Bottom);
                    p.Background = part.Background ?? view.Def.Background ?? background;
                    slot.Widget.Paint(p, view);
                    _animating |= slot.Widget.Animating;
                }
                finally
                {
                    p.EndInset();
                    p.G.Restore(state);
                }
            }
        }
        finally
        {
            p.Items = items;
            p.Regions = regions;
            p.Overflow = overflow;
            p.Background = background;
            p.UseWidget(v.Config);
        }
        if (_parts.Count > _seen.Count)
            foreach (var id in _parts.Keys.Where(id => !_seen.Contains(id)).ToList())
                if (_parts.Remove(id, out var gone)) gone.Widget.Dispose();
    }

    public override bool HasContent(HudView v)
    {
        foreach (var part in PartsOf(v.Config))
        {
            if (part.Hidden || Slot(part) is not { } slot) continue;
            if (Shows(part, slot.Widget, ViewOf(v, part, slot.Options))) return true;
        }
        return false;
    }

    public override bool Animating => _animating;

    public override bool Click(PointF at, HudView v)
    {
        var parts = PartsOf(v.Config);
        var size = new SizeF((float)v.Config.W, (float)v.Config.H);
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            var part = parts[i];
            var box = Box(part, size);
            if (part.Hidden || !box.Contains(at) || Slot(part) is not { } slot) continue;
            return slot.Widget.Click(new PointF(at.X - box.X, at.Y - box.Y), ViewOf(v, part, slot.Options));
        }
        return false;
    }
}
