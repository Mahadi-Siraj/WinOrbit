using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using WinOrbit.Capture;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>What the player said last: where the song was, when, and how fast it moves (0 while it stands still).</summary>
internal sealed record SongMoment(double Position, DateTimeOffset At, double Rate, double Length);

/// <summary>
/// Hears the song this PC is playing until <see cref="SongMatch"/> knows how far its words are off. It takes what goes to
/// the speakers, not a microphone, and keeps only how loud a few bands of pitch are, in memory, until it is done.
/// </summary>
internal sealed class SongEar : IDisposable
{
    /// <summary>Between two looks at what was heard, in seconds of song.</summary>
    private const int Every = 5;
    private const int First = 25, Enough = 240;

    private readonly SongMatch _match;
    private readonly Action<double> _found;
    private readonly double _length;
    private readonly SongSound _sound = new();
    private volatile SongMoment? _now;
    private volatile bool _stop, _reopen;
    private readonly AutoResetEvent _wake = new(false);   // something above changed
    private Action? _closed;
    private readonly Action _gaveUp;

    /// <param name="length">The song's length: while the player reports another one (an advert), nothing counts. 0 = unknown.</param>
    /// <param name="found">Gets the seconds to show the words later, on the ear's own thread; never after it is disposed of.</param>
    /// <param name="gaveUp">There is nothing to listen to, or the sound never fitted the words.</param>
    private SongEar(IReadOnlyList<LyricLine> lines, double reach, double least, double length, Action<double> found, Action gaveUp)
    {
        (_match, _length, _found, _gaveUp) = (new SongMatch(lines, reach, least), length, found, gaveUp);
        new Thread(Run) { IsBackground = true, Name = "WinOrbit song timing", Priority = ThreadPriority.BelowNormal }.Start();
    }

    /// <summary>An ear for what <paramref name="media"/> plays, which answers on the screen's thread.</summary>
    internal static SongEar On(MediaService media, Dispatcher ui, IReadOnlyList<LyricLine> lines, double reach, double least, double length, Action<double> found, Action gaveUp)
    {
        SongEar? ear = null;
        ear = new SongEar(lines, reach, least, length, shift => ui.BeginInvoke(() => { if (!ear!._stop) found(shift); }), () => ui.BeginInvoke(() => { if (!ear!._stop) gaveUp(); }));
        ear._closed = () => { media.Changed -= Tell; Hub.Audio.OutputsChanged -= Reopen; };
        media.Changed += Tell;
        Hub.Audio.OutputsChanged += Reopen;
        Tell();
        return ear;
        void Reopen() { ear._reopen = true; ear._wake.Set(); }
        void Tell()
        {
            ear._now = new(media.Position.TotalSeconds, DateTimeOffset.UtcNow, media.IsPlaying ? media.Rate : 0, media.Duration.TotalSeconds);
            ear._wake.Set();
        }
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _closed?.Invoke();
        _closed = null;
    }

    private void Run()
    {
        try
        {
            for (int tries = 0, next = First * SongSound.Rate; !_stop;)
            {
                _reopen = false;
                try { if (Hear(ref next)) break; }
                catch (Exception ex) when (ex is COMException or InvalidCastException)
                {
                    // No output, one that was unplugged, or one an app keeps to itself. Another usually takes over within a second.
                    if (++tries > 3) { Log.WarnOnce("Listening for the words' timing", ex); break; }
                }
                Thread.Sleep(1000);
            }
        }
        catch (Exception ex) { Log.WarnOnce("Listening for the words' timing", ex); }
        if (!_stop && !_done) _gaveUp();
    }

    /// <summary>How long to wait before the next look: a tenth of a second while the song plays, and until something changes once it is paused.</summary>
    internal static int Pause(bool running, SongMoment? now) => running || now is { Rate: > 0 } ? 100 : Timeout.Infinite;

    private bool _done;

    /// <summary>Listens to the output that is the default now. True when that is over, false when another one should be opened.</summary>
    private bool Hear(ref int next)
    {
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        try
        {
            client = Speakers.Open();
            if (Speakers.OpenLoopback(client, 5_000_000) is not { } format) return true;
            var cid = Native.IID_IAudioCaptureClient;
            Marshal.ThrowExceptionForHR(client.GetService(ref cid, out var c));
            capture = (IAudioCaptureClient)c;
            var running = false;

            var bands = new VoiceBands(format.Rate, Heard);
            while (!_stop && !_reopen && _sound.Count < Enough * SongSound.Rate)
            {
                _wake.WaitOne(Pause(running, _now));
                if (_stop || _reopen) break;
                // An open recording keeps the PC awake, so there is none while the song is paused.
                var playing = _now is { Rate: > 0 };
                if (playing != running) Marshal.ThrowExceptionForHR(playing ? client.Start() : client.Stop());
                running = playing;
                if (!playing) { bands.Skip(); continue; }
                while (!_stop && Check(capture.GetNextPacketSize(out var waiting)) && waiting > 0)
                {
                    if (!Check(capture.GetBuffer(out var data, out var frames, out var flags, out _, out var qpc))) break;
                    try
                    {
                        // The performance counter's time of the first sample, as a time of day.
                        var at = DateTimeOffset.UtcNow - TimeSpan.FromTicks(Stopwatch.GetElapsedTime(0).Ticks - (long)qpc);
                        if ((flags & Native.AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == IntPtr.Zero) bands.Skip();
                        else unsafe { bands.Add(new ReadOnlySpan<byte>((void*)data, (int)frames * format.BlockAlign), (int)frames, format, at); }
                    }
                    finally { capture.ReleaseBuffer(frames); }
                }
                if (_sound.Count < next) continue;
                next = _sound.Count + Every * SongSound.Rate;
                if (_match.Look(_sound) is not { } shift) continue;
                Log.Info($"Words timed by ear after {_sound.Count / SongSound.Rate} s of song: {shift:+0.0;-0.0;0} s");
                _done = true;
                if (!_stop) _found(shift);
                return true;
            }
            if (_sound.Count >= Enough * SongSound.Rate) Log.Info("Words not timed by ear: the sound never clearly fitted them");
            return !_reopen || _sound.Count >= Enough * SongSound.Rate;
        }
        finally
        {
            try { client?.Stop(); } catch (COMException) { }
            if (capture is not null) Marshal.ReleaseComObject(capture);
            if (client is not null) Marshal.ReleaseComObject(client);
        }

        static bool Check(int result) { Marshal.ThrowExceptionForHR(result); return true; }
    }

    private void Heard(DateTimeOffset at, float[] voice, float[] all)
    {
        if (Moment(_now, at, _length) is { } moment) _sound.Put(moment, voice, all);
    }

    /// <summary>Which moment of the song was playing at a time of day, or null when that can't be told.</summary>
    internal static int? Moment(SongMoment? now, DateTimeOffset at, double length)
    {
        if (now is null || now.Rate is < 0.4 or > 2.5 || !double.IsFinite(now.Rate)) return null;
        if (length > 0 && Math.Abs(now.Length - length) > 1.5) return null;
        var position = now.Position + (at - now.At).TotalSeconds * now.Rate;
        return position < 0 || now.Length > 0 && position > now.Length ? null : (int)(position * SongSound.Rate);
    }
}

/// <summary>Turns sound into <see cref="SongSound"/>'s bands, 50 times a second.</summary>
internal sealed class VoiceBands
{
    private const int Size = 1024;
    private readonly int _thin, _rate;
    private readonly double _hop;
    private readonly Action<DateTimeOffset, float[], float[]> _heard;
    private readonly float[] _left = new float[Size], _right = new float[Size], _window = new float[Size];
    private readonly double[] _re = new double[Size], _im = new double[Size];
    private readonly int[] _edges;
    private readonly float[] _voice = new float[SongSound.Bands], _all = new float[SongSound.Bands];
    private double _sumL, _sumR, _due = Size;
    private int _held, _at;
    private long _count;

    internal VoiceBands(int rate, Action<DateTimeOffset, float[], float[]> heard)
    {
        _thin = Math.Max(1, (int)Math.Round(rate / 16000.0));
        _rate = rate / _thin;
        _hop = (double)_rate / SongSound.Rate;
        _heard = heard;
        for (var i = 0; i < Size; i++) _window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (Size - 1)));
        _edges = SongSound.Edges.Select(f => (int)Math.Ceiling(f * Size / _rate)).ToArray();
    }

    /// <summary>The sound has a gap: start again after it.</summary>
    internal void Skip() { _count = 0; _due = Size; _held = 0; _sumL = _sumR = 0; }

    /// <param name="at">When the first of these samples played.</param>
    internal void Add(ReadOnlySpan<byte> data, int frames, AudioMath.Format format, DateTimeOffset at)
    {
        for (var i = 0; i < frames; i++)
        {
            var (l, r) = AudioMath.Stereo(data, i, format);
            _sumL += l; _sumR += r;
            if (++_held < _thin) continue;
            _left[_at] = (float)(_sumL / _thin); _right[_at] = (float)(_sumR / _thin);
            _sumL = _sumR = 0; _held = 0;
            _at = (_at + 1) % Size;
            if (++_count < _due) continue;
            _due += _hop;
            Measure();
            _heard(at + TimeSpan.FromSeconds((double)(i + 1) / format.Rate - Size / 2.0 / _rate), _voice, _all);
        }
    }

    private void Measure()
    {
        // The sum and the difference of the speakers in one transform, as its real and imaginary parts.
        for (var i = 0; i < Size; i++)
        {
            var j = (_at + i) % Size;
            _re[i] = (_left[j] + _right[j]) * 0.5 * _window[i];
            _im[i] = (_left[j] - _right[j]) * 0.5 * _window[i];
        }
        Transform(_re, _im);
        for (var b = 0; b < SongSound.Bands; b++)
        {
            double voice = 0, all = 0;
            for (var k = _edges[b]; k < _edges[b + 1]; k++)
            {
                double a = _re[k], c = _im[k], d = _re[Size - k], e = _im[Size - k];
                double middle = ((a + d) * (a + d) + (c - e) * (c - e)) / 4, sides = ((c + e) * (c + e) + (d - a) * (d - a)) / 4;
                all += middle;
                voice += Math.Max(0, middle - 2 * sides);
            }
            (_voice[b], _all[b]) = ((float)voice, (float)all);
        }
    }

    /// <summary>A fast Fourier transform in place; the length is a power of two.</summary>
    internal static void Transform(double[] re, double[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (var size = 2; size <= n; size <<= 1)
        {
            var (stepIm, stepRe) = Math.SinCos(-2 * Math.PI / size);
            for (var start = 0; start < n; start += size)
            {
                double wr = 1, wi = 0;
                for (int k = start, h = start + size / 2; k < start + size / 2; k++, h++)
                {
                    double xr = re[h] * wr - im[h] * wi, xi = re[h] * wi + im[h] * wr;
                    re[h] = re[k] - xr; im[h] = im[k] - xi;
                    re[k] += xr; im[k] += xi;
                    (wr, wi) = (wr * stepRe - wi * stepIm, wr * stepIm + wi * stepRe);
                }
            }
        }
    }
}
