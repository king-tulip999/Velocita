using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.FieldSettings;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class RelativeEditor
{
    private static bool IsTable(HudOptions o) => o.Choice("style") == Widgets.RelativeWidget.Table;

    public static readonly HudEditorDef Def = new()
    {
        Groups = TablePages.Arrange(new HudGroup[]
        {
            TableLooksSettings.Presets(TableLooksSettings.RelativePresets, null),
            new("columns", "Columns", HudTab.Content, true, new PickerSetting("columns", ColumnCategories) { ShowIf = IsTable }),
            new("cars", "Cars", HudTab.Content, true, O("ahead") with { ShowIf = o => o.Choice("style") != Widgets.RelativeWidget.Three },
                O("behind") with { ShowIf = o => o.Choice("style") != Widgets.RelativeWidget.Three }, O("hidePits"), O("pitTag") with { ShowIf = IsTable }),
            new("header", "Title and info bars", HudTab.Content, true, O("title"), O("showHeader") with { ShowIf = IsTable }, InfoBars),
            new("layout", "Table", HudTab.Layout, true, O("style"), O("stripes") with { ShowIf = IsTable },
                O("gapBars") with { ShowIf = o => IsTable(o) && o.Columns("columns").Contains("gap") }, O("lastVsMine") with { ShowIf = o => IsTable(o) && o.Columns("columns").Contains("last") }),
            new("names", "Driver names", HudTab.Layout, true, O("nameFormat") with { Sample = format => Race.RaceFormat.Name("Lucía Fernández", format) }, O("noDigits"),
                O("badgeFormat") with { ShowIf = o => IsTable(o) && Has("columns", "badge")(o) }),
            new("classes", "Class colors", HudTab.Layout, true, O("classRows") with { ShowIf = IsTable }, O("classBorder") with { ShowIf = IsTable }, O("classNames") with { ShowIf = IsTable }),
            new("beside", "Beside the row", HudTab.Layout, true, O("marks") with { ShowIf = IsTable }, O("flagMarks") with { ShowIf = IsTable }),
            new("inrows", "Battles", HudTab.Layout, true, O("battleMark") with { ShowIf = IsTable }, O("close") with { ShowIf = o => !IsTable(o) || o.Bool("battleMark") }),
            new("above", "Flag banner", HudTab.Layout, true, O("flagBanner")),
            new("timing", "Times and gaps", HudTab.Layout, false, O("timeFormat") with { ShowIf = IsTable }, O("decimals"), O("lastLaps") with { ShowIf = o => IsTable(o) && Has("columns", "last")(o) }, O("avgLaps") with { ShowIf = o => IsTable(o) && Has("columns", "avglap")(o) }),
            new("pit", "Pit column", HudTab.Layout, false, O("pitShow") with { ShowIf = Has("columns", "pit") }, O("pitTime") with { ShowIf = Has("columns", "pit") }),
            new("league", "League tags", HudTab.Layout, false, O("proAm"), O("medals")),
            TableLooksSettings.Headings(IsTable, null),
            TableLooksSettings.Cells(null),
        }.Concat(RowLooksSettings.Groups(IsTable)).Append(TableLooksSettings.Rows(IsTable)).Concat(FieldDataSettings.Relative(IsTable)),
            ("colpresets", TablePages.Shows, true), ("columns", TablePages.Shows, true), ("cars", TablePages.Shows, true), ("pins", TablePages.Shows, true), ("header", TablePages.Shows, true),
            ("layout", TablePages.Look, true), ("tablerows", TablePages.Look, true), ("names", TablePages.Look, true), ("classes", TablePages.Look, true), ("carcells", TablePages.Look, true), ("myrowlook", TablePages.Look, true), ("rowcolors", TablePages.Look, false),
            ("beside", TablePages.Warnings, true), ("closing", TablePages.Warnings, true), ("lapwarn", TablePages.Warnings, true), ("inrows", TablePages.Warnings, true), ("moves", TablePages.Warnings, true), ("above", TablePages.Warnings, true),
            ("timing", TablePages.More, false), ("pit", TablePages.More, false), ("lapped", TablePages.More, false), ("gapcolors", TablePages.More, false), ("colheadings", TablePages.More, false), ("datacols", TablePages.More, false), ("league", TablePages.More, false)),
        Regions = new Dictionary<string, string>
        {
            ["title"] = "title",
            ["headings"] = "showHeader",
            ["myrow"] = "myRow",
            ["flag"] = "flagBanner",
            ["rows"] = "ahead",
            ["pins"] = PinnedRows.Most.Key,
            ["lapwarn"] = LappingWarning.On.Key,
        },
    };
}
