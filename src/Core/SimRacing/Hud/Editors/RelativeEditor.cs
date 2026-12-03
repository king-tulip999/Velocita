using static Core.SimRacing.Hud.Editors.FieldSettings;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class RelativeEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("layout", "Table", HudTab.Layout, true, O("ahead"), O("behind"), O("title"), O("showHeader"), O("stripes")),
            new("rows", "Rows", HudTab.Layout, true, MyRow, O("lapColors"), O("pitTag"), O("battleMark"), O("close") with { ShowIf = o => o.Bool("battleMark") }, O("nameFormat"), O("noDigits"),
                O("badgeFormat") with { ShowIf = Has("columns", "badge") }),
            new("timing", "Timing", HudTab.Layout, false, O("timeFormat"), O("decimals"), O("lastLaps") with { ShowIf = Has("columns", "last") }, O("avgLaps") with { ShowIf = Has("columns", "avglap") }),
            new("pit", "Pit", HudTab.Layout, false, O("pitShow") with { ShowIf = Has("columns", "pit") }, O("pitTime") with { ShowIf = Has("columns", "pit") }),
            new("colors", "Colors and flags", HudTab.Layout, false, FlagBorder, O("flagBanner"), O("marks"), O("classRows"), O("classBorder")),
            new("league", "League options", HudTab.Layout, true, O("proAm"), O("medals")),
            new("columns", "Columns", HudTab.Content, true, new PickerSetting("columns", ColumnCategories)),
            new("infobars", "Info bars", HudTab.Content, true, InfoBars),
            new("cars", "Which cars", HudTab.Content, true, new ClassFilterSetting(), O("hidePits")),
        },
        Regions = new Dictionary<string, string>
        {
            ["title"] = "title",
            ["headings"] = "showHeader",
            ["myrow"] = "myRow",
            ["flag"] = "flagBanner",
            ["rows"] = "ahead",
        },
    };
}
