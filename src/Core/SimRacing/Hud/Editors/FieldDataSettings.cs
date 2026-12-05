using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.FieldSettings;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal sealed record PinnedDriversSetting() : HudSetting(PinnedRows.Drivers.Key)
{
    public override IReadOnlyList<string> Keys => new[] { PinnedRows.Drivers.Key };
}

internal sealed record ClassSwitchKeySetting() : HudSetting("classSwitchKey")
{
    public override IReadOnlyList<string> Keys => Array.Empty<string>();
}

internal static class FieldDataSettings
{
    private static bool Pinning(HudOptions o) => o.Bool(PinnedRows.Friends.Key) || o.Columns(PinnedRows.Drivers.Key).Count > 0;

    private static HudGroup Columns(string? page) =>
        new("datacols", "Pace and incidents", HudTab.Layout, true,
            O(FieldDataColumns.PaceLaps.Key) with { ShowIf = Has("columns", "pace") },
            O(FieldDataColumns.IncidentWarn.Key) with { ShowIf = Has("columns", "inc") }) { Page = page };

    private static HudGroup Closing(Func<HudOptions, bool> table, string? page) =>
        new("closing", "Car closing in", HudTab.Layout, true,
            O(ClosingFast.On.Key) with { ShowIf = table },
            O(ClosingFast.Rate.Key) with { ShowIf = o => table(o) && o.Bool(ClosingFast.On.Key) }) { Page = page };

    private static HudGroup Pins(Func<HudOptions, bool> table, string? page) =>
        new("pins", "Pinned drivers", HudTab.Content, true,
            O(PinnedRows.Friends.Key) with { ShowIf = table },
            new PinnedDriversSetting { ShowIf = table, Label = "Pinned drivers", Help = "Ticked drivers always show, under a line, even far from you" },
            O(PinnedRows.Most.Key) with { ShowIf = o => table(o) && Pinning(o) }) { Page = page };

    public static HudGroup[] Relative(Func<HudOptions, bool> table) => new[]
    {
        Columns(null),
        Closing(o => o.Choice("style") != RelativeWidget.Scaled, null),
        new("lapwarn", "Lapping warning", HudTab.Layout, true,
            O(LappingWarning.On.Key) with { ShowIf = table },
            O(LappingWarning.Window.Key) with { ShowIf = o => table(o) && o.Bool(LappingWarning.On.Key) }),
        Pins(table, null),
    };

    public static HudGroup[] Standings(Func<HudOptions, bool> table) => new[]
    {
        Columns("Columns"),
        Closing(table, "Rows"),
        Pins(table, "Rows"),
    };
}
