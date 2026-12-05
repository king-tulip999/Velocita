using Core.SimRacing.Hud.Widgets;
using static Core.SimRacing.Hud.Editors.HudEditorDef;

namespace Core.SimRacing.Hud.Editors;

internal static class InputsEditor
{
    private static bool Dial(HudOptions o) => o.Choice("style") == InputsWidget.Dial;

    private static bool Rpm(HudOptions o) => Dial(o) && (o.Choice("tach") != Tach.Dial || InputsWidget.Parse(o).Rpm);

    private static bool PerGear(HudOptions o) => Rpm(o) && o.Choice("shiftPoint") == "gear";

    private static bool Set(HudOptions o, string set) => Rpm(o) && o.Choice(RpmOptions.LightsKey) == set;

    private static bool Needle(HudOptions o) => Rpm(o) && RpmOptions.HasNeedle(o.Choice("tach"));

    private static bool Ticks(HudOptions o) => Rpm(o) && RpmOptions.HasTicks(o.Choice("tach"));

    private static bool TickNumbers(HudOptions o) => Ticks(o) && RpmOptions.HasTickNumbers(o.Choice("tach")) && o.Choice(RpmOptions.TicksKey) != RpmOptions.TicksNone;

    private static bool TickLength(HudOptions o) => Ticks(o) && o.Choice(RpmOptions.TicksKey) != RpmOptions.TicksNone;

    private static bool Gear(HudOptions o) => Dial(o) && InputsWidget.Parse(o).Gear;

    private static bool Trace(HudOptions o) => InputsWidget.Parse(o).TraceGraph;

    private static bool Pedals(HudOptions o) => InputsWidget.Parse(o).AnyPedal;

    private static bool Wheel(HudOptions o) => Dial(o) && o.Choice("tach") == Tach.Dial && InputsWidget.Parse(o).Steering;

    private static bool Cuts(HudOptions o) => Trace(o) && InputsWidget.Parse(o).Abs;

    public static ColorsSetting PedalColors(Func<HudOptions, bool> when) => new("pedalColors", "Pedal colors", InputsOptions.PedalColorKeys) { Label = "Colors", Help = "Empty uses the theme's colors", ShowIf = when };

    public static OptionSetting[] Zones(Func<HudOptions, bool> when) => new[]
    {
        O(RpmOptions.GreenKey) with { ShowIf = when }, O(RpmOptions.GreenFromKey) with { ShowIf = when },
        O(RpmOptions.AmberKey) with { ShowIf = when }, O(RpmOptions.AmberFromKey) with { ShowIf = when },
        O(RpmOptions.RedKey) with { ShowIf = when }, O(RpmOptions.RedFromKey) with { ShowIf = when },
    };

    public static ColorsSetting EachLight(Func<HudOptions, bool> when) => new("lightColors", "Light colors", RpmOptions.LightKeys) { Label = "Colors", ShowIf = when };

    public static ColorsSetting GearColors(Func<HudOptions, bool> when) => new("gearColors", "Gear colors", RpmOptions.GearKeys) { Label = "Colors", ShowIf = when };

    public static readonly HudEditorDef Def = new()
    {
        Groups = TablePages.Arrange(new HudGroup[]
        {
            new("style", "Style", HudTab.Layout, true, O("style"), O("gearSide") with { ShowIf = o => Dial(o) && (InputsWidget.Parse(o).GearDial || o.Choice("tach") != Tach.Dial) }, O("tach") with { ShowIf = Dial }),
            new("shows", "Shows", HudTab.Layout, true, O("show"), O("pedalLabels") with { ShowIf = o => Dial(o) && Pedals(o) },
                O("pedalLook") with { ShowIf = o => Dial(o) && InputsWidget.Parse(o).AnyPedal },
                O("peak") with { ShowIf = o => Dial(o) && InputsWidget.Parse(o).Brake }),
            new("pedalInk", "Pedal colors", HudTab.Layout, false, PedalColors(Pedals),
                O(InputsOptions.BrakeShadeKey) with { ShowIf = o => Dial(o) && InputsWidget.Parse(o).Brake }),
            new("wheel", "Steering wheel", HudTab.Layout, false, O("wheel") with { ShowIf = Wheel }, O(InputsOptions.WheelColorKey) with { ShowIf = Wheel }),
            new("gearNumber", "Gear number", HudTab.Layout, false, O(InputsOptions.GearSizeKey) with { ShowIf = Gear }, O(InputsOptions.GearPlaceKey) with { ShowIf = Gear }),
            new("absTc", "ABS", HudTab.Layout, false, O(InputsOptions.CutLightsKey) with { ShowIf = Cuts }),
            new("rpm", "Shift point", HudTab.Layout, false, O("shiftPoint") with { ShowIf = Rpm },
                O("shift1") with { ShowIf = PerGear }, O("shift2") with { ShowIf = PerGear }, O("shift3") with { ShowIf = PerGear }, O("shift4") with { ShowIf = PerGear },
                O("shift5") with { ShowIf = PerGear }, O("shift6") with { ShowIf = PerGear }, O("shift7") with { ShowIf = PerGear }, O("shift8") with { ShowIf = PerGear },
                O("window") with { ShowIf = o => Rpm(o) && o.Choice("tach") != InputsOptions.RpmNumber }),
            new("rpmColors", "RPM gauge colors", HudTab.Layout, false, new HudSetting[] { O("lights") with { ShowIf = Rpm } }
                .Concat(Zones(o => Set(o, RpmOptions.Zones)))
                .Append(O(RpmOptions.FadeFromKey) with { ShowIf = o => Set(o, RpmOptions.Fade) })
                .Append(O(RpmOptions.FadeToKey) with { ShowIf = o => Set(o, RpmOptions.Fade) })
                .Append(EachLight(o => Set(o, RpmOptions.Each)))
                .Append(O(RpmOptions.BlinkKey) with { ShowIf = Rpm }).ToArray()),
            new("needle", "Needle and ticks", HudTab.Layout, false, O(RpmOptions.NeedleKey) with { ShowIf = Needle }, O(RpmOptions.TicksKey) with { ShowIf = Ticks },
                O(RpmOptions.TickLabelsKey) with { ShowIf = TickNumbers }, O(RpmOptions.TickLengthKey) with { ShowIf = TickLength }),
            new("rpmMotion", "Shift flash and start-up", HudTab.Layout, false, O(RpmOptions.FlashKey) with { ShowIf = Rpm }, O(RpmOptions.SweepKey) with { ShowIf = Rpm },
                O(InputsOptions.EdgeGlowKey) with { ShowIf = Rpm }, O(InputsOptions.EdgeGlowSizeKey) with { ShowIf = o => Rpm(o) && o.Bool(InputsOptions.EdgeGlowKey) }),
            new("gearInk", "Gear color", HudTab.Layout, false, O(RpmOptions.GearInkKey) with { ShowIf = Gear },
                GearColors(o => Gear(o) && o.Choice(RpmOptions.GearInkKey) == RpmOptions.InkGear)),
            new("perCar", "Per car", HudTab.Layout, false, O(RpmOptions.MemoryKey) with { ShowIf = Rpm }),
            new("trace", "Input trace", HudTab.Layout, false, O(InputsOptions.TraceSecondsKey) with { ShowIf = Trace }, O(InputsOptions.TraceWidthKey) with { ShowIf = Trace },
                O(InputsOptions.SteerTraceKey) with { ShowIf = o => Trace(o) && InputsWidget.Parse(o).Steering && Pedals(o) },
                O("ghost") with { ShowIf = o => InputsWidget.Parse(o).TraceGraph },
                O("trail") with { ShowIf = o => InputsWidget.Parse(o).TraceGraph }, O("coast") with { ShowIf = o => InputsWidget.Parse(o).TraceGraph }),
            new("extras", "Extra fields", HudTab.Content, true, O("extras") with { ShowIf = Dial }),
        }, ("style", TablePages.Shows, true), ("shows", TablePages.Shows, true), ("extras", TablePages.Shows, true), ("pedalInk", TablePages.Look, true), ("wheel", TablePages.Look, true), ("gearNumber", TablePages.Look, true), ("gearInk", TablePages.Look, false), ("rpmColors", TablePages.Look, false), ("needle", TablePages.Look, false), ("absTc", TablePages.More, false), ("rpm", TablePages.More, false), ("rpmMotion", TablePages.More, false), ("perCar", TablePages.More, false), ("trace", TablePages.More, false)),
    };
}
