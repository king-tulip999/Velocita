using System.Drawing;
using Core.Config;

namespace Core.SimRacing.Hud.Widgets;

internal static class ValueRules
{
    public const string Custom = "custom";

    public static readonly (string Id, string Label)[] Targets =
    {
        ("text", "Text"),
        ("border", "Border"),
        ("background", "Background"),
        ("bordertext", "Border and text"),
        ("all", "Background, border and text"),
    };

    public static readonly (string Id, string Label)[] Tones =
    {
        ("warn", "Amber"),
        ("danger", "Red"),
        ("good", "Green"),
        ("accent", "Accent"),
        ("plum", "Purple"),
        ("slate", "Grey"),
        (Custom, "Pick a color"),
    };

    public static string KnownTarget(string? id) => Find(Targets, id) ?? Targets[0].Id;

    public static string KnownTone(string? id) => Find(Tones, id) ?? Tones[0].Id;

    private static string? Find((string Id, string Label)[] list, string? id)
    {
        if (id is null) return null;
        foreach (var (key, _) in list)
            if (string.Equals(key, id, StringComparison.OrdinalIgnoreCase)) return key;
        return null;
    }

    public static bool Met(HudValueRule rule, HudView v) =>
        PartRules.SourceOf(rule.Source).Get(v) is { } x && double.IsFinite(x) && (rule.Above ? x > rule.Limit : x < rule.Limit);

    public static HudValueRule? Active(HudView v)
    {
        if (v.Config.Rules is not { Count: > 0 } rules) return null;
        for (int i = 0; i < rules.Count; i++)
            if (Met(rules[i], v)) return rules[i];
        return null;
    }

    public static Color ToneOf(HudPalette p, HudValueRule rule, bool text)
    {
        if (rule.Tone == Custom && !p.Night && HudOptions.ParseColor(rule.Color) is { } rgb)
            return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return CustomLook.Tone(p, rule.Tone == Custom ? "accent" : rule.Tone, text);
    }

    public static bool ColorsText(string target) => target is "text" or "bordertext" or "all";

    public static bool ColorsBorder(string target) => target is "border" or "bordertext" or "all";

    public static bool ColorsBack(string target) => target is "background" or "all";

    public static void Apply(HudPainter p, HudView v)
    {
        p.RuleEdge = null;
        if (Active(v) is not { } rule) return;
        var basis = p.P;
        string target = rule.Target;
        Color? text = ColorsText(target) ? ToneOf(basis, rule, true) : null;
        Color? back = ColorsBack(target) ? HudPalette.Mix(basis.Surface, ToneOf(basis, rule, false), basis.Night ? 0.18 : 0.32) : null;
        if (text is not null || back is not null) p.P = p.Ruled(basis, text, back);
        if (ColorsBorder(target)) p.RuleEdge = ToneOf(basis, rule, false);
    }
}
