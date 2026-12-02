namespace Core.SimRacing.Telemetry;

internal sealed class ResultFill
{
    private SessionInfo? _from;
    private int _session = -1;
    private bool _any;
    private readonly ResultEntry?[] _byCar = new ResultEntry?[TelemetryFrame.MaxCars];

    public void Apply(TelemetryFrame f)
    {
        if (!ReferenceEquals(f.Session, _from) || f.SessionNum != _session)
        {
            _from = f.Session;
            _session = f.SessionNum;
            _any = false;
            Array.Clear(_byCar);
            if (f.Session.Results.TryGetValue(f.SessionNum, out var list))
                foreach (var r in list)
                    if ((uint)r.CarIdx < TelemetryFrame.MaxCars)
                    {
                        _byCar[r.CarIdx] = r;
                        _any = true;
                    }
        }
        if (!_any) return;
        for (int i = 0; i < TelemetryFrame.MaxCars; i++)
        {
            if (f.CarSurface[i] != TrackSurface.NotInWorld || _byCar[i] is not { } r) continue;
            if (f.CarLapCompleted[i] < 0) f.CarLapCompleted[i] = r.LapsComplete;
            if (f.CarLap[i] < 0) f.CarLap[i] = r.LapsComplete + 1;
            if (f.CarLastLap[i] <= 0 && r.LastTime is { } last) f.CarLastLap[i] = last;
            if (f.CarBestLap[i] <= 0 && r.FastestTime is { } best) f.CarBestLap[i] = best;
        }
    }
}
