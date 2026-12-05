using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class FieldSettings
{
    public static readonly HudCategory[] ColumnCategories =
    {
        new("Position", "pos", "cpos", "change"),
        new("Driver", "num", "logo", "name", "team", "badge", "irchange", "iryou"),
        new("Gaps", "gap", "int", "gapme", "laps", "trend"),
        new("Lap times", "last", "best", "avglap", "delta", "pace"),
        new("Race", "lapsdone", "inc"),
        new("Pit", "pit", "pitted", "out", "stint", "stops", "tire"),
    };

    public static readonly HudCategory[] StripCategories =
    {
        new("Session", "session", "remain", "lapsleft", "lap", "clock", "trackname", "cars"),
        new("Position", "pos", "cpos", "classpos", "leader", "ahead", "behind"),
        new("Lap times", "last", "best", "delta", "fastest", "classFastest"),
        new("Car and fuel", "fuel", "fuellevel", "bias", "inc"),
        new("Field", "sof", "csof"),
        new("Weather", "air", "track", "wind", "windarrow", "humidity", "wetness", "rain"),
    };

    public static readonly IReadOnlyDictionary<string, string[]> ItemSettings = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["columns:name"] = new[] { "nameFormat", "noDigits", "proAm", "medals" },
        ["columns:badge"] = new[] { "badgeFormat" },
        ["columns:last"] = new[] { "timeFormat", "decimals" },
        ["columns:best"] = new[] { "timeFormat", "decimals" },
        ["columns:avglap"] = new[] { "avgLaps", "timeFormat" },
        ["columns:gap"] = new[] { "gapTo", "decimals" },
        ["columns:int"] = new[] { "decimals" },
        ["columns:pit"] = new[] { "pitShow", "pitTime" },
        ["columns:inc"] = new[] { "incWarn" },
        ["columns:pace"] = new[] { "paceLaps" },
    };

    public static Func<HudOptions, bool> Has(string key, string id) => o => o.Columns(key).Contains(id);

    public static readonly LanesSetting InfoBars = new("infobars", "Info bars", new[] { ("header", "Top"), ("footer", "Bottom") }, StripCategories);

    public static readonly MergedSetting MyRow = new("myRow", "My row", new[] { "highlightMe", "posBlock" }, new MergedChoice[]
    {
        new("Off", V(("highlightMe", false)), "Your row looks like the others"),
        new("Tint", V(("highlightMe", true), ("posBlock", false)), "Your row tinted in the accent color"),
        new("Tint + block", V(("highlightMe", true), ("posBlock", true)), "Your row tinted in the accent color, your position on an accent block"),
    });

    public static readonly HudCategory[] NoCategories = Array.Empty<HudCategory>();
}
