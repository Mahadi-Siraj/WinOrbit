using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Interop;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class EdgeLightTests
{
    [Theory]
    [InlineData(0, 0, 1920, 1080, 1, 62)]
    [InlineData(-3840, -840, 3840, 2160, 2, 124)]
    [InlineData(1920, -120, 1080, 1920, 1.5, 90)] // Depth is capped at 1/12 of the shorter side.
    [InlineData(-800, 0, 800, 600, 1, 50)]
    public void Bands_hug_all_four_physical_edges_and_never_cover_the_middle(int x, int y, int w, int h, double scale, int expectedDepth)
    {
        var bands = EdgeLight.Bounds(x, y, w, h, scale).ToList();
        Assert.Equal(4, bands.Count);
        Assert.Equal(4, bands.Select(b => b.Side).Distinct().Count());
        foreach (var (side, box) in bands)
        {
            Assert.InRange(box.X, x, x + w - box.Width);
            Assert.InRange(box.Y, y, y + h - box.Height);
            Assert.False(new Rect(box.X, box.Y, box.Width, box.Height).Contains(x + w / 2d, y + h / 2d));
            if (side is EdgeLight.Side.Top or EdgeLight.Side.Bottom) Assert.Equal(w, box.Width);
            else Assert.Equal(h, box.Height);
            Assert.Equal(expectedDepth, Math.Min(box.Width, box.Height));
        }
    }

    [Fact]
    public void Wpf_bands_render_green_at_full_charge_and_fall_to_transparent_inward()
    {
        RunSta(() =>
        {
            foreach (var side in Enum.GetValues<EdgeLight.Side>())
            {
                var band = EdgeLight.Band(side, GlowCue.Full, 80, null, true, TimeSpan.FromSeconds(1));
                Assert.False(band.HasAnimatedProperties);
                band.Measure(new Size(100, 100));
                band.Arrange(new Rect(0, 0, 100, 100));
                var bitmap = new RenderTargetBitmap(100, 100, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(band);
                var pixels = new byte[40000];
                bitmap.CopyPixels(pixels, 400, 0);
                int Pixel(int depth) => 4 * (side switch
                {
                    EdgeLight.Side.Top => depth * 100 + 50,
                    EdgeLight.Side.Bottom => (99 - depth) * 100 + 50,
                    EdgeLight.Side.Left => 5000 + depth,
                    _ => 5099 - depth
                });
                var near = Pixel(1);
                Assert.True(pixels[near + 1] > pixels[near] && pixels[near + 1] > pixels[near + 2]);
                Assert.True(pixels[near + 3] > pixels[Pixel(25) + 3]);
                Assert.True(pixels[Pixel(25) + 3] > pixels[Pixel(65) + 3]);
                Assert.InRange(pixels[Pixel(99) + 3], 0, 2);
            }
            var music = EdgeLight.Band(EdgeLight.Side.Bottom, GlowCue.Music, 55, Colors.Blue, false, TimeSpan.FromSeconds(1));
            Assert.True(music.HasAnimatedProperties);
            Assert.Equal(240, EdgeLight.Hues(GlowCue.Music, Colors.Blue).Hue);
        });
    }

    [Fact]
    public void Window_has_click_through_and_no_activation_styles_before_it_is_shown()
    {
        RunSta(() =>
        {
            var window = EdgeLight.Strip(new Int32Rect(0, 0, 200, 40), 1, new Border());
            try
            {
                var hwnd = new WindowInteropHelper(window).EnsureHandle();
                var styles = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
                const long flags = Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_LAYERED;
                Assert.Equal(flags, styles & flags);
                Assert.False(window.IsVisible || window.IsHitTestVisible || window.ShowActivated || window.ShowInTaskbar);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void Playing_again_replaces_all_four_windows_and_expiry_releases_them()
    {
        RunSta(() =>
        {
            // Exercise real HWNDs without putting a test effect over a contributor's desktop.
            int x = Monitors.All().Min(m => m.Bounds.Left) - 400;
            var rect = new Native.RECT { Left = x, Top = 0, Right = x + 320, Bottom = 180 };
            var screen = new MonitorInfo(IntPtr.Zero, "test", rect, rect, false, 1);
            var dispatcher = Dispatcher.CurrentDispatcher;
            Window[] Strips() => PresentationSource.CurrentSources.OfType<HwndSource>()
                .Where(s => s.Dispatcher == dispatcher).Select(s => s.RootVisual).OfType<Window>().ToArray();
            var light = new EdgeLight();
            var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            timeout.Tick += (_, _) => frame.Continue = false;
            try
            {
                light.Play([screen], GlowCue.Charging, 55, null);
                var initial = Strips();
                Assert.Equal(4, initial.Length);
                Assert.All(initial, w =>
                {
                    Assert.True(w.IsVisible);
                    Assert.False(w.IsActive);
                });
                light.Play([screen], GlowCue.Full, 55, null);
                Assert.All(initial, w => Assert.False(w.IsVisible));
                var replacement = Strips();
                Assert.Equal(4, replacement.Length);
                int closed = 0;
                foreach (var w in replacement)
                    w.Closed += (_, _) => { if (++closed == 4) frame.Continue = false; };
                timeout.Start();
                Dispatcher.PushFrame(frame);
                Assert.Equal(4, closed);
                Assert.Empty(Strips());
            }
            finally
            {
                timeout.Stop();
                light.Clear();
            }
        });
    }

    private static void RunSta(Action test)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { test(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }
}
