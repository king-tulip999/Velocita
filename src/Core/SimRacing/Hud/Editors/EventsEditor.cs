using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class EventsEditor
{
    private static bool Is(HudOptions o, string style) => o.Choice("style") == style;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow") with { ShowIf = o => !Is(o, Widgets.EventsWidget.TickerLook) }, O("count"),
                O("timeLeft") with { ShowIf = o => !Is(o, Widgets.EventsWidget.TickerLook) },
                O("newest") with { ShowIf = o => Is(o, Widgets.EventsWidget.ListLook) },
                O("fade") with { ShowIf = o => Is(o, Widgets.EventsWidget.ListLook) }),
            new("kinds", "Events shown", HudTab.Content, true, O("kinds")),
        },
    };
}
