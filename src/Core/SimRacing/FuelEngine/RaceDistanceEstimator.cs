namespace Core.SimRacing.FuelEngine;

public static class RaceDistanceEstimator
{
    public static TimedRaceEstimate EstimateTimedRace(TimedRaceInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ValidateTimedInput(input);
        if (input.CheckeredFlagObserved)
            return new(0, 0, 0, 0, true, "iRacing's checkered flag is authoritative: race finished.");

        if (input.LeaderFinished)
        {
            double last = input.PlayerLapProgress >= 1 ? 0 : 1 - input.PlayerLapProgress;
            return new(last, last, last, 0, true,
                "The leader has taken the checkered flag: the player finishes at the next line crossing.");
        }

        double leaderLap = input.LeaderLapTimeSeconds, playerLap = input.PlayerLapTimeSeconds;
        double slowLeader = Math.Max(leaderLap, input.LeaderLapTimeSlowestSeconds ?? leaderLap);
        double fastLeader = Math.Min(leaderLap, input.LeaderLapTimeFastestSeconds ?? leaderLap);
        double fastPlayer = Math.Min(playerLap, input.PlayerLapTimeFastestSeconds ?? playerLap);
        double leaderToLine = (1 - input.LeaderLapProgress) * leaderLap;
        double latestToLine = input.LeaderTimingUnknown ? slowLeader : (1 - input.LeaderLapProgress) * slowLeader;
        if (input.WhiteFlagObserved)
        {
            double final = LapsToFirstCrossingAfter(leaderToLine, input.PlayerLapProgress, playerLap);
            double most = Math.Max(final, LapsToFirstCrossingAfter(latestToLine, input.PlayerLapProgress, fastPlayer));
            return new(final, final, most, 0, !input.LeaderTimingUnknown,
                "White flag observed from iRacing: the checkered falls when the leader next crosses the line; the player finishes at their first crossing after it.");
        }

        double remain = input.SessionTimeRemainingSeconds;
        double checkeredIn = CheckeredIn(remain, leaderToLine, leaderLap);
        double whiteFlagIn = Math.Max(0, checkeredIn - leaderLap);
        double latest = input.LeaderTimingUnknown || CrossingsBefore(remain, input.LeaderLapProgress, fastLeader) != CrossingsBefore(remain, input.LeaderLapProgress, slowLeader)
            ? Math.Max(0, remain) + slowLeader
            : CheckeredIn(remain, latestToLine, slowLeader);

        double lapsRemaining = LapsToFirstCrossingAfter(checkeredIn, input.PlayerLapProgress, playerLap);
        double mostLaps = Math.Max(lapsRemaining, LapsToFirstCrossingAfter(Math.Max(latest, checkeredIn), input.PlayerLapProgress, fastPlayer));
        return new(lapsRemaining, Math.Max(0, lapsRemaining - 1), mostLaps, whiteFlagIn, false,
            $"Forecast only: at the leader's recent pace the checkered flag falls in about {checkeredIn:0} S (white flag in about {whiteFlagIn:0} S); "
            + "the player finishes at their first crossing after it, at their own recent pace. Replaced by iRacing's flags as soon as they show.");
    }

    private static double CheckeredIn(double remainSeconds, double leaderToLine, double leaderLap)
    {
        double afterFirstCrossing = remainSeconds - leaderToLine;
        int moreLeaderLaps = afterFirstCrossing > 0 ? (int)Math.Ceiling(afterFirstCrossing / leaderLap - 1e-9) : 0;
        return leaderToLine + moreLeaderLaps * leaderLap;
    }

    private static double CrossingsBefore(double remainSeconds, double leaderProgress, double leaderLap) =>
        Math.Max(0, Math.Ceiling(remainSeconds / leaderLap + leaderProgress - 1 - 1e-9));

    private static double LapsToFirstCrossingAfter(double checkeredInSeconds, double playerProgress, double playerLap)
    {
        double progressAtCheckered = playerProgress + checkeredInSeconds / playerLap;
        double finishBoundary = Math.Max(Math.Ceiling(progressAtCheckered - 1e-9), playerProgress > 0 ? 1 : 0);
        return Math.Max(0, finishBoundary - playerProgress);
    }

    public static double LapLimitedLapsRemaining(int targetCompletedLaps, int playerCompletedLaps, double playerLapProgress)
    {
        if (targetCompletedLaps < 0) throw new ArgumentOutOfRangeException(nameof(targetCompletedLaps));
        if (playerCompletedLaps < 0) throw new ArgumentOutOfRangeException(nameof(playerCompletedLaps));
        ValidateProgress(playerLapProgress, nameof(playerLapProgress));
        return Math.Max(0, targetCompletedLaps - playerCompletedLaps - playerLapProgress);
    }

    private static void ValidateTimedInput(TimedRaceInput input)
    {
        if (!double.IsFinite(input.SessionTimeRemainingSeconds)) throw new ArgumentOutOfRangeException(nameof(input.SessionTimeRemainingSeconds));
        ValidateProgress(input.LeaderLapProgress, nameof(input.LeaderLapProgress));
        ValidateProgress(input.PlayerLapProgress, nameof(input.PlayerLapProgress));
        if (!double.IsFinite(input.LeaderLapTimeSeconds) || input.LeaderLapTimeSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(input.LeaderLapTimeSeconds));
        if (!double.IsFinite(input.PlayerLapTimeSeconds) || input.PlayerLapTimeSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(input.PlayerLapTimeSeconds));
        ValidateBound(input.LeaderLapTimeFastestSeconds, nameof(input.LeaderLapTimeFastestSeconds));
        ValidateBound(input.LeaderLapTimeSlowestSeconds, nameof(input.LeaderLapTimeSlowestSeconds));
        ValidateBound(input.PlayerLapTimeFastestSeconds, nameof(input.PlayerLapTimeFastestSeconds));
    }

    private static void ValidateBound(double? lapTime, string name)
    {
        if (lapTime is { } t && (!double.IsFinite(t) || t <= 0)) throw new ArgumentOutOfRangeException(name);
    }

    private static void ValidateProgress(double progress, string name)
    {
        if (!double.IsFinite(progress) || progress < 0 || progress > 1) throw new ArgumentOutOfRangeException(name, "Lap progress must be in [0, 1].");
    }
}
