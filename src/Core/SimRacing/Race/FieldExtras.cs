namespace Core.SimRacing.Race;

internal static class IRatingAtPlace
{
    private static readonly double Br1 = 1600 / Math.Log(2);

    public static double? Change(ReadOnlySpan<int> ratings, int myRating, int place)
    {
        int n = ratings.Length;
        if (n < 2 || myRating <= 0 || place < 1 || place > n) return null;
        double expected = -0.5;
        foreach (int r in ratings) expected += Chance(myRating, r);
        double fudge = (n / 2.0 - place) / 100;
        return (n - place - expected - fudge) * 200 / n;
    }

    private static double Chance(double a, double b)
    {
        double ea = Math.Exp(-a / Br1), eb = Math.Exp(-b / Br1);
        return (1 - ea) * eb / ((1 - eb) * ea + (1 - ea) * eb);
    }
}

internal enum PitCycle { Unknown, Stopped, ToGo }

internal static class PitCycles
{
    public static PitCycle Of(int stops, int mostInClass) =>
        mostInClass <= 0 || stops < 0 ? PitCycle.Unknown : stops >= mostInClass ? PitCycle.Stopped : PitCycle.ToGo;
}

internal static class GapGroups
{
    public static bool Joined(double? gapAbove, double? gapBelow, int lapsAbove, int lapsBelow, double within) =>
        gapAbove is { } a && gapBelow is { } b && lapsAbove == lapsBelow && b - a is var d && d >= 0 && d <= within;

    public static int Runs(ReadOnlySpan<bool> joinedToNext, Span<(int First, int Last)> runs)
    {
        int count = 0, start = -1;
        for (int i = 0; i <= joinedToNext.Length; i++)
        {
            bool on = i < joinedToNext.Length && joinedToNext[i];
            if (on && start < 0) start = i;
            else if (!on && start >= 0)
            {
                if (count < runs.Length) runs[count++] = (start, i);
                start = -1;
            }
        }
        return count;
    }
}

internal static class ClassCycle
{
    public static int Index(long milliseconds, double seconds, int count) =>
        count <= 0 ? -1 : (int)(Math.Max(0, milliseconds) / (long)Math.Max(1000, seconds * 1000) % count);
}

internal static class TimeScale
{
    public static double Range(ReadOnlySpan<double> gaps, double least = 2)
    {
        double most = least;
        foreach (double g in gaps) most = Math.Max(most, Math.Abs(g));
        double step = Step(Math.Ceiling(most));
        return Math.Ceiling(most / step) * step;
    }

    public static double Step(double range) => range <= 4 ? 1 : range <= 10 ? 2 : range <= 25 ? 5 : 10;

    public static float At(double gap, double range, float centre, float half) =>
        centre - (float)(Math.Clamp(gap / Math.Max(0.001, range), -1, 1) * half);

    public static void Spread(Span<float> at, float least, float top, float bottom)
    {
        int n = at.Length;
        if (n == 0) return;
        if (least * (n - 1) > bottom - top) least = n > 1 ? (bottom - top) / (n - 1) : 0;
        at[0] = Math.Max(at[0], top);
        for (int i = 1; i < n; i++) at[i] = Math.Max(at[i], at[i - 1] + least);
        if (at[n - 1] > bottom)
        {
            at[n - 1] = bottom;
            for (int i = n - 2; i >= 0; i--) at[i] = Math.Min(at[i], at[i + 1] - least);
        }
    }
}

internal static class StripSpacing
{
    public const double Cap = 10;

    public static float Lead(double? interval, int lapsApart, float perSecond) =>
        lapsApart > 0 ? (float)(Cap * perSecond) : interval is { } s && s > 0 ? (float)(Math.Min(Cap, s) * perSecond) : 0;

    public static float PerSecond(float room, float items, double seconds, float most) =>
        seconds <= 0 || room <= items ? 0 : Math.Min(most, (float)((room - items) / seconds));
}
