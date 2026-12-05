using static Core.SimRacing.Hud.Editors.FieldSettings;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class FuelEditor
{
    private static bool BarShown(HudOptions o) => Has("parts", "gauge")(o) || Has("parts", "shape")(o);

    private static bool ByLaps(HudOptions o) => BarShown(o) && o.Choice("barColors") == "laps";

    private static bool TrendShown(HudOptions o) => o.Bool("trendArrow") && o.Bool("title") || Has("parts", "header")(o) && Has("head", "trend")(o) || Has("parts", "figures")(o) && Has("top", "trend")(o);

    public static readonly HudEditorDef Def = new()
    {
        ContentTitle = "Sections",
        Groups = TablePages.Arrange(new HudGroup[]
        {
            new("look", "Title and edges", HudTab.Layout, true, O("title"), O("statusEdge")),
            new("gauge", "Laps of fuel", HudTab.Layout, true, O("lead") with { ShowIf = Has("parts", "gauge") }, O("verdict") with { ShowIf = Has("parts", "gauge") }, O("tankCaption") with { ShowIf = Has("parts", "gauge") }),
            new("bar", "Fuel bar colors", HudTab.Layout, false, O("barColors") with { ShowIf = BarShown }, O("barAmber") with { ShowIf = ByLaps }, O("barRed") with { ShowIf = ByLaps }),
            new("trend", "Use trend", HudTab.Layout, false, O("trendArrow") with { ShowIf = o => o.Bool("title") }, O("trendLaps") with { ShowIf = TrendShown }),
            new("recent", "Your recent laps", HudTab.Layout, false, O("saveLine") with { ShowIf = Has("parts", "laps") }),
            new("shape", "Tank shape", HudTab.Layout, true, O("tankShape") with { ShowIf = Has("parts", "shape") }),
            new("rates", "Rates", HudTab.Layout, true, O("avgLaps") with { ShowIf = o => Has("parts", "grid")(o) && Has("gridRows", "avgN")(o) }),
            new("parts", "Sections", HudTab.Content, true, new PickerSetting("parts", NoCategories)),
            new("shows", "In the sections", HudTab.Content, true,
                new PickerSetting("head", NoCategories) { ShowIf = Has("parts", "header") },
                new PickerSetting("gridRows", NoCategories) { ShowIf = Has("parts", "grid") },
                new PickerSetting("gridCols", NoCategories) { ShowIf = Has("parts", "grid") },
                new PickerSetting("top", new HudCategory[]
                {
                    new("Tank", "level", "laps", "time"),
                    new("Rates", "perlap", "last", "max", "trend"),
                    new("To the flag", "togo", "tofinish", "surplus", "atflag"),
                    new("Stops", "add", "stops", "window", "pitexit"),
                }) { ShowIf = Has("parts", "figures") },
                new PickerSetting("cols", NoCategories) { ShowIf = Has("parts", "table") },
                new PickerSetting("rows", NoCategories) { ShowIf = Has("parts", "table") }),
        }, ("parts", TablePages.Shows, true), ("shows", TablePages.Shows, true), ("gauge", TablePages.Shows, true), ("recent", TablePages.Shows, false), ("rates", TablePages.Shows, true), ("look", TablePages.Look, true), ("bar", TablePages.Look, true), ("shape", TablePages.Look, true), ("trend", TablePages.More, false)),
        Regions = new Dictionary<string, string> { ["title"] = "title" },
    };
}
