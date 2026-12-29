using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Design;

/// <summary>
/// Windows shows a new window at once, and WPF needs a moment more for its first picture: a big window is an empty
/// frame until then. This keeps it off the screen until the picture is there.
/// </summary>
internal static class FirstPicture
{
    /// <summary>However slow the drawing is, the window shows after this long.</summary>
    internal const int LongestMs = 600;

    /// <summary>Call it before the window is shown. <paramref name="shown"/> runs once, when it is on the screen.</summary>
    internal static void Await(Window window, Action? shown = null)
    {
        var clock = new Stopwatch();
        var frames = 0;
        var done = false;
        DispatcherTimer? late = null;

        window.SourceInitialized += (_, _) =>
        {
            clock.Start();
            Native.Cloak(new WindowInteropHelper(window).Handle, true);
            late = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(LongestMs) };
            late.Tick += (_, _) => Reveal("not waited for any longer");
            late.Start();
        };
        window.ContentRendered += (_, _) => { if (!done) CompositionTarget.Rendering += OnFrame; };
        window.Closed += (_, _) => Stop();

        // The first picture is on its way to the graphics card when WPF says it is rendered, and there two frames on.
        void OnFrame(object? sender, EventArgs e) { if (++frames >= 2) Reveal("first picture"); }

        void Stop()
        {
            done = true;
            late?.Stop();
            CompositionTarget.Rendering -= OnFrame;
        }

        void Reveal(string why)
        {
            if (done) return;
            Stop();
            Native.Cloak(new WindowInteropHelper(window).Handle, false);
            Log.Info($"'{window.Title}' on screen after {clock.ElapsedMilliseconds} ms ({why})");
            shown?.Invoke();
        }
    }
}
