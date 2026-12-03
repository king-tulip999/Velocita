using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class ControlsEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"),
                O("titleRow"),
                O("hold"),
                O("stay") with { ShowIf = o => o.Choice("style") == Widgets.ControlsWidget.Strip }),
            new("shows", "Shows", HudTab.Layout, true,
                O("sinceStart") with { ShowIf = o => o.Choice("style") == Widgets.ControlsWidget.Strip },
                O("stepTag") with { ShowIf = o => o.Choice("style") != Widgets.ControlsWidget.Strip },
                O("before") with { ShowIf = o => o.Choice("style") == Widgets.ControlsWidget.Big },
                O("scale") with { ShowIf = o => o.Choice("style") == Widgets.ControlsWidget.Big },
                O("history") with { ShowIf = o => o.Choice("style") == Widgets.ControlsWidget.Knob },
                O("footer") with { ShowIf = o => o.Choice("style") != Widgets.ControlsWidget.Knob }),
        },
    };
}
