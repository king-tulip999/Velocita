using Core.Config;

namespace Core.SimRacing.Hud;

internal readonly record struct MotionFrame(float Alpha, float Dx, float Dy, float Scale)
{
    public static readonly MotionFrame Rest = new(1, 0, 0, 1);

    public bool Moves => Alpha < 0.999f || Math.Abs(Dx) > 0.01f || Math.Abs(Dy) > 0.01f || Math.Abs(Scale - 1) > 0.001f;
}

internal static class HudMotion
{
    public const string Fade = "fade", SlideUp = "up", SlideDown = "down", SlideLeft = "left", SlideRight = "right", Grow = "grow";

    public static readonly (string Id, string Label)[] Enters =
    {
        ("none", "None"),
        (Fade, "Fade in"),
        (SlideUp, "Slide up"),
        (SlideDown, "Slide down"),
        (SlideLeft, "Slide in from the right"),
        (SlideRight, "Slide in from the left"),
        (Grow, "Grow"),
    };

    public static readonly (string Id, string Label)[] Exits =
    {
        ("none", "None"),
        (Fade, "Fade out"),
        (SlideUp, "Slide up"),
        (SlideDown, "Slide down"),
        (SlideLeft, "Slide out to the left"),
        (SlideRight, "Slide out to the right"),
        (Grow, "Shrink"),
    };

    public const float SlideDistance = 36, GrowFrom = 0.82f;

    public const double IdleFadeSeconds = 0.8, WakeSeconds = 0.2;

    public static string? KnownEnter(string? id) => Known(Enters, id);

    public static string? KnownExit(string? id) => Known(Exits, id);

    private static string? Known((string Id, string Label)[] list, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 1; i < list.Length; i++)
            if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase)) return list[i].Id;
        return null;
    }

    public static float EaseOut(double t)
    {
        double x = Math.Clamp(t, 0, 1);
        return (float)(1 - Math.Pow(1 - x, 3));
    }

    public static float EaseIn(double t)
    {
        double x = Math.Clamp(t, 0, 1);
        return (float)(x * x * x);
    }

    public const double BackPull = 1.70158;

    public static float EaseOut(double t, HudMotionFeel feel)
    {
        double x = Math.Clamp(t, 0, 1), u = x - 1;
        return feel switch
        {
            HudMotionFeel.Snappy => (float)(1 - Math.Pow(1 - x, 5)),
            HudMotionFeel.Bouncy => (float)(1 + (BackPull + 1) * u * u * u + BackPull * u * u),
            _ => EaseOut(x),
        };
    }

    public static float EaseIn(double t, HudMotionFeel feel)
    {
        double x = Math.Clamp(t, 0, 1);
        return feel switch
        {
            HudMotionFeel.Snappy => (float)Math.Pow(x, 1.6),
            HudMotionFeel.Bouncy => (float)((BackPull + 1) * x * x * x - BackPull * x * x),
            _ => EaseIn(x),
        };
    }

    public static MotionFrame Enter(string? kind, double t, float distance, HudMotionFeel feel = HudMotionFeel.Smooth)
    {
        if (kind is null || t >= 1) return MotionFrame.Rest;
        float e = EaseOut(t, feel), away = 1 - e, a = Math.Clamp(Math.Min(EaseOut(t), e), 0, 1);
        return kind switch
        {
            Fade => new MotionFrame(Math.Clamp(e, 0, 1), 0, 0, 1),
            SlideUp => new MotionFrame(a, 0, away * distance, 1),
            SlideDown => new MotionFrame(a, 0, -away * distance, 1),
            SlideLeft => new MotionFrame(a, away * distance, 0, 1),
            SlideRight => new MotionFrame(a, -away * distance, 0, 1),
            Grow => new MotionFrame(a, 0, 0, GrowFrom + (1 - GrowFrom) * e),
            _ => MotionFrame.Rest,
        };
    }

    public static MotionFrame Exit(string? kind, double t, float distance, HudMotionFeel feel = HudMotionFeel.Smooth)
    {
        if (kind is null) return MotionFrame.Rest;
        float e = EaseIn(t, feel), left = 1 - e, a = Math.Clamp(1 - Math.Max(EaseIn(t), Math.Max(0, e)), 0, 1);
        return kind switch
        {
            Fade => new MotionFrame(Math.Clamp(left, 0, 1), 0, 0, 1),
            SlideUp => new MotionFrame(a, 0, -e * distance, 1),
            SlideDown => new MotionFrame(a, 0, e * distance, 1),
            SlideLeft => new MotionFrame(a, -e * distance, 0, 1),
            SlideRight => new MotionFrame(a, e * distance, 0, 1),
            Grow => new MotionFrame(a, 0, 0, GrowFrom + (1 - GrowFrom) * left),
            _ => MotionFrame.Rest,
        };
    }

    public static float IdleTarget(double quietSeconds, int afterSeconds, int dimTo) =>
        afterSeconds > 0 && quietSeconds >= afterSeconds ? Math.Clamp(dimTo, 1, 100) / 100f : 1f;

    public static float IdleStep(float level, float target, double seconds, bool instant)
    {
        if (instant) return target;
        double span = target < level ? IdleFadeSeconds : WakeSeconds;
        float step = (float)(seconds / span);
        return target < level ? Math.Max(target, level - step) : Math.Min(target, level + step);
    }
}
