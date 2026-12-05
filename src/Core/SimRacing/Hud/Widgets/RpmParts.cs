using Core.SimRacing.Hud.Editors;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Widgets;

internal static class RpmParts
{
    private static bool Rpm(HudOptions o) => o.Choice("look") != "number";

    private static bool Set(HudOptions o, string set) => Rpm(o) && o.Choice(RpmOptions.LightsKey) == set;

    private static bool Ticks(HudOptions o) => RpmOptions.HasTicks(o.Choice("look"));

    private static bool TicksOn(HudOptions o) => Ticks(o) && o.Choice(RpmOptions.TicksKey) != RpmOptions.TicksNone;

    private static HudGroup Colors(Func<HudOptions, bool> rpm) => new("rpmColors", "RPM gauge colors", HudTab.Layout, true, new HudSetting[] { O("lights") with { ShowIf = rpm } }
        .Concat(InputsEditor.Zones(o => rpm(o) && o.Choice(RpmOptions.LightsKey) == RpmOptions.Zones))
        .Append(O(RpmOptions.FadeFromKey) with { ShowIf = o => rpm(o) && o.Choice(RpmOptions.LightsKey) == RpmOptions.Fade })
        .Append(O(RpmOptions.FadeToKey) with { ShowIf = o => rpm(o) && o.Choice(RpmOptions.LightsKey) == RpmOptions.Fade })
        .Append(InputsEditor.EachLight(o => rpm(o) && o.Choice(RpmOptions.LightsKey) == RpmOptions.Each))
        .Append(O(RpmOptions.BlinkKey) with { ShowIf = rpm }).ToArray());

    public static readonly HudEditorDef GearEditor = new()
    {
        Groups = new HudGroup[]
        {
            new("main", "Gear", HudTab.Layout, true, O("look"), O("speed"), O("rpm") with { ShowIf = o => o.Choice("look") is "dial" or "number" }, O("window") with { ShowIf = Rpm }),
            Colors(Rpm),
            new("needle", "Needle and ticks", HudTab.Layout, true, O(RpmOptions.NeedleKey) with { ShowIf = o => RpmOptions.HasNeedle(o.Choice("look")) },
                O(RpmOptions.TicksKey) with { ShowIf = Ticks },
                O(RpmOptions.TickLabelsKey) with { ShowIf = o => TicksOn(o) && RpmOptions.HasTickNumbers(o.Choice("look")) },
                O(RpmOptions.TickLengthKey) with { ShowIf = TicksOn }),
            new("rpmMotion", "Shift flash and start-up", HudTab.Layout, true, O(RpmOptions.FlashKey) with { ShowIf = Rpm }, O(RpmOptions.SweepKey) with { ShowIf = Rpm }),
            new("gearInk", "Gear color", HudTab.Layout, true, O(RpmOptions.GearInkKey), InputsEditor.GearColors(o => o.Choice(RpmOptions.GearInkKey) == RpmOptions.InkGear)),
            new("perCar", "Per car", HudTab.Layout, true, O(RpmOptions.MemoryKey)),
        },
    };

    public static readonly HudEditorDef ShiftEditor = new()
    {
        Groups = new HudGroup[]
        {
            new("main", "Shift lights", HudTab.Layout, true, O("size"), O("look"), O("flash")),
            Colors(_ => true),
            new("rpmMotion", "Shift flash and start-up", HudTab.Layout, true, O(RpmOptions.FlashKey) with { ShowIf = o => o.Bool("flash") }, O(RpmOptions.SweepKey)),
            new("perCar", "Per car", HudTab.Layout, true, O(RpmOptions.MemoryKey)),
        },
    };
}
