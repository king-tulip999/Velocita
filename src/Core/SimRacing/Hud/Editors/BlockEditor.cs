using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class BlockEditor
{
    private static bool Colored(HudOptions o) => o.Number("warn") != 0 || o.Number("crit") != 0;

    private static IReadOnlyDictionary<string, string> Start(HudOptions o) =>
        Colored(o) ? V() : V(("warn", Math.Round((o.Number("min") + o.Number("max")) / 2, 1)));

    private static readonly MergedSetting Coloring = new("coloring", "Color when", new[] { "above", "warn", "crit" }, new MergedChoice[]
    {
        new("Off", V(("warn", 0), ("crit", 0)), "The number keeps its color"),
        new("Above", V(("above", true)), "Amber past Warning, red past Critical, going up") { Also = Start },
        new("Below", V(("above", false)), "Amber past Warning, red past Critical, going down") { Also = Start },
    });

    public static readonly HudEditorDef Def = new()
    {
        Groups = new HudGroup[]
        {
            new("value", "Value", HudTab.Layout, true, O("source"), O("decimals") with { InlineHelp = true }, O("visual"), O("percent") with { ShowIf = o => o.Choice("visual") == "bar" },
                O("spark") with { ShowIf = o => o.Choice("visual") == "number" }, O("marks") with { ShowIf = o => Widgets.BlockWidget.Scaled(o.Choice("visual")) }),
            new("range", "Scale", HudTab.Layout, true, O("min") with { ShowIf = o => o.Choice("visual") != "number" }, O("max") with { ShowIf = o => o.Choice("visual") != "number" }),
            new("coloring", "Coloring", HudTab.Layout, false, Coloring, O("warn") with { ShowIf = Colored }, O("crit") with { ShowIf = Colored }, O("stripe") with { ShowIf = Colored }),
        },
    };
}
