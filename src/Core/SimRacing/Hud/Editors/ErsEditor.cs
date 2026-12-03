using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class ErsEditor
{
    private static bool Style(HudOptions o, string style) => o.Choice("style") == style;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow")),
            new("shows", "Shows", HudTab.Layout, true, O("status"), O("tiles"),
                O("chart") with { ShowIf = o => Style(o, Widgets.ErsWidget.Battery) },
                O("boostLeft") with { ShowIf = o => Style(o, Widgets.ErsWidget.PushToPass) },
                O("drs") with { ShowIf = o => Style(o, Widgets.ErsWidget.PushToPass) },
                O("verdict") with { ShowIf = o => Style(o, Widgets.ErsWidget.PushToPass) }),
        },
    };
}
