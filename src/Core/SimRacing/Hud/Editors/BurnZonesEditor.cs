using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class BurnZonesEditor
{
    private static Func<HudOptions, bool> Is(params string[] styles) => o => styles.Contains(o.Choice("style"));

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow")),
            new("show", "Show", HudTab.Content, true,
                O("target") with { ShowIf = o => Is(Widgets.BurnZonesWidget.Bar, Widgets.BurnZonesWidget.Gears)(o) && o.Bool("titleRow") },
                O("turns") with { ShowIf = Is(Widgets.BurnZonesWidget.Map, Widgets.BurnZonesWidget.Bar) },
                O("share") with { ShowIf = Is(Widgets.BurnZonesWidget.Map) },
                O("legend") with { ShowIf = Is(Widgets.BurnZonesWidget.Map, Widgets.BurnZonesWidget.Bar) },
                O("tiles") with { ShowIf = Is(Widgets.BurnZonesWidget.Map) },
                O("sectors") with { ShowIf = Is(Widgets.BurnZonesWidget.Bar) },
                O("tip") with { ShowIf = Is(Widgets.BurnZonesWidget.Bar) },
                O("liftList") with { ShowIf = Is(Widgets.BurnZonesWidget.Bar) },
                O("saved") with { ShowIf = o => Is(Widgets.BurnZonesWidget.Bar)(o) || Is(Widgets.BurnZonesWidget.Map)(o) && o.Bool("tiles") },
                O("rate") with { ShowIf = Is(Widgets.BurnZonesWidget.Gears) },
                O("shift") with { ShowIf = Is(Widgets.BurnZonesWidget.Gears) },
                O("foot") with { ShowIf = Is(Widgets.BurnZonesWidget.Gears) }),
        },
    };
}
