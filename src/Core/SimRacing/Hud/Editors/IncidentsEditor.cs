using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class IncidentsEditor
{
    private static bool Is(HudOptions o, string a, string b) => o.Choice("style") is var s && (s == a || s == b);

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"),
                O("titleRow") with { ShowIf = o => o.Choice("style") != Widgets.IncidentsWidget.Line },
                O("count") with { ShowIf = o => o.Choice("style") == Widgets.IncidentsWidget.Budget },
                O("titleLap") with { ShowIf = o => Is(o, Widgets.IncidentsWidget.Budget, Widgets.IncidentsWidget.Chips) && o.Bool("titleRow") },
                O("left"),
                O("budgetBar") with { ShowIf = o => o.Choice("style") != Widgets.IncidentsWidget.Timeline },
                O("latest") with { ShowIf = o => o.Choice("style") == Widgets.IncidentsWidget.Line },
                O("pinPoints") with { ShowIf = o => o.Choice("style") == Widgets.IncidentsWidget.Timeline }),
        },
    };
}
