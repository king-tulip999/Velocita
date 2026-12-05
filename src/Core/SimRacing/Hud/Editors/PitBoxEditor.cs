using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class PitBoxEditor
{
    private static Func<HudOptions, bool> Is(params string[] styles) => o => styles.Contains(o.Choice("style"));

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow")),
            new("show", "Show", HudTab.Content, true,
                O("chip") with { ShowIf = o => o.Bool("titleRow") },
                O("verdict") with { ShowIf = Is(Widgets.PitBoxWidget.Summary, Widgets.PitBoxWidget.Countdown, Widgets.PitBoxWidget.Limiter, Widgets.PitBoxWidget.Lollipop) },
                O("rejoin") with { ShowIf = Is(Widgets.PitBoxWidget.Summary, Widgets.PitBoxWidget.Stop) },
                O("lane") with { ShowIf = Is(Widgets.PitBoxWidget.Countdown) },
                O("numbers") with { ShowIf = o => o.Choice("style") == Widgets.PitBoxWidget.Lane || o.Choice("style") == Widgets.PitBoxWidget.Countdown && o.Bool("lane") },
                O("speedBar") with { ShowIf = Is(Widgets.PitBoxWidget.Lane) },
                O("laneStats") with { ShowIf = Is(Widgets.PitBoxWidget.Lane) }),
        },
    };
}
