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
                O("best") with { ShowIf = o => o.Choice("style") is Widgets.GForceWidget.Circle or Widgets.GForceWidget.Compare },
                O("tiles") with { ShowIf = o => o.Choice("style") is Widgets.GForceWidget.Circle or Widgets.GForceWidget.Level },
                O("trail") with { ShowIf = o => Widgets.GForceWidget.Circled(o.Choice("style")) },
                O("maxRings") with { ShowIf = o => Widgets.GForceWidget.Circled(o.Choice("style")) },
                O("peak") with { ShowIf = o => o.Choice("style") == Widgets.GForceWidget.Bars },
                O("footer") with { ShowIf = o => o.Choice("style") == Widgets.GForceWidget.Bars },
                O("verdict") with { ShowIf = o => o.Choice("style") == Widgets.GForceWidget.Compare }),
        },
    };
}
