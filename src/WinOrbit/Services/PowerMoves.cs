using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>Restart, shut down, sign out and screen off, for the launcher. Everything but the screen asks for a second Enter there.</summary>
internal static class PowerMoves
{
    internal enum Move { Restart, ShutDown, SignOut }

    /// <summary>
    /// For Windows' own shutdown.exe. "/t 0" matters: with any other wait Windows closes apps by force, and work that isn't
    /// saved is lost. This way an app can still ask, and Windows shows who is holding it up.
    /// </summary>
    internal static string Arguments(Move move) => move switch { Move.Restart => "/r /t 0", Move.ShutDown => "/s /t 0", _ => "/l" };

    internal static void Do(Move move)
    {
        Hub.Store.Save();
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), Arguments(move)) { CreateNoWindow = true, UseShellExecute = false })?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            Log.Warn($"Could not {move}: {ex.Message}");
            Hub.Island.Peek(Design.Glyph.Warning, Lang.T("Windows didn't allow that"));
        }
    }

    /// <summary>The screens go dark until the next key or move. It waits a moment: letting go of Enter would wake them again.</summary>
    internal static void ScreenOff()
    {
        var window = new HwndSource(new HwndSourceParameters("WinOrbit screen off") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 });
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        var sent = false;
        wait.Tick += (_, _) =>
        {
            if (sent) { wait.Stop(); window.Dispose(); return; }
            sent = Native.PostMessage(window.Handle, Native.WM_SYSCOMMAND, Native.SC_MONITORPOWER, Native.ScreensOff);
            if (!sent) { Log.Warn("The screen could not be switched off"); sent = true; }
        };
        wait.Start();
    }
}
