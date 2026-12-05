using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class StreamCoverEditor
{
    private static Func<HudOptions, bool> Is(params string[] styles) => o => styles.Contains(o.Choice("style"));

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("picture") with { ShowIf = Is(Widgets.StreamCoverWidget.Picture) }),
            new("show", "Show", HudTab.Content, true,
                O("countdown"),
                O("info") with { ShowIf = Is(Widgets.StreamCoverWidget.Wordmark, Widgets.StreamCoverWidget.Scan, Widgets.StreamCoverWidget.Picture) },
                O("live") with { ShowIf = Is(Widgets.StreamCoverWidget.Hatched) },
                O("clock") with { ShowIf = Is(Widgets.StreamCoverWidget.Hatched) },
                O("lock") with { ShowIf = Is(Widgets.StreamCoverWidget.Hatched) },
                O("license") with { ShowIf = Is(Widgets.StreamCoverWidget.Card) },
                O("stats") with { ShowIf = Is(Widgets.StreamCoverWidget.Card) },
                O("footer") with { ShowIf = Is(Widgets.StreamCoverWidget.Card) }),
        },
    };
}
