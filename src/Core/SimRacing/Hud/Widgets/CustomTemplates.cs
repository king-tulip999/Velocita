using System.Drawing;
using Core.Config;
using Core.Overlay;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal static class CustomTemplates
{
    public sealed record Template(string Id, string Name, string Description, Func<HudWidgetConfig> Make);

    internal static HudWidgetConfig P(string kind, double x, double y, double w, double h, params (string Key, string Value)[] options) =>
        CustomWidget.Part(kind, x, y, w, h, options.Length == 0 ? null : options.ToDictionary(o => o.Key, o => o.Value));

    internal static HudWidgetConfig Widget(string name, double w, double h, List<HudWidgetConfig> parts, string? fill = null) => new()
    {
        Id = HudWidgetConfig.NewId(CustomWidget.Kind), Kind = CustomWidget.Kind, Name = name, W = w, H = h, Anchor = HudAnchor.Center,
        Parts = parts, Fill = fill,
    };

    private static readonly Template[] Basic =
    {
        new("gt3", "GT3 dash", "Shift lights, gear, lap times, delta, fuel and car controls on carbon", () =>
        {
            var delta = P("el.delta", 0.26, 0.7, 0.36, 0.26);
            delta.ColorWhen = "value";
            delta.ColorSource = "deltaBest";
            delta.ColorAbove = true;
            delta.ColorValue = 0.5;
            delta.ColorOn = "border";
            delta.ColorTone = "danger";
            return Widget("GT3 dash", 520, 180, new()
            {
                P("el.shift", 0.02, 0.04, 0.96, 0.12),
                P("el.gear", 0.02, 0.2, 0.22, 0.76),
                P("el.laptimes", 0.26, 0.2, 0.36, 0.46),
                delta,
                P("el.fuelbar", 0.64, 0.2, 0.34, 0.34),
                P("el.controls", 0.64, 0.58, 0.34, 0.38, ("map", "false")),
            }, "carbon");
        }),
        new("wheel", "Prototype wheel", "A steering-wheel screen: gear in the middle, hybrid, laps and flags around it", () =>
        {
            var flag = P("el.flag", 0.66, 0.78, 0.32, 0.2);
            flag.Animate = "flash";
            flag.AnimateOn = "appears";
            return Widget("Prototype wheel", 480, 200, new()
            {
                P("el.shift", 0.02, 0.03, 0.96, 0.11, ("look", "dots")),
                P("el.ers", 0.02, 0.18, 0.34, 0.24),
                P("el.value", 0.02, 0.46, 0.34, 0.24, ("src", "lapLast")),
                P("el.controls", 0.02, 0.74, 0.34, 0.24, ("map", "false")),
                P("el.gear", 0.38, 0.18, 0.26, 0.8),
                P("el.position", 0.66, 0.18, 0.32, 0.3),
                P("el.value", 0.66, 0.52, 0.32, 0.22, ("src", "fuelLaps")),
                flag,
            }, "plain");
        }),
        new("oval", "Oval spotter", "Cars alongside, the gaps ahead and behind, and your place", () =>
        {
            var sides = P("el.radar", 0.02, 0.04, 0.96, 0.6);
            sides.Animate = "pulse";
            sides.AnimateOn = "change";
            sides.AnimateSource = "position";
            return Widget("Oval spotter", 340, 150, new()
            {
                sides,
                P("el.gaps", 0.02, 0.66, 0.64, 0.32),
                P("el.position", 0.68, 0.66, 0.3, 0.32),
            });
        }),
        new("endurance", "Endurance driver", "Two pages: lap history and fuel on track, tires and fuel to finish in the pits", () =>
        {
            var parts = new List<HudWidgetConfig>
            {
                P("el.laphistory", 0.02, 0.04, 0.4, 0.92),
                P("el.clock", 0.44, 0.04, 0.26, 0.28),
                P("el.incidents", 0.72, 0.04, 0.26, 0.28),
                P("el.fuelbar", 0.44, 0.36, 0.54, 0.28, ("show", "both")),
                P("el.value", 0.44, 0.68, 0.54, 0.28, ("src", "fuelPerLap")),
                P("el.tyres", 0.02, 0.04, 0.3, 0.92, ("show", "wear")),
                P("el.value", 0.34, 0.04, 0.64, 0.44, ("src", "fuelToFinish")),
                P("el.limiter", 0.34, 0.52, 0.64, 0.2),
                P("el.value", 0.34, 0.76, 0.64, 0.2, ("src", "fuel"), ("look", "bar")),
            };
            for (int i = 0; i < parts.Count; i++) parts[i].Page = i < 5 ? 1 : 2;
            var w = Widget("Endurance driver", 460, 200, parts);
            w.Pages = new() { new HudWidgetPage { Name = "On track", When = "track" }, new HudWidgetPage { Name = "In the pits", When = "pits" } };
            return w;
        }),
        new("streamer", "Streamer bar", "One strip for a stream: your place, the cars around you, last lap and delta", () =>
            Widget("Streamer bar", 900, 44, new()
            {
                P("el.position", 0, 0, 0.1, 1),
                P("el.hstandings", 0.11, 0, 0.5, 1),
                P("el.value", 0.62, 0, 0.12, 1, ("src", "lapLast"), ("label", "false")),
                P("el.delta", 0.75, 0.1, 0.24, 0.8),
            }, "gradient")),
    };

    public static readonly Template[] All = Basic.Concat(CustomTemplateGallery.More).ToArray();

    public static HudWidgetConfig? Import(HudWidgetConfig source, RaceState race, RaceHudSettings settings, out int pieces)
    {
        pieces = 0;
        if (!CustomWidget.CanHold(source.Kind) || HudCatalog.Find(source.Kind) is not { } def) return null;
        var copy = source.Copy();
        copy.Id = "import-" + source.Kind;
        var options = new HudOptions(def, copy);
        float w = (float)Math.Clamp(source.W, HudWidgetConfig.MinSize, HudWidgetConfig.MaxSize), h = (float)Math.Clamp(source.H, HudWidgetConfig.MinSize, HudWidgetConfig.MaxSize);
        if (def.Natural?.Invoke(options) is { Width: > 0, Height: > 0 } natural)
        {
            float k = w / natural.Width;
            h = natural.Height * k;
        }
        else if (Measure(def, copy, options, race, settings, w) is { } needed) h = Math.Max(h, needed);
        var (items, regions) = Collect(def, copy, options, race, settings, w, h);
        var bounds = new RectangleF(0, 0, w, h);
        var all = regions.Select(r => (Key: "region", r.Id, r.Box)).Concat(items).ToList();
        var boxes = Pieces(all, bounds);
        var custom = Widget((source.Name ?? def.Name) + " pieces", w, h, new());
        custom.Background = source.Background;
        custom.Font = source.Font;
        if (boxes.Count < 2)
        {
            var whole = Piece(source, 0, 0, 1, 1);
            custom.Parts!.Add(whole);
            pieces = 1;
            return custom;
        }
        foreach (var box in boxes.Take(HudWidgetConfig.MaxParts))
        {
            var part = Piece(source, box.X / w, box.Y / h, box.Width / w, box.Height / h);
            part.CropX = part.X;
            part.CropY = part.Y;
            part.CropW = part.W;
            part.CropH = part.H;
            part.FullW = w;
            part.FullH = h;
            custom.Parts!.Add(part);
        }
        pieces = custom.Parts!.Count;
        return custom;
    }

    private static float? Measure(HudWidgetDef def, HudWidgetConfig config, HudOptions options, RaceState race, RaceHudSettings settings, float w)
    {
        using var painter = new HudPainter { Overflow = new() };
        using var surface = new DibSurface();
        var g = surface.Ensure(new Size((int)Math.Ceiling(w), 2400));
        painter.Simulated = race.Frame.Simulated;
        painter.IsPreview = true;
        painter.Begin(g, 1, new SizeF(w, 2400), HudPalette.Of(settings.Appearance), settings.Appearance);
        painter.Background = config.Background;
        using var widget = def.Create();
        widget.Paint(painter, new HudView { Frame = race.Frame, Race = race, Settings = settings, Config = config, Options = options, Def = def });
        painter.FinishPanels();
        return painter.Needed is { } need ? Math.Max(need.Height, (float)def.MinH) : null;
    }

    private static (List<(string Key, string Id, RectangleF Box)> Items, List<(string Id, RectangleF Box)> Regions) Collect(HudWidgetDef def, HudWidgetConfig config, HudOptions options, RaceState race, RaceHudSettings settings, float w, float h)
    {
        using var painter = new HudPainter { Items = new(), Regions = new() };
        using var surface = new DibSurface();
        var g = surface.Ensure(new Size((int)Math.Ceiling(w), (int)Math.Ceiling(h)));
        painter.Simulated = race.Frame.Simulated;
        painter.IsPreview = true;
        painter.Begin(g, 1, new SizeF(w, h), HudPalette.Of(settings.Appearance), settings.Appearance);
        painter.Background = config.Background;
        using var widget = def.Create();
        widget.Paint(painter, new HudView { Frame = race.Frame, Race = race, Settings = settings, Config = config, Options = options, Def = def });
        painter.FinishPanels();
        return (painter.Items!, painter.Regions!);
    }

    private static HudWidgetConfig Piece(HudWidgetConfig source, double x, double y, double w, double h)
    {
        var part = new HudWidgetConfig { Id = HudWidgetConfig.NewId(source.Kind), Kind = source.Kind, X = x, Y = y, W = w, H = h, Background = source.Background, Font = source.Font };
        foreach (var (key, value) in source.Options) part.Options[key] = value;
        part.ClampPart();
        return part;
    }

    public static List<RectangleF> Pieces(List<(string Key, string Id, RectangleF Box)> items, RectangleF bounds)
    {
        var best = new List<RectangleF>();
        double bestCover = 0;
        foreach (var group in items.GroupBy(i => i.Key))
        {
            var boxes = new List<RectangleF>();
            foreach (var piece in group.GroupBy(i => i.Id))
            {
                var box = piece.Select(i => i.Box).Aggregate(RectangleF.Union);
                box = RectangleF.Intersect(RectangleF.FromLTRB(box.Left - 2, box.Top - 2, box.Right + 2, box.Bottom + 2), bounds);
                if (box.Width >= 4 && box.Height >= 4) boxes.Add(box);
            }
            if (boxes.Count < 2) continue;
            double cover = boxes.Sum(b => (double)b.Width * b.Height);
            if (cover > bestCover + 1 || (Math.Abs(cover - bestCover) <= 1 && boxes.Count > best.Count))
            {
                best = boxes;
                bestCover = cover;
            }
        }
        return best;
    }
}
