using Core.Config;

namespace Core.SimRacing.Hud.Widgets;

internal static class CustomTemplateGallery
{
    private static HudWidgetConfig P(string kind, double x, double y, double w, double h, params (string Key, string Value)[] options) =>
        CustomTemplates.P(kind, x, y, w, h, options);

    private static HudWidgetConfig Named(HudWidgetConfig part, string name)
    {
        part.Name = name;
        return part;
    }

    public static readonly CustomTemplates.Template[] More =
    {
        new("fuel", "Fuel strategy", "Tank, use per lap, fuel to the finish and how many laps you're over or short", () =>
            CustomTemplates.Widget("Fuel strategy", 420, 150, new()
            {
                Named(P("el.title", 0, 0, 1, 0.2, ("info", "none")), "Fuel"),
                P("el.fuelbar", 0.02, 0.26, 0.5, 0.32, ("show", "both")),
                P("el.value", 0.54, 0.26, 0.44, 0.32, ("src", "fuelPerLap")),
                P("el.formula", 0.02, 0.64, 0.5, 0.32),
                P("el.value", 0.54, 0.64, 0.44, 0.32, ("src", "fuelToFinish")),
            })),
        new("tires", "Tire watch", "Temperatures and tire left side by side, with the track temperature", () =>
            CustomTemplates.Widget("Tire watch", 380, 160, new()
            {
                P("el.tyres", 0.02, 0.04, 0.3, 0.92),
                P("el.tyres", 0.34, 0.04, 0.3, 0.92, ("show", "wear")),
                P("el.weather", 0.66, 0.04, 0.32, 0.44, ("track", "false")),
                P("el.value", 0.66, 0.52, 0.32, 0.44, ("src", "trackTemp")),
            })),
        new("quali", "Qualifying lap", "Sectors, delta bar and trace, and your lap times for a hot lap", () =>
            CustomTemplates.Widget("Qualifying lap", 440, 170, new()
            {
                P("el.sectors", 0.02, 0.04, 0.96, 0.18, ("show", "delta")),
                P("el.delta", 0.02, 0.26, 0.6, 0.3),
                P("el.laptimes", 0.64, 0.26, 0.34, 0.7, ("delta", "true")),
                P("el.graph", 0.02, 0.6, 0.6, 0.36),
            })),
        new("gauges", "Gauge cluster", "Speed, RPM and water temperature as round gauges over a light row", () =>
            CustomTemplates.Widget("Gauge cluster", 480, 190, new()
            {
                P("el.gauge", 0.02, 0.03, 0.3, 0.8, ("src", "speed"), ("red", "100")),
                P("el.gauge", 0.35, 0.03, 0.3, 0.8),
                P("el.gauge", 0.68, 0.03, 0.3, 0.8, ("src", "waterTemp"), ("ticks", "6"), ("readout", "value")),
                P("el.lights", 0.02, 0.86, 0.96, 0.11, ("src", "rpm"), ("count", "16")),
            }, "carbon")),
        new("pedals", "Pedal coach", "Pedals, a trace with trail braking and coasting shaded, the wheel and G-force", () =>
            CustomTemplates.Widget("Pedal coach", 420, 150, new()
            {
                P("el.pedals", 0.02, 0.04, 0.2, 0.92),
                P("el.trace", 0.24, 0.04, 0.52, 0.92, ("trail", "true"), ("coast", "true")),
                P("el.steer", 0.78, 0.04, 0.2, 0.44),
                P("el.gforce", 0.78, 0.52, 0.2, 0.44),
            })),
        new("race", "Race info", "Your place out of the field, the session, flag, incidents and the time", () =>
            CustomTemplates.Widget("Race info", 460, 120, new()
            {
                Named(P("el.title", 0, 0, 1, 0.24, ("info", "track")), "Race"),
                P("el.position", 0.02, 0.3, 0.2, 0.66),
                P("el.session", 0.24, 0.3, 0.4, 0.3),
                P("el.flag", 0.24, 0.66, 0.4, 0.3, ("green", "true")),
                P("el.incidents", 0.66, 0.3, 0.32, 0.3),
                P("el.clock", 0.66, 0.66, 0.32, 0.3, ("show", "real")),
            })),
        new("speed", "Gear and speed", "Big gear and speed under the shift lights, with throttle and brake bars", () =>
            CustomTemplates.Widget("Gear and speed", 340, 200, new()
            {
                P("el.shift", 0.03, 0.04, 0.94, 0.12, ("look", "dots")),
                P("el.value", 0.03, 0.2, 0.3, 0.56, ("src", "gear")),
                P("el.value", 0.36, 0.2, 0.61, 0.56, ("src", "speed")),
                P("el.bar", 0.03, 0.82, 0.455, 0.14, ("number", "false"), ("label", "false"), ("tone", "good")),
                P("el.bar", 0.515, 0.82, 0.455, 0.14, ("src", "brake"), ("number", "false"), ("label", "false"), ("tone", "danger")),
            })),
        new("analysis", "Lap analysis", "Speed along the lap against your best, how even your laps are and where you shift", () =>
            CustomTemplates.Widget("Lap analysis", 490, 180, new()
            {
                P("el.lapchart", 0.02, 0.04, 0.96, 0.5),
                P("el.spread", 0.02, 0.58, 0.48, 0.38),
                P("el.histogram", 0.52, 0.58, 0.46, 0.38),
            })),
        new("card", "Driver card", "Your place on a slanted plate with your name and car, made from shapes and text", () =>
            CustomTemplates.Widget("Driver card", 360, 90, new()
            {
                P("el.panel", 0, 0, 0.3, 1, ("shape", "slant"), ("fill", "accent")),
                Named(P("el.text", 0.03, 0.25, 0.22, 0.5, ("align", "center"), ("tone", "text")), "P{position}"),
                Named(P("el.text", 0.32, 0.1, 0.66, 0.38), "{driver}"),
                P("el.line", 0.32, 0.5, 0.66, 0.04, ("tone", "accent")),
                Named(P("el.text", 0.32, 0.58, 0.66, 0.32, ("bold", "false"), ("caps", "false"), ("tone", "auto")), "{car} · lap {lap}"),
            })),
    };
}
