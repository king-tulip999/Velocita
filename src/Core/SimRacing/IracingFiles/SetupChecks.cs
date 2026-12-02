using System.IO;
using Core.Processes;

namespace Core.SimRacing.IracingFiles;

internal sealed record SetupCheck(string Id, string Title, string Short, string How, bool Done, bool ByHand, string? Now = null);

internal sealed record SetupValue(string File, string Section, string Key, string Value);

internal static class SetupChecks
{
    public const int MaxCars = 71;
    public const string Telemetry = "telemetry", Window = "window", Cars = "cars", Connection = "connection";

    public static List<SetupCheck> Run(SettingsSession? session, IReadOnlyCollection<string> ticked)
    {
        var list = new List<SetupCheck>();
        if (session is not null)
        {
            if (session.Find(IracingPaths.App, "Misc", "irsdkEnableMem") is { } memory)
                list.Add(new(Telemetry, "Turn on iRacing's telemetry", $"{AppIdentity.Name} gets nothing without it.",
                    $"{AppIdentity.Name} gets nothing from iRacing while live telemetry is off.", !Setting.SameValue(memory.Applied, "0"), false));
            if (session.Find(IracingPaths.MonitorRenderer, "Display", "fullScreen") is { } fullScreen)
                list.Add(new(Window, "Run iRacing in a window", "Widgets can't sit on top of full screen.",
                    "Full screen gives the whole monitor to iRacing, so widgets can't sit on top of it. Fix for me turns Full screen and the window border off and keeps your full-screen size.",
                    Setting.SameValue(fullScreen.Applied, "0"), false));
            if (session.Find(IracingPaths.App, "Graphics", "serverTransmitMaxCars") is { } cars)
            {
                bool known = CommentInference.TryNumber(cars.Applied, out double now);
                list.Add(new(Cars, $"Set Max Cars to {MaxCars}", "iRacing sends only this many cars.",
                    "iRacing only sends this many cars to your PC. In a bigger field the rest have no position, lap or pit data.",
                    known && now >= MaxCars, false, known && now < MaxCars ? "Now " + Setting.Format(now) : null));
            }
        }
        list.Add(new(Connection, "Pick the fastest Connection type", "iRacing: Account, Options, Network.",
            $"iRacing keeps this with your account, not on this PC, so {AppIdentity.Name} can't read or change it. In the iRacing app, click your helmet at the top right, then Account, Options, Network, "
            + "and pick DSL, Cable, Fiber, 1Mbit/sec or faster. It applies the next time the sim starts. A slower type sends fewer cars, whatever Max Cars says. Tick this once it's set.",
            ticked.Contains(Connection, StringComparer.OrdinalIgnoreCase), true));
        return list;
    }

    public static bool AnyLeft(IEnumerable<SetupCheck> checks) => checks.Any(c => !c.Done);

    public static bool ShouldShow(IEnumerable<SetupCheck> checks, IReadOnlyCollection<string> told) =>
        checks.Any(c => !c.Done && !told.Contains(c.Id, StringComparer.OrdinalIgnoreCase));

    public static bool Forget(IReadOnlyList<SetupCheck> checks, ISet<string> told)
    {
        var done = told.Where(id => checks.Any(c => c.Done && string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var id in done) told.Remove(id);
        return done.Count > 0;
    }

    public static bool Remember(IReadOnlyList<SetupCheck> checks, ISet<string> told)
    {
        bool added = false;
        foreach (var c in checks)
            if (!c.Done) added |= told.Add(c.Id);
        return added;
    }

    public static string? Stage(SettingsSession session, string id)
    {
        switch (id)
        {
            case Telemetry:
                return session.Find(IracingPaths.App, "Misc", "irsdkEnableMem") is { } memory ? session.SetDraft(memory, "1") : Missing;
            case Window:
                if (session.Find(IracingPaths.MonitorRenderer, "Display", "fullScreen") is not { } fullScreen) return Missing;
                if (session.Find(IracingPaths.MonitorRenderer, "Display", "border") is { } border && session.SetDraft(border, "0") is { } borderError) return borderError;
                foreach (var (from, to) in new[] { ("fullScreenWidth", "windowedWidth"), ("fullScreenHeight", "windowedHeight") })
                    if (session.Find(IracingPaths.MonitorRenderer, "Display", from) is { } full && CommentInference.TryNumber(full.Applied, out double size) && size > 0
                        && session.Find(IracingPaths.MonitorRenderer, "Display", to) is { } windowed && session.SetDraft(windowed, full.Applied) is { } sizeError)
                        return sizeError;
                return session.SetDraft(fullScreen, "0");
            case Cars:
                return session.Find(IracingPaths.App, "Graphics", "serverTransmitMaxCars") is { } cars
                    ? session.SetDraft(cars, Setting.Format(MaxCars)) : Missing;
            default:
                return Missing;
        }
    }

    private const string Missing = "iRacing's settings files don't have this setting.";

    public const string SimRunning = "Close iRacing first. It rewrites its settings when it closes, which would undo this.";

    public static SettingsSession? Read() => IracingPaths.FindDocumentsFolder() is { } folder ? ReadFrom(folder) : null;

    internal static SettingsSession? ReadFrom(string folder) => File.Exists(Path.Combine(folder, IracingPaths.App))
        ? SettingsSession.Load(folder, IracingPaths.MonitorRenderer, SettingsCatalog.Embedded, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))
        : null;

    private const string NoFolder = "iRacing's settings folder wasn't found.";

    internal static string? WriteTo(string folder, BackupStore store, Func<SettingsSession, string?> stage)
    {
        if (ReadFrom(folder) is not { } session) return NoFolder;
        if (stage(session) is { } error) return error;
        session.Write(store);
        return null;
    }

    public static List<SetupValue> Pending(SettingsSession session) =>
        session.Pending.Select(s => new SetupValue(s.FileName, s.Section, s.Key, s.Applied)).ToList();

    public static string? StageValues(SettingsSession session, IEnumerable<SetupValue> values)
    {
        foreach (var v in values)
        {
            if (session.Find(v.File, v.Section, v.Key) is not { } setting) return Missing;
            if (session.SetDraft(setting, v.Value) is { } error) return error;
        }
        return null;
    }

    public static string? Fix(string id, out IReadOnlyList<SetupValue> before)
    {
        IReadOnlyList<SetupValue> was = Array.Empty<SetupValue>();
        string? error = Write(session =>
        {
            if (Stage(session, id) is { } failed) return failed;
            was = Pending(session);
            return null;
        });
        before = error is null ? was : Array.Empty<SetupValue>();
        return error;
    }

    public static string? Restore(IReadOnlyList<SetupValue> values) => Write(session => StageValues(session, values));

    private static string? Write(Func<SettingsSession, string?> stage)
    {
        if (!Services.External.Allowed("write iRacing settings")) return null;
        if (AppWatcher.IsRunningNow(IracingPaths.SimProcess)) return SimRunning;
        try
        {
            return IracingPaths.FindDocumentsFolder() is { } folder ? WriteTo(folder, new BackupStore(IracingPaths.BackupFolder), stage) : NoFolder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return ex.Message;
        }
    }
}
