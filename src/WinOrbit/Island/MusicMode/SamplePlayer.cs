using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Services;
using WinOrbit.Wallpaper;

namespace WinOrbit.Island;

/// <summary>
/// A made-up song for the preview: a sunset cover, two minutes long, with its own lyrics, a clock that runs while
/// it "plays", and shuffle and repeat that switch. Nothing makes a sound.
/// </summary>
internal sealed class SamplePlayer : IPlayer, IDisposable
{
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private readonly DispatcherTimer _loop = new() { Interval = TimeSpan.FromSeconds(1) };
    private TimeSpan _from = TimeSpan.FromSeconds(1);

    public SamplePlayer()
    {
        Art = SampleArt();
        _clock.Start();
        _loop.Tick += (_, _) => { if (_clock.IsRunning && Position >= Duration) { _from = TimeSpan.Zero; _clock.Restart(); Changed?.Invoke(); } };
        _loop.Start();
    }

    internal Task<List<LyricLine>?> Words { get; } = Task.FromResult<List<LyricLine>?>(SampleLyrics());
    public bool HasTrack => true;
    public string Title => "Golden Hour";
    public string Artist => "Sample artist";
    public string Album => "Preview";
    public string Source => "Preview";
    public string DisplayTitle => Title;
    public bool IsPlaying => _clock.IsRunning;
    public ImageSource? Art { get; }
    public TimeSpan Duration => TimeSpan.FromMinutes(2);
    public TimeSpan Position { get { var p = _from + _clock.Elapsed; return p > Duration ? Duration : p; } }
    public bool CanSeek => true;
    public bool CanShuffle => true;
    public bool CanRepeat => true;
    public bool? Shuffle { get; private set; } = false;
    public MediaRepeat? Repeat { get; private set; } = MediaRepeat.Off;
    public event Action? Changed;

    public void PlayPause()
    {
        if (_clock.IsRunning) { _from = Position; _clock.Reset(); } else _clock.Start();
        Changed?.Invoke();
    }

    public void Next() { _from = TimeSpan.Zero; _clock.Restart(); Changed?.Invoke(); }
    public void Previous() => Next();

    public Task<bool> SeekAsync(TimeSpan position)
    {
        _from = position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;
        if (_clock.IsRunning) _clock.Restart(); else _clock.Reset();
        Changed?.Invoke();
        return Task.FromResult(true);
    }

    public Task<bool> ToggleShuffleAsync() { Shuffle = !(Shuffle ?? false); Changed?.Invoke(); return Task.FromResult(true); }
    public Task<bool> CycleRepeatAsync() { Repeat = MediaService.NextRepeat(Repeat); Changed?.Invoke(); return Task.FromResult(true); }
    public void Dispose() { _loop.Stop(); _clock.Stop(); }

    /// <summary>Original words written for the preview.</summary>
    internal static List<LyricLine> SampleLyrics()
    {
        string[] words =
        {
            "", "Streetlights waking one by one", "The city hums a softer tune", "We left the noise an hour ago",
            "And followed roads we didn't know", "", "Hold the light, don't let it fade", "Paint the sky in every shade",
            "Stay right here, the night can wait", "We're living in the golden hour", "", "Windows down and music loud",
            "Your laughter drifting through the crowd", "The sun is slipping, taking time", "To leave a little gold behind", "",
            "Hold the light, don't let it fade", "Paint the sky in every shade", "Stay right here, the night can wait",
            "We're living in the golden hour", "We're living in the golden hour", "",
        };
        var lines = new List<LyricLine>();
        for (var i = 0; i < words.Length; i++) lines.Add(new LyricLine(TimeSpan.FromSeconds(2 + i * 5.2), words[i]));
        return lines;
    }

    /// <summary>A sunset gradient with a soft sun, drawn here (no file).</summary>
    private static BitmapSource SampleArt()
    {
        const int size = 256;
        var px = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var t = y / (double)(size - 1);
                var c = t < 0.55 ? ColorMath.Lerp(Color.FromRgb(0x5B, 0x2A, 0xC9), Color.FromRgb(0xE9, 0x2F, 0x6B), t / 0.55)
                                 : ColorMath.Lerp(Color.FromRgb(0xE9, 0x2F, 0x6B), Color.FromRgb(0xFF, 0xA0, 0x3D), (t - 0.55) / 0.45);
                var d = Math.Sqrt(Math.Pow(x - size * 0.5, 2) + Math.Pow(y - size * 0.62, 2)) / (size * 0.2);
                if (d < 1.4) c = ColorMath.Lerp(Color.FromRgb(0xFF, 0xE2, 0x9A), c, Math.Clamp((d - 0.85) / 0.55, 0, 1));
                var i = (y * size + x) * 4;
                px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255;
            }
        var art = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4);
        art.Freeze();
        return art;
    }
}
