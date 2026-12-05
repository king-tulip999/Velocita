using static Core.SimRacing.Hud.Editors.FieldSettings;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class StandingsEditor
{
    private static readonly MergedSetting TitleRow = new("titleRow", "Title row", new[] { "title", "progress" }, new MergedChoice[]
    {
        new("Off", V(("title", false))),
        new("On", V(("title", true), ("progress", false)), "Session name and time or laps left"),
        new("On + progress", V(("title", true), ("progress", true)), "With a session progress bar under it"),
    });

    private static readonly MergedSetting Grouping = new("grouping", "Group by class", new[] { "group", "classOrder" }, new MergedChoice[]
    {
        new("Off", V(("group", false)), "One list, overall positions"),
        new("By leader", V(("group", true), ("classOrder", "position")), "Multiclass: one block per class, in their leaders' order"),
        new("Fastest first", V(("group", true), ("classOrder", "fastest")), "Multiclass: one block per class, the fastest class first"),
    });

    private static bool Grouped(HudOptions o) => o.Bool("group");

    private static bool IsTable(HudOptions o) => o.Choice("style") == Widgets.StandingsWidget.Table;

    private static bool NotLine(HudOptions o) => o.Choice("style") != Widgets.StandingsWidget.GapLine;

    public static readonly HudEditorDef Def = new()
    {
        Groups = TablePages.Arrange(new HudGroup[]
        {
            TableLooksSettings.Presets(TableLooksSettings.StandingsPresets, null),
            new("columns", "Columns", HudTab.Content, true, new PickerSetting("columns", ColumnCategories) { ShowIf = IsTable }),
            TableLooksSettings.Headings(IsTable, null),
            TableLooksSettings.Cells(null),
            new("names", "Driver names", HudTab.Layout, true, O("nameFormat") with { Sample = format => Race.RaceFormat.Name("Lucía Fernández", format), ShowIf = IsTable }, O("noDigits") with { ShowIf = IsTable }, O("badgeFormat") with { ShowIf = Has("columns", "badge") }),
            new("timing", "Times and gaps", HudTab.Layout, false, O("gapTo") with { ShowIf = NotLine }, O("gapClick") with { ShowIf = o => IsTable(o) && o.Bool("showHeader") && o.Columns("columns").Contains("gap") }, O("timeFormat") with { ShowIf = IsTable }, O("decimals") with { ShowIf = NotLine }, O("lastLaps") with { ShowIf = Has("columns", "last") }, O("avgLaps") with { ShowIf = Has("columns", "avglap") },
                O("pitShow") with { ShowIf = Has("columns", "pit") }, O("pitTime") with { ShowIf = Has("columns", "pit") }),
            new("rows", "Your class", HudTab.Layout, true, O("top") with { ShowIf = NotLine }, O("around") with { ShowIf = NotLine }, O("divider") with { ShowIf = IsTable }),
            new("cars", "Other classes", HudTab.Content, true, new ClassFilterSetting(), new ClassSwitchKeySetting(), Grouping with { ShowIf = NotLine }, O("otherTop") with { ShowIf = o => NotLine(o) && Grouped(o), InlineHelp = true }, O("otherRows") with { ShowIf = o => NotLine(o) && Grouped(o), InlineHelp = true },
                O("classInfo") with { ShowIf = o => IsTable(o) && Grouped(o), Label = "Class headings" }, O(Widgets.TableLooks.ClassHeadLook.Key) with { ShowIf = o => IsTable(o) && Grouped(o) }, O("cycle"), O("cycleSeconds") with { ShowIf = o => o.Bool("cycle") }),
            new("layout", "Table", HudTab.Layout, true, O("style"), O("stripes") with { ShowIf = IsTable }, O("retired"),
                O("brackets") with { ShowIf = IsTable }, O("bracketGap") with { ShowIf = o => IsTable(o) && o.Bool("brackets") }),
            new("classes", "Class colors", HudTab.Layout, true, O("classRows") with { ShowIf = IsTable }, O("classBorder") with { ShowIf = IsTable }, O("classNames") with { ShowIf = IsTable }),
            new("beside", "Beside the row", HudTab.Layout, true, O("marks") with { ShowIf = NotLine }, O("flagMarks") with { ShowIf = IsTable }),
            new("league", "League tags", HudTab.Layout, false, O("proAm"), O("medals")),
            new("header", "Title and info bars", HudTab.Content, true, TitleRow, O("showHeader") with { ShowIf = IsTable }, InfoBars),
        }.Concat(RowLooksSettings.Groups(IsTable)).Append(TableLooksSettings.Rows(IsTable)).Concat(FieldDataSettings.Standings(IsTable)),
            ("colpresets", TablePages.Shows, true), ("columns", TablePages.Shows, true), ("rows", TablePages.Shows, true), ("cars", TablePages.Shows, true), ("pins", TablePages.Shows, true), ("header", TablePages.Shows, true),
            ("layout", TablePages.Look, true), ("tablerows", TablePages.Look, true), ("names", TablePages.Look, true), ("classes", TablePages.Look, true), ("carcells", TablePages.Look, true), ("myrowlook", TablePages.Look, true), ("rowcolors", TablePages.Look, false),
            ("beside", TablePages.Warnings, true), ("closing", TablePages.Warnings, true), ("moves", TablePages.Warnings, true),
            ("timing", TablePages.More, false), ("lapped", TablePages.More, false), ("gapcolors", TablePages.More, false), ("colheadings", TablePages.More, false), ("datacols", TablePages.More, false), ("league", TablePages.More, false)),
        Regions = new Dictionary<string, string>
        {
            ["title"] = "titleRow",
            ["headings"] = "showHeader",
            ["myrow"] = "myRow",
            ["classhead"] = "classInfo",
            ["divider"] = "divider",
            ["rows"] = "top",
        },
    };
}
