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

    public static string Tag(string? id) => All.FirstOrDefault(r => r.Id == id).Tag ?? "";

    public static bool Met(Config.HudWidgetConfig part, HudView v)
    {
        var f = v.Frame;
        return part.ShowWhen switch
        {
            "track" => f.IsOnTrack && !f.OnPitRoad && !f.IsInGarage,
            "pits" => f.OnPitRoad || f.PlayerSurface is TrackSurface.InPitStall,
            "yellow" => (f.Flags & (RaceFlags.Yellow | RaceFlags.YellowWaving | RaceFlags.Caution | RaceFlags.CautionWaving)) != 0,
            "off" => f.PlayerSurface is TrackSurface.OffTrack,
            "garage" => f.IsInGarage,
            "last" => v.Race.LapsToGo(f) is { } left && left <= LastLaps,
            "value" => HudElements.Source(part.RuleSource ?? "fuelLaps").Get(v) is { } x && (part.RuleAbove ? x > part.RuleValue : x < part.RuleValue),
            _ => true,
        };
    }
}
