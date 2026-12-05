using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class AlertsEditor
{
    private static bool Not(HudOptions o, params string[] styles) => Array.IndexOf(styles, o.Choice("style")) < 0;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"),
                O("max") with { ShowIf = o => Not(o, Widgets.AlertsWidget.Glow) },
                O("repeats") with { ShowIf = o => Not(o, Widgets.AlertsWidget.Log, Widgets.AlertsWidget.Glow) },
                O("timeBar") with { ShowIf = o => Not(o, Widgets.AlertsWidget.Log, Widgets.AlertsWidget.Glow) }),
            new("arrive", "New alerts", HudTab.Layout, true, O(Widgets.AlertsWidget.ArriveKey) with { ShowIf = o => Not(o, Widgets.AlertsWidget.Log, Widgets.AlertsWidget.Glow, Widgets.AlertsWidget.Banner, Widgets.AlertsWidget.Icons) }),
            new("flash", "Flashing", HudTab.Layout, true, O("flashSpeed"), O("flashColor")),
            new("priority", "Priority", HudTab.Content, false, O("urgent"), O("quiet")),
        },
    };
}
