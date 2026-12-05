using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class RejoinEditor
{
    private static bool Is(HudOptions o, string style) => o.Choice("style") == style;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow"), O("gap"), O("slow"),
                O("advice") with { ShowIf = o => Is(o, Widgets.RejoinWidget.Countdown) || Is(o, Widgets.RejoinWidget.Line) || Is(o, Widgets.RejoinWidget.Lane) },
                O("highlight") with { ShowIf = o => Is(o, Widgets.RejoinWidget.Countdown) },
                O("fasterNote") with { ShowIf = o => Is(o, Widgets.RejoinWidget.Countdown) },
                O("scaleLabels") with { ShowIf = o => Is(o, Widgets.RejoinWidget.Line) || Is(o, Widgets.RejoinWidget.Lane) },
                O("goIn") with { ShowIf = o => !Is(o, Widgets.RejoinWidget.Countdown) }),
        },
    };
}
