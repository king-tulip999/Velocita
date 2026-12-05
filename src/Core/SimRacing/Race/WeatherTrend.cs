namespace Core.SimRacing.Race;

internal sealed class WeatherTrend
{
    public const double SampleSeconds = 30, WindowSeconds = 600, MinSpanSeconds = 300, HistoryStep = 60;
    public const int HistoryCap = 240;

    private readonly List<(double T, double Track, double? Rain)> _samples = new();
    private readonly List<(double T, double Track, double? Rain)> _history = new();
    private double _historyStep = HistoryStep;
    private int _version, _trackVersion = -1, _rainVersion = -1;
    private double? _track, _rain;

    public void Clear()
    {
        _samples.Clear();
        _history.Clear();
        _historyStep = HistoryStep;
        _version++;
    }

    public IReadOnlyList<(double T, double Track, double? Rain)> History => _history;

    public void Update(double sessionTime, double? trackTemp, double? rain)
    {
        if (trackTemp is not { } temp || !double.IsFinite(temp) || temp is < -50 or > 90) return;
        if (_samples.Count > 0 && sessionTime < _samples[^1].T) { _samples.Clear(); _version++; }
        if (_history.Count > 0 && sessionTime < _history[^1].T) { _history.Clear(); _historyStep = HistoryStep; }
        double? r = rain is { } x && double.IsFinite(x) ? x : null;
        if (_history.Count == 0 || sessionTime - _history[^1].T >= _historyStep)
        {
            _history.Add((sessionTime, temp, r));
            if (_history.Count > HistoryCap) Thin(_history, ref _historyStep);
        }
        if (_samples.Count > 0 && sessionTime - _samples[^1].T < SampleSeconds) return;
        _samples.Add((sessionTime, temp, r));
        while (_samples.Count > 0 && sessionTime - _samples[0].T > WindowSeconds) _samples.RemoveAt(0);
        _version++;
    }

    internal static void Thin(List<(double T, double Track, double? Rain)> list, ref double step)
    {
        int keep = 0;
        for (int i = 0; i < list.Count; i++)
            if (i % 2 == 0 || i == list.Count - 1) list[keep++] = list[i];
        list.RemoveRange(keep, list.Count - keep);
        step *= 2;
    }

    public double Span => _samples.Count < 2 ? 0 : _samples[^1].T - _samples[0].T;

    public double? TrackPerWindow
    {
        get
        {
            if (_trackVersion != _version) { _track = Slope(false); _trackVersion = _version; }
            return _track;
        }
    }

    public double? RainPerWindow
    {
        get
        {
            if (_rainVersion != _version) { _rain = Slope(true); _rainVersion = _version; }
            return _rain;
        }
    }

    private double? Slope(bool rain)
    {
        if (_samples.Count < 3 || Span < MinSpanSeconds) return null;
        double mt = 0, mv = 0;
        int n = 0;
        foreach (var s in _samples)
        {
            if (rain && s.Rain is null) continue;
            mt += s.T;
            mv += rain ? s.Rain!.Value : s.Track;
            n++;
        }
        if (n < 3) return null;
        mt /= n;
        mv /= n;
        double num = 0, den = 0;
        foreach (var s in _samples)
        {
            if (rain && s.Rain is null) continue;
            double v = rain ? s.Rain!.Value : s.Track;
            num += (s.T - mt) * (v - mv);
            den += (s.T - mt) * (s.T - mt);
        }
        return den > 0 ? num / den * WindowSeconds : null;
    }
}
