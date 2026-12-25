using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Island;

/// <summary>What a turn of the wheel over the closed capsule changes: with Ctrl the app in front, with Shift the brightness.</summary>
internal enum WheelAim { Volume, App, Brightness }

public partial class IslandWindow
{
    private const int FreshMs = 2500;   // turns closer together than this carry on from the last one

    internal static WheelAim AimOf(bool ctrl, bool shift) => ctrl == shift ? WheelAim.Volume : ctrl ? WheelAim.App : WheelAim.Brightness;

    // Asked at the turn itself: the island never has the keyboard, so WPF doesn't know which keys are down.
    private static WheelAim Aim() => AimOf(Native.GetAsyncKeyState(Native.VK_CONTROL) < 0, Native.GetAsyncKeyState(Native.VK_SHIFT) < 0);

    // ------------------------------------------------------------------ Ctrl: the app in front
    private (AppVolume.App App, double Level, long At)? _wheelApp;

    /// <summary>The app in front if it has sound, else the one that plays: nobody aims at an app that is silent.</summary>
    internal static AppVolume.App? InFront(IReadOnlyList<AppVolume.App> apps, string process) =>
        apps.FirstOrDefault(a => !a.System && a.Key.Equals(process, StringComparison.OrdinalIgnoreCase)) ?? apps.FirstOrDefault(a => a is { System: false, Active: true });

    /// <summary>"Spotify · 40", with a long name cut so that the number stays in sight.</summary>
    internal static string AppLevel(string name, double level) => $"{(name.Length > 18 ? name[..17].TrimEnd() + "…" : name)} · {level * 100:0}";

    private void TurnApp(int delta)
    {
        var now = Environment.TickCount64;
        if (_wheelApp is not { } last || now - last.At > FreshMs)
        {
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid);
            if (InFront(AppVolume.List(), AppVolume.ProcessOf(pid).Name) is not { } app) { Peek(Glyph.Volume, Lang.T("No app has sound now"), 1.6); return; }
            last = (app, app.Volume, now);
        }
        var level = VolumeAfter(last.Level, delta);
        _wheelApp = (last.App, level, now);
        AppVolume.SetVolume(last.App.Key, level);
        ShowLevel(last.App.Muted || level < 0.005 ? Glyph.Mute : Glyph.Volume, level, AppLevel(last.App.Name, level));
    }

    // ------------------------------------------------------------------ Shift: the brightness
    private double? _light;
    private long _lightAt;
    private int _lightTurn;
    private bool _lightBusy;

    /// <summary>A notch is five hundredths: brightness is coarser than volume, and monitors are slow to follow.</summary>
    internal static double LightAfter(double light, int delta) => Math.Clamp(light + delta / 120.0 * 5, 0, 100);

    /// <summary>A monitor takes a moment for every change, so turns that come meanwhile go together into the next one.</summary>
    private async void TurnLight(int delta)
    {
        _lightTurn += delta;
        if (_lightBusy) return;
        _lightBusy = true;
        try
        {
            if (_light is null || Environment.TickCount64 - _lightAt > FreshMs) _light = await Task.Run(Brightness.Get);
            if (_light is null) { Peek(Glyph.Brightness, Lang.T("This screen doesn't let apps change its brightness"), 1.8); return; }
            while (_lightTurn != 0)
            {
                var light = LightAfter(_light.Value, _lightTurn);
                (_light, _lightTurn) = (light, 0);
                ShowLevel(Glyph.Brightness, light / 100, $"{light:0}");
                await Task.Run(() => Brightness.Set((int)Math.Round(light)));
            }
        }
        catch (Exception ex) { Log.WarnOnce("Brightness by wheel", ex); }
        finally { (_lightBusy, _lightTurn, _lightAt) = (false, 0, Environment.TickCount64); }
    }

    private void ShowLevel(string glyph, double level, string text)
    {
        if (_expanded || !IsVisible) return;
        if (S.VolumeHud) ShowHud(glyph, level, text, subject: glyph == Glyph.Mute ? Glyph.Volume : glyph);
        else Peek(glyph, text, 1.4);
    }
}
