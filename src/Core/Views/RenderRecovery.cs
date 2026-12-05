using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Core.Views;

internal static class RenderRecovery
{
    private const int RenderThreadFailure = unchecked((int)0x88980406);
    private static int _failures;

    internal static bool IsRenderFailure(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is COMException { HResult: RenderThreadFailure }) return true;
        return false;
    }

    internal static void Recover()
    {
        bool stayInSoftware = ++_failures > 1;
        if (stayInSoftware) RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        foreach (Window window in Application.Current.Windows)
        {
            if (PresentationSource.FromVisual(window) is not HwndSource { CompositionTarget: { } target }) continue;
            try
            {
                target.RenderMode = RenderMode.SoftwareOnly;
                if (!stayInSoftware)
                    window.Dispatcher.BeginInvoke(() =>
                    {
                        try { target.RenderMode = RenderMode.Default; } catch { }
                    }, DispatcherPriority.Background);
            }
            catch
            {
            }
            window.InvalidateVisual();
        }
    }
}
