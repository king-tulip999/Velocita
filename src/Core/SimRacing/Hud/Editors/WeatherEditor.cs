using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class WeatherEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("look"), O("titleRow") with { ShowIf = o => o.Choice("look") != Widgets.WeatherWidget.StripLook },
                O("temp"), O("wetLevel"), O("wind"), O("turn") with { ShowIf = o => o.Bool("wind") }, O("wetBar") with { ShowIf = o => o.Choice("look") != Widgets.WeatherWidget.StripLook }),
            new("show", "Show", HudTab.Content, true, O("sky"),
                O("windWord") with { ShowIf = o => o.Bool("wind") },
                O("north") with { ShowIf = o => o.Bool("wind") && o.Choice("look") != Widgets.WeatherWidget.StripLook },
                O("carried") with { ShowIf = o => o.Choice("look") != Widgets.WeatherWidget.StripLook && o.Columns("rows").Contains("rubber") }),
            new("rows", "Rows", HudTab.Content, true, O("rows") with { ShowIf = o => o.Choice("look") != Widgets.WeatherWidget.StripLook }),
        },
        Regions = new Dictionary<string, string> { ["wetBar"] = "wetBar" },
    };
}
