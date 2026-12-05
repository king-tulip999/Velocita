using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class WeatherEditor
{
    private static bool Is(HudOptions o, params string[] looks) => looks.Contains(o.Choice("look"));

    private static bool Panel(HudOptions o) => Is(o, WeatherWidget.PanelLook);

    private static bool Windy(HudOptions o) => Is(o, WeatherWidget.PanelLook, WeatherWidget.StripLook) && o.Bool("wind");

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("look"), O("titleRow") with { ShowIf = Panel },
                O("temp"), O("wetLevel") with { ShowIf = o => !(Is(o, WeatherWidget.StripLook) && !o.Bool("sky")) }, O("wind") with { ShowIf = o => Is(o, WeatherWidget.PanelLook, WeatherWidget.StripLook) },
                O("turn") with { ShowIf = o => Windy(o) || Is(o, WeatherWidget.ChipsLook) }, O("wetBar") with { ShowIf = Panel }),
            new("icons", "Icons", HudTab.Layout, true, O(WeatherWidget.IconsKey) with { ShowIf = o => Is(o, WeatherWidget.ChipsLook) || o.Bool("sky") }),
            new("show", "Show", HudTab.Content, true, O("sky") with { ShowIf = o => Is(o, WeatherWidget.PanelLook, WeatherWidget.StripLook) },
                O("windWord") with { ShowIf = Windy },
                O("north") with { ShowIf = o => Panel(o) && o.Bool("wind") },
                O("carried") with { ShowIf = o => Panel(o) && o.Columns("rows").Contains("rubber") },
                O("trendArrow") with { ShowIf = o => !Panel(o) || o.Columns("rows").Contains("track") }),
            new("rows", "Rows", HudTab.Content, true, O("rows") with { ShowIf = Panel }),
        },
        Regions = new Dictionary<string, string> { ["wetBar"] = "wetBar" },
    };
}
