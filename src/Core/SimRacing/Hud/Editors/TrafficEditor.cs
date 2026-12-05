using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class TrafficEditor
{
    private static bool Is(HudOptions o, string style) => o.Choice("style") == style;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow"), O("window"), O("max"), O("sameClass"), O("hero"),
                O("legend") with { ShowIf = o => Is(o, Widgets.TrafficWidget.Ladder) },
                O("highlight") with { ShowIf = o => Is(o, Widgets.TrafficWidget.Ladder) || Is(o, Widgets.TrafficWidget.Chevrons) },
                O("scaleLabels") with { ShowIf = o => Is(o, Widgets.TrafficWidget.Timeline) },
                O("corner")),
        },
    };
}
