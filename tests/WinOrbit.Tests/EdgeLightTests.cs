using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Design;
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
            if (side is GlowEdge.Top or GlowEdge.Bottom) Assert.Equal(w, box.Width);
            else Assert.Equal(h, box.Height);
            Assert.Equal(expectedDepth, Math.Min(box.Width, box.Height));
        }
    }

    [Fact]
    public void Wpf_bands_render_green_at_full_charge_and_fall_to_transparent_inward()
    {
        WpfTest.Run(() =>
        {
            foreach (var side in Enum.GetValues<GlowEdge>())
            {
                var band = new GlowBand(side, GlowPath.For(side, GlowEdge.Bottom, 100, 100), GlowCue.Full, 80, null, true);
                Assert.False(band.HasAnimatedProperties);
                band.Measure(new Size(100, 100));
                band.Arrange(new Rect(0, 0, 100, 100));
                var bitmap = new RenderTargetBitmap(100, 100, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(band);
                var pixels = new byte[40000];
                bitmap.CopyPixels(pixels, 400, 0);
                int Pixel(int depth) => 4 * (side switch
                {
                    GlowEdge.Top => depth * 100 + 50,
                    GlowEdge.Bottom => (99 - depth) * 100 + 50,
                    GlowEdge.Left => 5000 + depth,
                    _ => 5099 - depth
                });
                var near = Pixel(1);
                Assert.True(pixels[near + 1] > pixels[near] && pixels[near + 1] > pixels[near + 2]);
                Assert.True(pixels[near + 3] > pixels[Pixel(25) + 3]);
                Assert.True(pixels[Pixel(25) + 3] > pixels[Pixel(65) + 3]);
                Assert.InRange(pixels[Pixel(99) + 3], 0, 2);
            }
            var music = new GlowBand(GlowEdge.Bottom, GlowPath.For(GlowEdge.Bottom, GlowEdge.Bottom, 100, 100), GlowCue.Music, 55, Colors.Blue, false);
            music.Start(TimeSpan.FromSeconds(1));
            Assert.True(music.HasAnimatedProperties);
            Assert.Equal(240, EdgeLight.Hues(GlowCue.Music, Colors.Blue).Hue);
        });
    }

    [Theory]
    [InlineData((int)GlowEdge.Bottom)]
    [InlineData((int)GlowEdge.Left)]
    [InlineData((int)GlowEdge.Right)]
    [InlineData((int)GlowEdge.Top)]
    public void Real_pixels_start_locally_travel_to_the_far_edge_and_bounce(int source)
    {
        WpfTest.Run(() =>
        {
            var origin = (GlowEdge)source;
            var adjacent = (GlowEdge)((source + 1) % 4);
            var opposite = (GlowEdge)((source + 2) % 4);
            byte Sample(GlowEdge side, double time, int depth = 1, int along = 120)
            {
                bool horizontal = side is GlowEdge.Top or GlowEdge.Bottom;
                int w = horizontal ? 240 : 60, h = horizontal ? 60 : 240;
                var host = new Grid();
                var band = new GlowBand(side, GlowPath.For(side, origin, 1920, 1080), GlowCue.Charging, 75, null, false);
                host.Children.Add(band);
                host.Measure(new Size(w, h));
                host.Arrange(new Rect(0, 0, w, h));
                band.Draw(time);
                var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                target.Render(host);
                int x = horizontal ? along : side == GlowEdge.Left ? depth : w - depth - 1;
                int y = !horizontal ? along : side == GlowEdge.Top ? depth : h - depth - 1;
                var pixel = new byte[4];
                target.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
                return pixel[3];
            }
            Assert.True(Sample(origin, 0.14) > 120);
            Assert.True(Sample(origin, 0.14, along: 3) < 10);
            Assert.True(Sample(adjacent, 0.14) < 10);
            Assert.True(Sample(adjacent, 0.57) > 100);
            Assert.True(Sample(opposite, 0.57) < 10);
            Assert.True(Sample(opposite, GlowWave.Arrival) > 170);
            Assert.True(Sample(opposite, 0.95, 20) > Sample(opposite, 1.19, 20) + 18);
            Assert.True(Sample(origin, GlowWave.Seconds) < 2);
        });
    }

    [Fact]
    public void Window_has_click_through_and_no_activation_styles_before_it_is_shown()
    {
        WpfTest.Run(() =>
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
    public void A_scale_change_puts_a_strip_back_on_its_edge()
    {
        WpfTest.Run(() =>
        {
            int x = Monitors.All().Min(m => m.Bounds.Left) - 400;   // off every screen, and never shown
            var window = EdgeLight.Strip(new Int32Rect(x, 20, 200, 40), 1, new Border());
            var hwnd = new WindowInteropHelper(window).EnsureHandle();
            Native.RECT Now() { Native.GetWindowRect(hwnd, out var r); return r; }
            try
            {
                Assert.Equal((x, 20, 200, 40), (Now().Left, Now().Top, Now().Width, Now().Height));
                // What Windows does to a window that lands on a display with another scale.
                Native.SetWindowPos(hwnd, IntPtr.Zero, x + 30, 50, 300, 60, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
                Assert.Equal(300, Now().Width);
                typeof(Window).GetMethod("OnDpiChanged", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(window, [new DpiScale(1, 1), new DpiScale(1.5, 1.5)]);
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.Equal((x, 20, 200, 40), (Now().Left, Now().Top, Now().Width, Now().Height));
            }
            finally { window.Close(); }
        });
    }

    [Theory, InlineData(false), InlineData(true)]
    public void Playing_again_replaces_every_window_and_expiry_releases_them(bool ripple)
    {
        WpfTest.Run(() =>
        {
            // Without a GPU, or with Windows' animations off (as on a build server), there is no ripple, only the light.
            int count = ripple && GlowEffect.Available && !EdgeLight.Still ? 5 : 4;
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
                light.Play([screen], GlowCue.Charging, 55, null, GlowEdge.Bottom, ripple);
                var initial = Strips();
                Assert.Equal(count, initial.Length);
                Assert.All(initial, w =>
                {
                    Assert.True(w.IsVisible);
                    Assert.False(w.IsActive);
                });
                light.Play([screen], GlowCue.Full, 55, null, GlowEdge.Bottom, ripple);
                Assert.All(initial, w => Assert.False(w.IsVisible));
                var replacement = Strips();
                Assert.Equal(count, replacement.Length);
                int closed = 0;
                foreach (var w in replacement)
                    w.Closed += (_, _) => { if (++closed == count) frame.Continue = false; };
                timeout.Start();
                Dispatcher.PushFrame(frame);
                Assert.Equal(count, closed);
                Assert.Empty(Strips());
            }
            finally
            {
                timeout.Stop();
                light.Clear();
            }
        });
    }

    [Fact]
    public void Pulling_the_charger_stops_its_animation_and_leaves_other_light_alone() => WpfTest.Run(() =>
    {
        if (!GlowEffect.Available) return;   // no animation without a GPU
        int x = Monitors.All().Min(m => m.Bounds.Left) - 400;
        var rect = new Native.RECT { Left = x, Top = 0, Right = x + 320, Bottom = 180 };
        var screen = new MonitorInfo(IntPtr.Zero, "test", rect, rect, false, 1);
        var light = new EdgeLight();
        try
        {
            Assert.True(light.Play([screen], GlowCue.Charging, 55, null, GlowEdge.Bottom, false, scene: new ChargeScene(64, ChargeStyle.Tide), edges: false));
            Assert.True(light.EndCharging());
            Assert.False(light.EndCharging());
            Assert.True(light.Play([screen], GlowCue.Connected, 55, null, GlowEdge.Bottom, false));
            Assert.False(light.EndCharging());
        }
        finally { light.Clear(); }
    });
}
