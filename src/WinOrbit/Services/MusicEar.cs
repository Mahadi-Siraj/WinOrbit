using System.Runtime.InteropServices;
using WinOrbit.Capture;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Hears how much bass, voice and treble this PC is playing, for the moving music shapes. It takes what goes to the
/// speakers, never a microphone, keeps only <see cref="SoundBands.Count"/> numbers that are overwritten 40 times a
/// second, and runs only while a shape is on screen and moving. One ear serves them all. Call from the UI thread.
/// </summary>
internal static class MusicEar
{
    private static readonly double[] _latest = new double[SoundBands.Count];
    private static Listener? _listener;
    private static int _looking;

    /// <summary>Someone starts watching. Each call needs one <see cref="Leave"/>.</summary>
    internal static void Listen()
    {
        if (++_looking == 1) _listener = new Listener();
    }

    internal static void Leave()
    {
        if (_looking == 0 || --_looking > 0) return;
        _listener?.Stop();
        _listener = null;
    }

    /// <summary>The default speakers changed: listen to the new ones.</summary>
    internal static void Stale() => _listener?.Again();

    /// <summary>
    /// How strong each band is now, 0 to 1, lowest pitch first. Where the sound can't be heard (an app keeps the device
    /// to itself), it is guessed from Windows' loudness meter, so that the shapes still follow the music.
    /// </summary>
    internal static void Read(Span<double> into)
    {
        if (_listener is { Hears: true } ear) ear.Read(into);
        else SoundBands.Guess(Math.Sqrt(Hub.Audio.Peak()), Environment.TickCount64 / 1000.0, into);
    }

    private sealed class Listener
    {
        /// <summary>After this long without sound nothing is playing. Windows sends nothing at all while it is silent.</summary>
        private const int Silent = 140;
        private readonly AutoResetEvent _wake = new(false);
        private readonly double[] _levels = new double[SoundBands.Count];
        private volatile bool _stop, _again;
        private long _heard;

        internal volatile bool Hears;

        internal Listener() => new Thread(Run) { IsBackground = true, Name = "WinOrbit music shapes", Priority = ThreadPriority.BelowNormal }.Start();

        internal void Stop() { _stop = true; _wake.Set(); }
        internal void Again() { _again = true; _wake.Set(); }

        internal void Read(Span<double> into)
        {
            if (Environment.TickCount64 - Interlocked.Read(ref _heard) > Silent) into.Clear();
            else _levels.CopyTo(into);
        }

        private void Run()
        {
            while (!_stop)
            {
                _again = false;
                if (!Hear()) return;
                Hears = false;
                if (!_stop && !_again) _wake.WaitOne(3000);   // a pause between tries
            }
        }

        /// <returns>False when trying again makes no sense.</returns>
        private bool Hear()
        {
            IAudioClient? client = null;
            IAudioCaptureClient? capture = null;
            try
            {
                client = Speakers.Open();
                if (Speakers.OpenLoopback(client, 2_000_000) is not { } format) return false;
                var id = Native.IID_IAudioCaptureClient;
                Marshal.ThrowExceptionForHR(client.GetService(ref id, out var c));
                capture = (IAudioCaptureClient)c;
                var bands = new SoundBands(format.Rate);
                Marshal.ThrowExceptionForHR(client.Start());
                Hears = true;
                while (!_stop && !_again)
                {
                    _wake.WaitOne(25);
                    while (!_stop && Check(capture.GetNextPacketSize(out var waiting)) && waiting > 0)
                    {
                        if (!Check(capture.GetBuffer(out var data, out var frames, out var flags, out _, out _))) break;
                        try
                        {
                            if ((flags & Native.AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == IntPtr.Zero) continue;
                            bool fresh;
                            unsafe { fresh = bands.Add(new ReadOnlySpan<byte>((void*)data, (int)frames * format.BlockAlign), (int)frames, format); }
                            if (!fresh) continue;
                            bands.Levels.CopyTo(_levels, 0);
                            Interlocked.Exchange(ref _heard, Environment.TickCount64);
                        }
                        finally { capture.ReleaseBuffer(frames); }
                    }
                }
            }
            // No sound device, one that was unplugged, or one an app keeps to itself.
            catch (Exception ex) { Log.WarnOnce("Listening for the music shapes", ex); }
            finally
            {
                try { client?.Stop(); } catch (COMException) { }
                if (capture is not null) Marshal.ReleaseComObject(capture);
                if (client is not null) Marshal.ReleaseComObject(client);
            }
            return true;

            static bool Check(int result) { Marshal.ThrowExceptionForHR(result); return true; }
        }
    }
}

/// <summary>Turns sound into the strength of <see cref="Count"/> bands of pitch, each 0 to 1, 40 times a second.</summary>
internal sealed class SoundBands
{
    internal const int Count = 16, Rate = 40;
    private const int Size = 1024;
    private const double Lowest = 40, Highest = 7000;
    /// <summary>How far below the loudest a band still shows (dB), and how loud the loudest must at least be: hiss isn't music.</summary>
    private const double Range = 30, Floor = -46;
    private readonly int _thin;
    private readonly double _hop, _scale;
    private readonly double[] _ring = new double[Size], _window = new double[Size], _re = new double[Size], _im = new double[Size];
    private readonly int[] _edges = new int[Count + 1];
    private readonly double[] _loud = new double[Count], _best = new double[Count];
    private double _sum, _due = Size, _top = Floor;
    private int _held, _at;
    private long _count;

    internal double[] Levels { get; } = new double[Count];

    internal SoundBands(int rate)
    {
        _thin = Math.Max(1, (int)Math.Round(rate / 16000.0));
        var thinned = (double)rate / _thin;
        _hop = thinned / Rate;
        double all = 0;
        for (var i = 0; i < Size; i++) all += _window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Size - 1));
        _scale = 4 / (all * all);   // a full sine comes to about 1
        for (var b = 0; b <= Count; b++)
        {
            var bin = (int)Math.Round(Lowest * Math.Pow(Highest / Lowest, (double)b / Count) * Size / thinned);
            _edges[b] = Math.Min(Size / 2, b == 0 ? Math.Max(1, bin) : Math.Max(_edges[b - 1] + 1, bin));
        }
        Array.Fill(_best, Floor);
    }

    /// <returns>True when <see cref="Levels"/> are new.</returns>
    internal bool Add(ReadOnlySpan<byte> data, int frames, AudioMath.Format format)
    {
        var fresh = false;
        for (var i = 0; i < frames; i++)
        {
            var (l, r) = AudioMath.Stereo(data, i, format);
            _sum += (l + r) / 2;
            if (++_held < _thin) continue;
            _ring[_at] = _sum / _thin;
            (_sum, _held, _at) = (0, 0, (_at + 1) % Size);
            if (++_count < _due) continue;
            _due += _hop;
            Measure();
            fresh = true;
        }
        return fresh;
    }

    private void Measure()
    {
        for (var i = 0; i < Size; i++) (_re[i], _im[i]) = (_ring[(_at + i) % Size] * _window[i], 0);
        VoiceBands.Transform(_re, _im);
        var top = Floor;
        for (var b = 0; b < Count; b++)
        {
            double power = 0;
            for (var k = _edges[b]; k < _edges[b + 1]; k++) power += _re[k] * _re[k] + _im[k] * _im[k];
            // Music has less and less in the higher bands; lifted a little, a cymbal shows as much as a drum.
            _loud[b] = 10 * Math.Log10(power * _scale + 1e-12) + 1.2 * b;
            top = Math.Max(top, _loud[b]);
        }
        const double dt = 1.0 / Rate;
        _top = Follow(_top, top);
        for (var b = 0; b < Count; b++)
        {
            _best[b] = Follow(_best[b], _loud[b]);
            // Against the band's own best, so each uses its whole height; but a band with next to nothing in it stays low.
            var full = Math.Max(_best[b], _top - 12);
            Levels[b] = Math.Pow(Math.Clamp(1 + (_loud[b] - full) / Range, 0, 1), 1.6);
        }

        // Up at once, down 2 dB a second: a quiet passage looks quiet, and a quiet song fills the shape after a while.
        static double Follow(double from, double to) => Math.Max(Floor, to > from ? from + (to - from) * 0.5 : Math.Max(to, from - 2 * dt));
    }

    /// <summary>Bass, voice and treble, or any other number of groups from the lowest to the highest pitch.</summary>
    internal static void Group(ReadOnlySpan<double> bands, Span<double> into)
    {
        for (var g = 0; g < into.Length; g++)
        {
            // Three are what people hear as bass (to 200 Hz), voices (to 2.6 kHz) and treble; more are cut evenly.
            var (from, to) = into.Length == 3 ? g switch { 0 => (0, 5), 1 => (5, 13), _ => (13, 16) } : (g * bands.Length / into.Length, (g + 1) * bands.Length / into.Length);
            double sum = 0, most = 0;
            for (var b = from; b < to; b++) { sum += bands[b]; most = Math.Max(most, bands[b]); }
            into[g] = (sum / Math.Max(1, to - from) + most) / 2;
        }
    }

    /// <summary>Bands made up from one loudness: every band moves its own way, slowly enough to look like music.</summary>
    internal static void Guess(double loudness, double seconds, Span<double> into)
    {
        for (var b = 0; b < into.Length; b++)
            into[b] = Math.Clamp(loudness * (0.72 + 0.28 * Math.Sin(seconds * (3.1 + b * 0.83) + b * 1.7)), 0, 1);
    }

    /// <summary>A made-up song at 100 beats a minute, for the previews and the sample: a drum, a voice over it and a cymbal between.</summary>
    internal static void Pretend(double seconds, Span<double> into)
    {
        var beat = seconds / 0.6;
        var drum = Math.Exp(-3.4 * (beat - Math.Floor(beat)));
        var cymbal = Math.Exp(-5 * (beat + 0.5 - Math.Floor(beat + 0.5)));
        for (var b = 0; b < into.Length; b++)
        {
            var at = (b + 0.5) / into.Length;
            var voice = Math.Max(0, 0.5 + 0.32 * Math.Sin(seconds * 1.9 + at * 7) + 0.18 * Math.Sin(seconds * 4.3 - at * 11));
            into[b] = Math.Clamp(drum * Bump(at, 0.1, 0.16) + voice * Bump(at, 0.5, 0.24) + 0.7 * cymbal * Bump(at, 0.92, 0.14), 0, 1);
        }
        static double Bump(double x, double centre, double width) => Math.Exp(-(x - centre) * (x - centre) / (width * width));
    }
}
