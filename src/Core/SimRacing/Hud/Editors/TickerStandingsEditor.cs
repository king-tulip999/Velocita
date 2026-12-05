using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class TickerStandingsEditor
{
    private static bool Strip(HudOptions o) => o.Choice("style") is TickerStandingsWidget.Ticker or TickerStandingsWidget.Scroll;

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("main", null, HudTab.Layout, true, O("style"), O("titleRow"),
                O("names") with { ShowIf = Strip },
                O("nameFormat") with { ShowIf = o => Strip(o) && o.Bool("names"), Sample = format => Race.RaceFormat.Name("Lucía Fernández", format) },
                O("fastest") with { ShowIf = Strip },
                O("speed") with { ShowIf = o => o.Choice("style") == TickerStandingsWidget.Scroll },
                O("classDividers") with { ShowIf = Strip },
                O("gapSpacing") with { ShowIf = Strip },
                O("myLastLap") with { ShowIf = o => o.Choice("style") == TickerStandingsWidget.Around },
                O("perClass") with { ShowIf = o => o.Choice("style") == TickerStandingsWidget.Classes }),
            new("friends", "Friends", HudTab.Layout, true, O("friends") with { ShowIf = Strip },
                new FriendsSetting { ShowIf = o => Strip(o) && o.Bool("friends"), Label = "Friends", Help = "Car numbers or names, separated by commas. One list for the whole overlay: maps, relative, standings and horizontal standings" },
                O("friendColor") with { ShowIf = o => Strip(o) && o.Bool("friends") }),
            new("cars", "Classes shown", HudTab.Content, true,
                new ClassFilterSetting() { ShowIf = o => o.Choice("style") != TickerStandingsWidget.Around }),
        },
    };
}
