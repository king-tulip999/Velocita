using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class TrafficEditor
{
    private static bool Timeline(HudOptions o) => o.Choice("style") == Widgets.TrafficWidget.Timeline;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow"), O("window"), O("max"), O("sameClass"), O("hero"),
                O("legend") with { ShowIf = o => !Timeline(o) }, O("highlight") with { ShowIf = o => !Timeline(o) }, O("scaleLabels") with { ShowIf = Timeline }),
        },
    };
}
