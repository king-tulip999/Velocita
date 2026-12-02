namespace Core.SimRacing.Race;

internal static class IncidentLimits
{
    public static int? Next(int incidents, int? warningFirst, int? warningEvery, int? disqualifyAt)
    {
        int? disqualify = disqualifyAt is > 0 ? disqualifyAt : null;
        if (disqualify is { } reached && incidents >= reached) return reached;
        int? warning = null;
        if (warningFirst is > 0 and var first)
        {
            if (incidents <= first) warning = first;
            else if (warningEvery is > 0 and var every) warning = first + (incidents - first + every - 1) / every * every;
            else if (disqualify is null) warning = first;
        }
        if (warning is { } w && disqualify is { } d) return Math.Min(w, d);
        return warning ?? disqualify;
    }
}
