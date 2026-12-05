using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal sealed record ColumnPreset(string Label, string Columns, string Tip);

internal sealed record ColumnPresetSetting(IReadOnlyList<ColumnPreset> Presets) : HudSetting("columnPreset")
{
    public override IReadOnlyList<string> Keys => Array.Empty<string>();

    public int Index(HudOptions o)
    {
        string now = o.Value("columns");
        for (int i = 0; i < Presets.Count; i++)
            if (HudOptions.Normal(o.Option("columns"), Presets[i].Columns) == now) return i;
        return -1;
    }
}

internal sealed record ColumnHeadingsSetting() : HudSetting("columnHeadings")
{
    public override IReadOnlyList<string> Keys => Array.Empty<string>();
}

internal static class TableLooksSettings
{
    public static readonly ColumnPreset[] RelativePresets =
    {
        new("Compact", "cpos,name,gap", "Position, driver and gap"),
        new("Full", "cpos,change,num,logo,name,badge,irchange,last,best,pit,gap", "Everything most drivers want: places gained, number, logo, license, iRating change, laps, pit and gap"),
        new("Streaming", "cpos,num,logo,name,gap", "A clean look for viewers: position, number, logo, driver and gap"),
    };

    public static readonly ColumnPreset[] StandingsPresets =
    {
        new("Compact", "cpos,name,gap", "Position, driver and gap"),
        new("Full", "cpos,change,num,logo,name,badge,irchange,pit,last,best,int,gap", "Everything most drivers want: places gained, number, logo, license, iRating change, pit, laps, interval and gap"),
        new("Streaming", "cpos,num,logo,name,int,gap", "A clean look for viewers: position, number, logo, driver, interval and gap"),
    };

    private static bool HasColumn(HudOptions o, string id) => o.Columns("columns").Contains(id);

    public static HudGroup Presets(IReadOnlyList<ColumnPreset> presets, string? page) =>
        new("colpresets", "Column presets", HudTab.Content, true,
            new ColumnPresetSetting(presets) { Label = "Columns", Help = "Ticks a ready-made set of columns. Change any column after" }) { Page = page };

    public static HudGroup Headings(Func<HudOptions, bool> table, string? page) =>
        new("colheadings", "Column headings", HudTab.Content, false,
            new ColumnHeadingsSetting { ShowIf = o => table(o) && o.Bool("showHeader") }) { Page = page };

    public static HudGroup Cells(string? page) =>
        new("carcells", "Car number and logo", HudTab.Content, true,
            O(TableLooks.NumberLook.Key) with { ShowIf = o => HasColumn(o, "num") },
            O(TableLooks.LogoLook.Key) with { ShowIf = o => HasColumn(o, "logo") }) { Page = page };

    public static HudGroup Rows(Func<HudOptions, bool> table) =>
        new("tablerows", "Rows and lines", HudTab.Layout, true,
            O(TableLooks.RowHeight.Key) with { ShowIf = table },
            O(TableLooks.StripeStrength.Key) with { ShowIf = o => table(o) && o.Bool("stripes") },
            O(TableLooks.StripeColor.Key) with { ShowIf = o => table(o) && o.Bool("stripes") },
            O(TableLooks.RowLines.Key) with { ShowIf = table }) { Page = RowLooksSettings.Page };
}
