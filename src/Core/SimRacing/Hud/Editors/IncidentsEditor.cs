using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class IncidentsEditor
{
    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"),
                O("titleRow") with { ShowIf = o => o.Choice("style") != Widgets.IncidentsWidget.Line },
                O("count") with { ShowIf = o => o.Choice("style") == Widgets.IncidentsWidget.Budget },
                O("titleLap") with { ShowIf = o => o.Choice("style") is Widgets.IncidentsWidget.Budget or Widgets.IncidentsWidget.Chips or Widgets.IncidentsWidget.Strikes or Widgets.IncidentsWidget.Gauge && o.Bool("titleRow") },
                O("left"),
                O("budgetBar") with { ShowIf = o => o.Choice("style") is Widgets.IncidentsWidget.Budget or Widgets.IncidentsWidget.Chips or Widgets.IncidentsWidget.Line },
                O("latest") with { ShowIf = o => o.Choice("style") == Widgets.IncidentsWidget.Line },
                O("pinPoints") with { ShowIf = o => o.Choice("style") == Widgets.IncidentsWidget.Timeline },
                O("split") with { ShowIf = o => Widgets.IncidentsWidget.Splits(o.Choice("style")) }),
        },
    };
}
