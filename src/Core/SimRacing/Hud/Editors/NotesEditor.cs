using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class NotesEditor
{
    private static bool Bare(HudOptions o) => Widgets.NotesWidget.Bare(o.Choice("style"));

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[] { new("main", null, HudTab.Layout, true, O("style"), O("titleRow") with { ShowIf = o => !Bare(o) }, O("ahead"),
            O("onlyNext") with { ShowIf = o => o.Choice("style") is Widgets.NotesWidget.Countdown or Widgets.NotesWidget.Strip or Widgets.NotesWidget.List }, O("general"),
            O("tag") with { ShowIf = o => !Bare(o) && o.Bool("titleRow") },
            O("progress") with { ShowIf = o => o.Choice("style") is Widgets.NotesWidget.Countdown or Widgets.NotesWidget.Ticker },
            O("icons")) },
    };
}
