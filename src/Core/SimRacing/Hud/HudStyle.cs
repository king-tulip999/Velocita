using System.Drawing;
using System.Globalization;
using Core.Config;

namespace Core.SimRacing.Hud;

internal enum HudBorder { Default, None, Thin, Thick, Glow, Stripe }

internal enum HudCorners { Default, Square, Rounded, Cut }

internal enum HudSpacing { Normal, Compact, Roomy }

internal enum HudTextEffect { None, Shadow, Outline }

internal enum HudDigits { Normal, Slashed, Segment }

internal enum HudLabelCase { Caps, Sentence, Hidden }

internal enum HudHeaderAt { Top, Bottom, Hidden }

internal sealed class HudStyle
{
    public const string Prefix = "style.", RenamePrefix = "style.rename.";
    public const string GoodKey = "style.good", WarnKey = "style.warn", DangerKey = "style.danger";
    public const string FillKey = "style.fill", FromKey = "style.from", ToKey = "style.to", AngleKey = "style.angle", PaintKey = "style.paint";
    public const string BorderKey = "style.border", BorderColorKey = "style.borderColor", CornersKey = "style.corners", HeaderOpacityKey = "style.headerOpacity";
    public const string SpacingKey = "style.spacing", HeaderKey = "style.header", MirrorKey = "style.mirror";
    public const string NumberFontKey = "style.numberFont", LabelFontKey = "style.labelFont", DigitsKey = "style.digits", SizeKey = "style.size", CaseKey = "style.case", EffectKey = "style.effect";
    public const string Gradient = "gradient";
    public const int MinSize = 80, MaxSize = 130, DefaultAngle = 90;
    public const int MaxRenames = 24, RenameLength = 24;

    public static readonly HudStyle Plain = new();

    public int Signature { get; private init; }
    public Color? Good { get; private init; }
    public Color? Warn { get; private init; }
    public Color? Danger { get; private init; }
    public bool Fill { get; private init; }
    public Color? From { get; private init; }
    public Color? To { get; private init; }
    public int Angle { get; private init; } = DefaultAngle;
    public HudBorder Border { get; private init; }
    public Color? BorderColor { get; private init; }
    public HudCorners Corners { get; private init; }
    public int? HeaderOpacity { get; private init; }
    public HudSpacing Spacing { get; private init; }
    public HudHeaderAt Header { get; private init; }
    public bool Mirror { get; private init; }
    public string? NumberFont { get; private init; }
    public string? LabelFont { get; private init; }
    public HudDigits Digits { get; private init; }
    public int Size { get; private init; } = 100;
    public HudLabelCase Case { get; private init; }
    public HudTextEffect Effect { get; private init; }
    public IReadOnlyDictionary<string, string> Renames { get; private init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public bool HasStatusColors => Good is not null || Warn is not null || Danger is not null;

    private sealed class Holder
    {
        public HudStyle? Style;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<HudWidgetConfig, Holder> Cache = new();

    public static HudStyle Of(HudWidgetConfig config)
    {
        int signature = SignatureOf(config.Options);
        if (signature == 0) return Plain;
        var holder = Cache.GetOrCreateValue(config);
        if (holder.Style is { } known && known.Signature == signature) return known;
        return holder.Style = Parse(config.Options, signature);
    }

    public static bool IsKey(string key) => key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    private static int SignatureOf(Dictionary<string, string> options)
    {
        int h = 0;
        foreach (var (key, value) in options)
            if (IsKey(key)) h = unchecked(h * 31 + HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(key), value.GetHashCode()) + 1);
        return h == 0 && Any(options) ? 1 : h;
    }

    private static bool Any(Dictionary<string, string> options)
    {
        foreach (var key in options.Keys)
            if (IsKey(key)) return true;
        return false;
    }

    public static HudStyle Parse(IReadOnlyDictionary<string, string> o, int signature = 1)
    {
        string? Raw(string key) => o.TryGetValue(key, out var v) ? v : null;
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in o)
            if (key.StartsWith(RenamePrefix, StringComparison.OrdinalIgnoreCase) && key.Length > RenamePrefix.Length && renames.Count < MaxRenames)
                renames[key[RenamePrefix.Length..]] = Clean(value);
        return new HudStyle
        {
            Signature = signature,
            Good = ColorOf(Raw(GoodKey)), Warn = ColorOf(Raw(WarnKey)), Danger = ColorOf(Raw(DangerKey)),
            Fill = string.Equals(Raw(FillKey), Gradient, StringComparison.OrdinalIgnoreCase),
            From = ColorOf(Raw(FromKey)), To = ColorOf(Raw(ToKey)),
            Angle = IntOf(Raw(AngleKey), DefaultAngle, 0, 359),
            Border = EnumOf(Raw(BorderKey), HudBorder.Default),
            BorderColor = ColorOf(Raw(BorderColorKey)),
            Corners = EnumOf(Raw(CornersKey), HudCorners.Default),
            HeaderOpacity = Raw(HeaderOpacityKey) is { } h ? IntOf(h, 100, 0, 100) : null,
            Spacing = EnumOf(Raw(SpacingKey), HudSpacing.Normal),
            Header = EnumOf(Raw(HeaderKey), HudHeaderAt.Top),
            Mirror = bool.TryParse(Raw(MirrorKey), out var mirror) && mirror,
            NumberFont = HudFonts.Known(Raw(NumberFontKey)),
            LabelFont = HudFonts.Known(Raw(LabelFontKey)),
            Digits = EnumOf(Raw(DigitsKey), HudDigits.Normal),
            Size = IntOf(Raw(SizeKey), 100, MinSize, MaxSize),
            Case = EnumOf(Raw(CaseKey), HudLabelCase.Caps),
            Effect = EnumOf(Raw(EffectKey), HudTextEffect.None),
            Renames = renames,
        };
    }

    public static string Clean(string? text)
    {
        text = (text ?? "").Trim();
        return text.Length > RenameLength ? text[..RenameLength] : text;
    }

    public static string Key<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    private static T EnumOf<T>(string? raw, T fallback) where T : struct, Enum =>
        raw is not null && Enum.TryParse<T>(raw, true, out var v) && Enum.IsDefined(v) ? v : fallback;

    private static int IntOf(string? raw, int fallback, int min, int max) =>
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, min, max) : fallback;

    private static Color? ColorOf(string? raw) =>
        HudOptions.ParseColor(raw?.Trim()) is { } rgb ? Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF) : null;

    public float SpacingFactor => Spacing switch { HudSpacing.Compact => 0.85f, HudSpacing.Roomy => 1.25f, _ => 1f };

    public static string Sentence(string label)
    {
        if (label.Length == 0) return label;
        bool allCaps = true;
        foreach (char c in label)
            if (char.IsLetter(c) && !char.IsUpper(c)) { allCaps = false; break; }
        var chars = (allCaps ? label.ToLowerInvariant() : label).ToCharArray();
        for (int i = 0; i < chars.Length; i++)
            if (char.IsLetter(chars[i])) { chars[i] = char.ToUpperInvariant(chars[i]); break; }
        return new string(chars);
    }

    public static string Upper(string label) => CultureInfo.InvariantCulture.TextInfo.ToUpper(label);

    public static bool NumberLike(string text)
    {
        bool digit = false;
        foreach (char c in text)
        {
            if (c is >= '0' and <= '9') { digit = true; continue; }
            if (c is '.' or ',' or ':' or '+' or '-' or '−' or '–' or ' ' or '/' or '%' or '\'') continue;
            return false;
        }
        return digit;
    }

    public static bool Segmentable(string text)
    {
        bool digit = false;
        foreach (char c in text)
        {
            if (c is >= '0' and <= '9') { digit = true; continue; }
            if (c is '.' or ',' or ':' or '+' or '-' or '−' or '–' or ' ') continue;
            return false;
        }
        return digit;
    }

    public const int SegA = 1, SegB = 2, SegC = 4, SegD = 8, SegE = 16, SegF = 32, SegG = 64;

    public static int Segments(char c) => c switch
    {
        '0' => 0x3F, '1' => 0x06, '2' => 0x5B, '3' => 0x4F, '4' => 0x66, '5' => 0x6D, '6' => 0x7D, '7' => 0x07, '8' => 0x7F, '9' => 0x6F,
        '-' or '−' or '–' or '+' => SegG,
        _ => 0,
    };

    public static float SegmentWeight(char c) => c switch
    {
        '.' or ',' or ':' => 0.4f,
        ' ' => 0.5f,
        _ => 1f,
    };

    public static (Color From, Color To) PaintGradient(Color first, Color second) => (HudPalette.Deep(first, 0.2f), HudPalette.Deep(second, 0.14f));
}
