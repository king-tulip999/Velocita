using System.IO;
using System.Windows;
using System.Windows.Controls;
using Core.Services;
using Core.SimRacing.IracingFiles;

namespace Core.Views;

internal static class IracingSetupDialog
{
    private static bool _checking, _waiting;

    public static void CheckLater(MainWindow window, AppServices app)
    {
        if (!AppIdentity.IsVelocita || app.Demo || app.Config.Ui.SetupPending) return;
        _ = Run(window, app);
    }

    public static void Resume(MainWindow window, AppServices app)
    {
        if (_waiting) CheckLater(window, app);
    }

    public static void SimClosed(MainWindow window, AppServices app, string process)
    {
        if (string.Equals(process, IracingPaths.SimProcess, StringComparison.OrdinalIgnoreCase)) CheckLater(window, app);
    }

    private static SettingsSession? Read()
    {
        try { return SetupChecks.Read(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static async Task Run(MainWindow window, AppServices app)
    {
        if (_checking) return;
        _checking = true;
        try
        {
            _waiting = false;
            var session = await Task.Run(Read);
            var settings = app.Config.SimRacing.IracingController;
            var checks = SetupChecks.Run(session, settings.SetupTicked);
            bool changed = SetupChecks.Forget(checks, settings.SetupTold);
            bool show = SetupChecks.ShouldShow(checks, settings.SetupTold);
            bool free = window.IsVisible && window.WindowState != WindowState.Minimized && !window.SetupOpen && !window.ModalOpen;
            _waiting = show && !free;
            if (show && free) changed |= SetupChecks.Remember(checks, settings.SetupTold);
            if (changed) app.Save();
            if (show && free) await Show(window, app);
        }
        catch (Exception ex)
        {
            App.LogError(ex);
        }
        finally
        {
            _checking = false;
        }
    }

    public static Task<bool> Show(IModalHost window, AppServices app)
    {
        var list = new IracingSetupList(app, big: false);
        var buttons = new StackPanel();
        var close = new Button { Content = "Close", Style = Ui.Res<Style>("PrimaryButton"), IsCancel = true, IsDefault = true };
        close.Click += (_, _) => window.CloseModal(true);
        buttons.Children.Add(close);
        string where = app.Config.SimRacing.IracingController.ShowPage ? " Find them again on iRacing Controller, under Health and backups." : "";
        return window.ShowModal(Ui.Dialog(window, "Set up iRacing", $"{AppIdentity.Name} works best with these.{where}", list, buttons, null, 520));
    }
}
