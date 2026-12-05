using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class LapSpreadEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow"),
                O("youLabel") with { ShowIf = o => o.Choice("style") == LapSpreadWidget.Histogram },
                O("paceLine") with { ShowIf = o => o.Choice("style") != LapSpreadWidget.Ranking }),
            new("pace", "Lap times", HudTab.Content, true, O("basis"),
                O("laps") with { ShowIf = o => o.Choice("basis") == LapSpreadWidget.Pace }),
            new("top", "Cars shown", HudTab.Content, true, O("top10")),
            new("cars", "Classes shown", HudTab.Content, true,
                new ClassFilterSetting() { ShowIf = o => o.Choice("style") is LapSpreadWidget.Dots or LapSpreadWidget.Boxes }),
        },
    };
}
