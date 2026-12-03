using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class GForceEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow")),
            new("shows", "Shows", HudTab.Layout, true,
                O("best") with { ShowIf = o => o.Choice("style") != Widgets.GForceWidget.Bars },
                O("tiles") with { ShowIf = o => o.Choice("style") == Widgets.GForceWidget.Circle },
                O("peak") with { ShowIf = o => o.Choice("style") == Widgets.GForceWidget.Bars },
                O("footer") with { ShowIf = o => o.Choice("style") == Widgets.GForceWidget.Bars },
                O("verdict") with { ShowIf = o => o.Choice("style") == Widgets.GForceWidget.Compare }),
        },
    };
}
