using Core.SimRacing.Telemetry;

namespace Core.SimRacing.Hud.Widgets;

internal static class PartRules
{
    public const int LastLaps = 5;

    public static readonly (string Id, string Label, string Tag)[] All =
    {
        ("always", "Always", ""),
        ("track", "On track", "On track"),
        ("pits", "In the pits", "In pits"),
        ("yellow", "Under yellow", "Yellow"),
        ("off", "After going off", "Off track"),
        ("garage", "In the garage", "Garage"),
        ("last", "In the last laps", "Last laps"),
        ("value", "When a value…", "Rule"),
    };

    public static readonly (string Id, string Label)[] Resizing =
    {
        ("none", "Stay put"),
        ("right", "Move with the right edge"),
        ("bottom", "Move with the bottom edge"),
        ("br", "Move with the bottom-right corner"),
        ("wide", "Stretch across"),
        ("stretch", "Scale with the widget"),
    };

    public static readonly (string Id, string Label)[] Fills =
    {
        ("plain", "Plain"),
        ("gradient", "Gradient"),
        ("carbon", "Carbon fiber"),
    };

    public static readonly (string Id, string Label)[] Clips =
    {
        ("box", "Box"),
        ("circle", "Circle"),
        ("hexagon", "Hexagon"),
        ("slant", "Slant"),
    };

    public static readonly (string Id, string Label)[] ColorRules =
    {
        ("never", "Never"),
        ("track", "On track"),
        ("pits", "In the pits"),
        ("yellow", "Under yellow"),
        ("off", "After going off"),
        ("garage", "In the garage"),
        ("last", "In the last laps"),
        ("value", "When a value…"),
    };

    public static readonly (string Id, string Label)[] ColorTargets =
    {
        ("border", "Border"),
        ("background", "Background"),
        ("text", "Text"),
        ("bordertext", "Border and text"),
        ("all", "Background, border and text"),
    };

    public static readonly (string Id, string Label)[] ColorTones =
    {
        ("danger", "Red"),
        ("warn", "Amber"),
        ("good", "Green"),
        ("accent", "Accent"),
        ("plum", "Purple"),
        ("slate", "Grey"),
    };

    public static readonly (string Id, string Label)[] Animations =
    {
        ("none", "None"),
        ("pulse", "Pulse"),
        ("flash", "Flash"),
        ("slide", "Slide in"),
        ("fade", "Fade in"),
        ("grow", "Grow"),
    };

    public static readonly (string Id, string Label)[] Triggers =
    {
        ("appears", "When it shows up"),
        ("change", "When a value changes"),
        ("color", "While its rule color is on"),
        ("always", "All the time"),
    };

    public static string? Known((string Id, string Label)[] list, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 1; i < list.Length; i++)
            if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase)) return list[i].Id;
        return null;
    }

    public static string Label((string Id, string Label)[] list, string? id)
    {
        foreach (var (key, label) in list)
            if (key == id) return label;
        return list[0].Label;
    }

    public static string Tag(string? id) => All.FirstOrDefault(r => r.Id == id).Tag ?? "";

    public static bool Met(Config.HudWidgetConfig part, HudView v) => Test(part.ShowWhen, part.RuleSource ?? "fuelLaps", part.RuleAbove, part.RuleValue, v);

    public static bool ColorMet(Config.HudWidgetConfig part, HudView v) =>
        part.ColorWhen is not null && Test(part.ColorWhen, part.ColorSource ?? "deltaBest", part.ColorAbove, part.ColorValue, v);

    public static bool Test(string? when, string source, bool above, double limit, HudView v)
    {
        var f = v.Frame;
        return when switch
        {
            "track" => f.IsOnTrack && !f.OnPitRoad && !f.IsInGarage,
            "pits" => f.OnPitRoad || f.PlayerSurface is TrackSurface.InPitStall,
            "yellow" => (f.Flags & (RaceFlags.Yellow | RaceFlags.YellowWaving | RaceFlags.Caution | RaceFlags.CautionWaving)) != 0,
            "off" => f.PlayerSurface is TrackSurface.OffTrack,
            "garage" => f.IsInGarage,
            "last" => v.Race.LapsToGo(f) is { } left && left <= LastLaps,
            "value" => SourceOf(source).Get(v) is { } x && (above ? x > limit : x < limit),
            _ => true,
        };
    }

    private static readonly Dictionary<string, ValueSource> BySource = HudElements.Sources.ToDictionary(s => s.Id, StringComparer.Ordinal);

    public static ValueSource SourceOf(string? id) => id is not null && BySource.TryGetValue(id, out var s) ? s : HudElements.Sources[0];
}
