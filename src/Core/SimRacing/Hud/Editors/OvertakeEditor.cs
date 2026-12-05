using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class OvertakeEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"),
                O("titleRow") with { ShowIf = o => o.Choice("style") == Widgets.OvertakeWidget.Card },
                O("within"), O("sameClass"),
                O("gain") with { ShowIf = o => o.Choice("style") == Widgets.OvertakeWidget.Banner },
                O("likely") with { ShowIf = o => o.Choice("style") == Widgets.OvertakeWidget.Banner },
                O("edge") with { ShowIf = o => o.Choice("style") == Widgets.OvertakeWidget.Edge },
                O("length") with { ShowIf = o => o.Choice("style") == Widgets.OvertakeWidget.Edge },
                O("speed")),
        },
    };
}
