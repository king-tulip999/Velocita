using System.Drawing;
using System.Drawing.Imaging;
using Core.SimRacing.Race;

namespace Core.SimRacing.Hud.Widgets;

internal static class TableLooks
{
    public const string LinesNone = "none", LinesThin = "thin", LinesDotted = "dotted";
    public const string HeadBar = "bar", HeadPill = "pill", HeadText = "text";
    public const string NumPlain = "plain", NumClassText = "classText", NumBoxed = "boxed", NumClass = "class";
    public const string LogoColor = "color", LogoWhite = "white";
    public const string HeadingPrefix = "colName.";
    public const int HeadingLength = 12;
    public const int DefaultStripe = 3;

    public static readonly HudOption RowHeight = HudOption.Int("rowHeight", "Row height", 100, 75, 200, "%", "Taller or shorter rows; the text size stays") with { Slider = true };
    public static readonly HudOption StripeStrength = HudOption.Int("stripeStrength", "Shading strength", DefaultStripe, 1, 20, "%", "How strongly every other row is shaded") with { Slider = true };
    public static readonly HudOption StripeColor = HudOption.Color("stripeColor", "Shading color", "Empty: the theme's text color. Night mode always uses its own color");
    public static readonly HudOption RowLines = HudOption.Choice("rowLines", "Lines between rows", LinesNone,
        new HudChoice(LinesNone, "None"), new HudChoice(LinesThin, "Thin"), new HudChoice(LinesDotted, "Dotted"));
    public static readonly HudOption NumberLook = HudOption.Choice("numLook", "Car numbers", NumPlain,
        new HudChoice(NumPlain, "Plain", "#12 in plain text"), new HudChoice(NumClassText, "Plain, class color", "#12 in the car's class color"), new HudChoice(NumBoxed, "Plate", "The number on a light plate"), new HudChoice(NumClass, "Class color", "The number on a plate in the car's class color"));
    public static readonly HudOption LogoLook = HudOption.Choice("logoLook", "Car logos", LogoColor,
        new HudChoice(LogoColor, "Color"), new HudChoice(LogoWhite, "White", "One color, to match the text")) with { Help = "To hide logos, untick the Car logo column" };
    public static readonly HudOption ClassHeadLook = HudOption.Choice("classHeadLook", "Class name look", HeadBar,
        new HudChoice(HeadBar, "Bar", "A class color bar beside the name"), new HudChoice(HeadPill, "Pill", "The name on a class color pill"), new HudChoice(HeadText, "Text only"));

    public static readonly HudOption[] Shared = { RowHeight, StripeStrength, StripeColor, RowLines, NumberLook, LogoLook };

    public static readonly HashSet<string> NoHeading = new(StringComparer.OrdinalIgnoreCase) { "flag", "logo", "out", "trend" };

    [ThreadStatic] private static Color? _alternate;
    [ThreadStatic] private static Color _lineInk;
    [ThreadStatic] private static string? _lines;

    public static Color? AlternateFill => _alternate;

    private static bool Has(HudView v, HudOption o) => v.Def.Option(o.Key) is not null;

    public static string ChoiceOf(HudView v, HudOption o) => Has(v, o) ? v.Options.Choice(o.Key) : o.Default;

    public static float RowScale(HudView v) => Has(v, RowHeight) && v.Options.Choice("style") == "table" ? Math.Clamp(v.Options.Int(RowHeight.Key), 75, 200) / 100f : 1f;

    public static int StripeAlpha(int strength) => Math.Clamp(strength, 1, 20) * 255 / 100;

    public static void Begin(HudPainter p, HudView v)
    {
        int strength = Has(v, StripeStrength) ? v.Options.Int(StripeStrength.Key) : DefaultStripe;
        var picked = RowLooks.Picked(p, v, StripeColor);
        _alternate = strength == DefaultStripe && picked is null ? null : HudPalette.Alpha(picked ?? p.P.Heading, StripeAlpha(strength));
        _lines = ChoiceOf(v, RowLines);
        _lineInk = HudPalette.Alpha(p.P.LineStrong, _lines == LinesDotted ? 200 : 150);
    }

    public static void Divide(HudPainter p, RectangleF row)
    {
        if (_lines is null or LinesNone) return;
        float w = Math.Max(1, MathF.Round(p.Density));
        float y = MathF.Round(row.Y);
        if (_lines == LinesThin)
        {
            p.Fill(new RectangleF(row.X, y, row.Width, w), _lineInk);
            return;
        }
        float step = w * 3;
        for (float x = row.X + w; x + w <= row.Right; x += step) p.Fill(new RectangleF(x, y, w, w), _lineInk);
    }

    private static readonly Dictionary<string, string> HeadingKeys = new(StringComparer.OrdinalIgnoreCase);

    public static string HeadingKey(string id)
    {
        lock (HeadingKeys)
        {
            if (!HeadingKeys.TryGetValue(id, out var key)) HeadingKeys[id] = key = HeadingPrefix + id;
            return key;
        }
    }

    public static string? Heading(HudView v, string id) =>
        v.Config.Options.TryGetValue(HeadingKey(id), out var text) && text.Length > 0 ? text : null;

    public static string CleanHeading(string? text)
    {
        string t = (text ?? "").Trim();
        return t.Length > HeadingLength ? t[..HeadingLength] : t;
    }

    public static void Apply(List<Column> cols, HudPainter p, HudView v)
    {
        string numLook = ChoiceOf(v, NumberLook), logoLook = ChoiceOf(v, LogoLook);
        bool renamed = v.Config.Options.Count > 0;
        for (int i = 0; i < cols.Count; i++)
        {
            var c = cols[i];
            if (renamed && Heading(v, c.Id) is { } heading) c = c with { Header = heading };
            if (c.Id == "num" && numLook is not (NumPlain or NumClassText)) c = NumberColumn(c, p, v, numLook == NumClass);
            if (c.Id == "logo" && logoLook == LogoWhite) c = WhiteLogoColumn(c, v);
            cols[i] = c;
        }
    }

    private static Column NumberColumn(Column c, HudPainter p, HudView v, bool byClass)
    {
        var f = v.Frame;
        return c with
        {
            Template = "000",
            Draw = (painter, car, box, dim) =>
            {
                if (!f.Session.ByCar.TryGetValue(car, out var d) || d.CarNumber.Length == 0) return;
                var font = painter.SmallBold;
                float h = Math.Min(box.Height - 4, painter.LineHeight(font) + 3);
                float w = Math.Min(box.Width, painter.Measure(d.CarNumber, font) + 8);
                var plate = new RectangleF(MathF.Round(box.X + (box.Width - w) / 2), MathF.Round(box.Y + (box.Height - h) / 2), MathF.Round(w), MathF.Round(h));
                var fill = byClass ? painter.ClassColor(f.Session, FieldOrder.ClassOf(f, car)) : painter.P.Heading;
                if (painter.Terminal)
                {
                    painter.Outline(plate, dim ? HudPalette.Alpha(fill, 150) : fill);
                    painter.Text(d.CarNumber, font, dim ? HudPalette.Alpha(fill, 170) : fill, plate, HAlign.Center, VAlign.Center, false);
                    return;
                }
                painter.Fill(plate, dim ? HudPalette.Alpha(fill, 150) : fill, 2);
                var ink = HudPalette.On(fill);
                painter.Text(d.CarNumber, font, dim ? HudPalette.Alpha(ink, 170) : ink, plate, HAlign.Center, VAlign.Center, false);
            },
        };
    }

    private static Column WhiteLogoColumn(Column c, HudView v)
    {
        var f = v.Frame;
        return c with
        {
            Draw = (painter, car, box, dim) =>
            {
                if (f.Session.ByCar.TryGetValue(car, out var d) && HudArt.Logo(CarBrands.Of(d.CarPath, d.CarName)) is { } logo)
                    MonoPicture(painter, logo, RectangleF.Inflate(box, -1, -box.Height * 0.16f), painter.P.Night ? painter.P.Heading : Color.White, dim);
            },
        };
    }

    [ThreadStatic] private static Dictionary<(int Ink, bool Dim), ImageAttributes>? _mono;
    [ThreadStatic] private static PointF[]? _corners;

    public static ColorMatrix MonoMatrix(Color ink, bool dim)
    {
        float fade = dim ? 0.6f : 1f;
        const float Keep = 0.75f;
        return new ColorMatrix(new[]
        {
            new[] { 0f, 0f, 0f, -Keep * 0.2126f * fade, 0f },
            new[] { 0f, 0f, 0f, -Keep * 0.7152f * fade, 0f },
            new[] { 0f, 0f, 0f, -Keep * 0.0722f * fade, 0f },
            new[] { 0f, 0f, 0f, fade, 0f },
            new[] { ink.R / 255f, ink.G / 255f, ink.B / 255f, 0f, 1f },
        });
    }

    private static void MonoPicture(HudPainter p, Image image, RectangleF box, Color ink, bool dim)
    {
        if (box.Width <= 1 || box.Height <= 1 || image.Width <= 0 || image.Height <= 0) return;
        var cache = _mono ??= new Dictionary<(int, bool), ImageAttributes>();
        var key = (ink.ToArgb(), dim);
        if (!cache.TryGetValue(key, out var attributes))
        {
            if (cache.Count >= 16)
            {
                foreach (var a in cache.Values) a.Dispose();
                cache.Clear();
            }
            attributes = new ImageAttributes();
            attributes.SetColorMatrix(MonoMatrix(ink, dim));
            cache[key] = attributes;
        }
        float scale = Math.Min(box.Width / image.Width, box.Height / image.Height);
        var at = new RectangleF(box.X + (box.Width - image.Width * scale) / 2, box.Y + (box.Height - image.Height * scale) / 2, image.Width * scale, image.Height * scale);
        var pts = _corners ??= new PointF[3];
        pts[0] = new PointF(at.Left, at.Top);
        pts[1] = new PointF(at.Right, at.Top);
        pts[2] = new PointF(at.Left, at.Bottom);
        var quality = p.G.InterpolationMode;
        p.G.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        p.G.DrawImage(image, pts, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel, attributes);
        p.G.InterpolationMode = quality;
    }

    public static float ClassName(HudPainter p, HudView v, RectangleF hr, string name, Color ink, Color bar)
    {
        float d = p.Density, gap = 8 * d;
        string look = ChoiceOf(v, ClassHeadLook);
        if (look == HeadPill)
        {
            float pw = Math.Min(p.Measure(name, p.SmallBold) + 14 * d, hr.Width);
            float ph = Math.Min(hr.Height, p.LineHeight(p.SmallBold) + 4 * d);
            var pill = new RectangleF(hr.X, MathF.Round(hr.Y + (hr.Height - ph) / 2), MathF.Round(pw), MathF.Round(ph));
            p.Pill(pill, name, bar, p.SmallBold);
            return pill.Right + gap;
        }
        float x = hr.X;
        if (look != HeadText)
        {
            p.Fill(new RectangleF(hr.X, hr.Y, MathF.Round(3 * d), hr.Height), bar, 1);
            x += MathF.Round(3 * d) + gap;
        }
        float nameW = Math.Min(p.Measure(name, p.SmallBold) + 2, Math.Max(0, hr.Right - x));
        p.Text(name, p.SmallBold, ink, new RectangleF(x, hr.Y, nameW, hr.Height), HAlign.Left, VAlign.Center);
        return x + nameW + gap;
    }
}
