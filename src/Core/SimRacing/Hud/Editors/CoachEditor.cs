using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class CoachEditor
{
    private static Func<HudOptions, bool> Is(string style) => o => o.Choice("style") == style;

    private static bool Calls(HudOptions o) => o.Choice("style") is Widgets.CoachWidget.Strip or Widgets.CoachWidget.Call;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"),
                O("titleRow") with { ShowIf = o => !Calls(o) },
                O("callSize") with { ShowIf = Calls },
                O("direction") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("zoom") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("straights") with { ShowIf = Is(Widgets.CoachWidget.Debrief) },
                O("listed") with { ShowIf = o => Is(Widgets.CoachWidget.Debrief)(o) && o.Bool("lost") },
                O("beep"), O("volume") with { ShowIf = o => o.Bool("beep") }),
            new("show", "Show", HudTab.Content, true,
                O("pace") with { ShowIf = Is(Widgets.CoachWidget.Strip) },
                O("pedals") with { ShowIf = Is(Widgets.CoachWidget.Strip) },
                O("next") with { ShowIf = Is(Widgets.CoachWidget.Strip) },
                O("boards") with { ShowIf = Calls },
                O("result") with { ShowIf = Is(Widgets.CoachWidget.Strip) },
                O("key") with { ShowIf = o => (Is(Widgets.CoachWidget.Strip)(o) || Is(Widgets.CoachWidget.Compare)(o)) && o.Bool("titleRow") },
                O("cost") with { ShowIf = Is(Widgets.CoachWidget.Call) },
                O("offset") with { ShowIf = o => Is(Widgets.CoachWidget.RacingLine)(o) && o.Bool("titleRow") },
                O("chips") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("grid") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("speed") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("legend") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("rows") with { ShowIf = Is(Widgets.CoachWidget.Compare) },
                O("map") with { ShowIf = Is(Widgets.CoachWidget.Debrief) },
                O("lost") with { ShowIf = Is(Widgets.CoachWidget.Debrief) },
                O("gained") with { ShowIf = Is(Widgets.CoachWidget.Debrief) },
                O("turnsDone") with { ShowIf = Is(Widgets.CoachWidget.Debrief) },
                O("brakeBar") with { ShowIf = o => o.Choice("style") is Widgets.CoachWidget.Card or Widgets.CoachWidget.RacingLine },
                O("grades") with { ShowIf = o => o.Choice("style") is Widgets.CoachWidget.Card || Is(Widgets.CoachWidget.Debrief)(o) && o.Bool("map") }),
            new("colors", "Colors", HudTab.Content, false,
                O("you") with { ShowIf = o => o.Choice("style") is Widgets.CoachWidget.Strip or Widgets.CoachWidget.RacingLine or Widgets.CoachWidget.Compare },
                O("best") with { ShowIf = o => o.Choice("style") is Widgets.CoachWidget.Strip or Widgets.CoachWidget.Compare },
                O("brakeColor") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("partColor") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("fullColor") with { ShowIf = Is(Widgets.CoachWidget.RacingLine) },
                O("lostColor") with { ShowIf = Is(Widgets.CoachWidget.Debrief) },
                O("gainedColor") with { ShowIf = Is(Widgets.CoachWidget.Debrief) }),
        },
    };
}
