using System.Drawing;
using System.Drawing.Text;
using Core.Overlay;

namespace Core.SimRacing.Hud;

internal sealed record HudFontChoice(string Id, string Label, string[] Families, string? Semibold, string? Display, int Stretch = 5, string? Write = null);

internal sealed class HudFace
{
    public required string Id { get; init; }
    public required FontFamily Regular { get; init; }
    public required FontFamily Semibold { get; init; }
    public FontStyle SemiboldStyle { get; init; }
    public required FontFamily DisplayFamily { get; init; }
    public FontStyle DisplayStyle { get; init; }
    public TextFace Text { get; init; }
}

internal static class HudFonts
{
    public const string Saira = "saira", Bahnschrift = "bahnschrift", SemiNarrow = "seminarrow", Narrow = "narrow", Segoe = "segoe", Arial = "arial",
        Verdana = "verdana", Tahoma = "tahoma", Trebuchet = "trebuchet", Franklin = "franklin", Mono = "mono", Lucida = "lucida";

    public static IReadOnlyList<HudFontChoice> All { get; } = new[]
    {
        new HudFontChoice(Saira, "Saira", new[] { OverlayFonts.Family }, null, null),
        new HudFontChoice(Bahnschrift, "Bahnschrift", new[] { "Bahnschrift" }, "Bahnschrift SemiBold", "Bahnschrift"),
        new HudFontChoice(SemiNarrow, "Bahnschrift semi-narrow", new[] { "Bahnschrift SemiCondensed" }, "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiCondensed", 4),
        new HudFontChoice(Narrow, "Bahnschrift narrow", new[] { "Bahnschrift Condensed" }, "Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", 3),
        new HudFontChoice(Segoe, "Segoe UI", new[] { "Segoe UI" }, "Segoe UI Semibold", "Segoe UI"),
        new HudFontChoice(Arial, "Arial", new[] { "Arial" }, null, "Arial"),
        new HudFontChoice(Verdana, "Verdana", new[] { "Verdana" }, null, "Verdana"),
        new HudFontChoice(Tahoma, "Tahoma", new[] { "Tahoma" }, null, "Tahoma"),
        new HudFontChoice(Trebuchet, "Trebuchet MS", new[] { "Trebuchet MS" }, null, "Trebuchet MS"),
        new HudFontChoice(Franklin, "Franklin Gothic", new[] { "Franklin Gothic Medium" }, null, "Franklin Gothic Medium"),
        new HudFontChoice(Mono, "Monospace", new[] { "Cascadia Mono", "Consolas" }, "Cascadia Mono SemiBold", null),
        new HudFontChoice(Lucida, "Lucida Console", new[] { "Lucida Console" }, null, "Lucida Console"),
    };

    public static string? Known(string? id) =>
        id is null ? null : All.FirstOrDefault(c => string.Equals(c.Id, id.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

    public static string Label(string? id) => All.FirstOrDefault(c => c.Id == Known(id))?.Label ?? All[0].Label;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, HudFace> Faces = new(StringComparer.OrdinalIgnoreCase);
    private static HashSet<string>? _installed;

    public static bool Installed(string id)
    {
        if (Known(id) is not { } known) return false;
        if (known == Saira) return true;
        var choice = All.First(c => c.Id == known);
        lock (Gate) return choice.Families.Any(Has);
    }

    public static HudFace Face(string? id)
    {
        string key = Known(id) ?? Saira;
        lock (Gate)
        {
            if (Faces.TryGetValue(key, out var known)) return known;
            return Faces[key] = Build(All.First(c => c.Id == key)) ?? BuiltIn();
        }
    }

    private static HudFace BuiltIn()
    {
        if (Faces.TryGetValue(Saira, out var saira)) return saira;
        var (display, style) = OverlayFonts.Display;
        return Faces[Saira] = new HudFace
        {
            Id = Saira, Regular = OverlayFonts.Regular, Semibold = OverlayFonts.Semibold, SemiboldStyle = FontStyle.Regular,
            DisplayFamily = display, DisplayStyle = style, Text = default,
        };
    }

    private static HudFace? Build(HudFontChoice choice)
    {
        if (choice.Id == Saira) return BuiltIn();
        if (choice.Families.FirstOrDefault(Has) is not { } name) return null;
        try
        {
            var regular = new FontFamily(name);
            bool ownSemibold = name == choice.Families[0] && choice.Semibold is { } sb && Has(sb);
            var semibold = ownSemibold ? new FontFamily(choice.Semibold!) : regular;
            var semiboldStyle = ownSemibold ? FontStyle.Regular : regular.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
            var display = choice.Display is { } d && Has(d) ? new FontFamily(d) : semibold;
            var displayStyle = display.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
            string writeName = choice.Write ?? (choice.Stretch == 5 ? name : "Bahnschrift");
            return new HudFace
            {
                Id = choice.Id, Regular = regular, Semibold = semibold, SemiboldStyle = semiboldStyle,
                DisplayFamily = display, DisplayStyle = displayStyle, Text = new TextFace(writeName, choice.Stretch),
            };
        }
        catch (ArgumentException ex)
        {
            App.LogError(ex);
            return null;
        }
    }

    private static bool Has(string family)
    {
        if (_installed is null)
        {
            _installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var fonts = new InstalledFontCollection();
                foreach (var f in fonts.Families) _installed.Add(f.Name);
            }
            catch (ArgumentException ex)
            {
                App.LogError(ex);
            }
        }
        return _installed.Contains(family);
    }
}
