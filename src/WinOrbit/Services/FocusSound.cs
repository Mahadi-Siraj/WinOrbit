using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// Plays one of the <see cref="Ambience"/> sounds while a focus block runs. It steps aside for a call that starts, and when
/// it fades out by itself the block is over. Windows' volume mixer shows it as WinOrbit.
/// </summary>
internal sealed class FocusSound : IDisposable
{
    private readonly Mixer _mixer = new();
    private readonly DispatcherTimer _previewEnd;
    private string? _preview;
    private string[]? _mics;        // apps that already had the microphone when the block started
    private bool _hushed;
    private Speaker? _speaker;

    internal FocusSound()
    {
        _previewEnd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _previewEnd.Tick += (_, _) => { _previewEnd.Stop(); _preview = null; Update(); };
        Hub.Timers.Changed += Update;
        Hub.Privacy.Changed += Update;
        Hub.Audio.OutputsChanged += OnOutputs;
        Hub.Sleep.Slept += OnSlept;
    }

    /// <summary>What should be heard now, or null for silence.</summary>
    internal static string? Wanted(string setting, string? preview, bool focusing, bool call, bool hushed)
    {
        var kind = preview ?? (focusing && !call && !hushed ? setting : null);
        return kind is not null && Array.IndexOf(Ambience.Kinds, kind) >= 0 ? kind : null;
    }

    /// <summary>An app took the microphone since the block began. One that always has it open is no call.</summary>
    internal static bool IsCall(string[] atStart, IReadOnlyList<string> now) => now.Except(atStart).Any();

    internal void Update()
    {
        var focusing = Hub.Timers is { Running: true, Mode: TimerMode.Focus };
        var now = Hub.Privacy.Microphone;
        if (!focusing) (_mics, _hushed) = (null, false);
        else _mics = _mics is null ? [.. now] : _mics.Any(m => !now.Contains(m)) ? [.. _mics.Intersect(now)] : _mics;

        var s = Hub.Settings.Island;
        var kind = Wanted(s.FocusSound, _preview, focusing, _mics is not null && IsCall(_mics, now), _hushed);
        if (kind is null && _speaker is { Failed: true }) Retry();
        if (_mixer.Want(kind, s.FocusSoundLevel)) _speaker = new Speaker(_mixer);
    }

    /// <summary>A few seconds of a sound, to choose by. In a running block the sound itself changes at once.</summary>
    internal void Preview(string kind)
    {
        _previewEnd.Stop();
        _preview = kind != "Off" && !(Hub.Timers is { Running: true, Mode: TimerMode.Focus }) ? kind : null;
        if (_preview is not null) _previewEnd.Start();
        Update();
    }

    private void OnOutputs()
    {
        if (_speaker is { Failed: true }) { Retry(); Update(); }
        else _speaker?.Reopen();
    }

    /// <summary>After a speaker that could not play: the next sound gets a new one.</summary>
    private void Retry() { _speaker = null; _mixer.End(); }

    private void OnSlept(bool _) { _hushed = true; Update(); }

    public void Dispose()
    {
        _previewEnd.Stop();
        Hub.Timers.Changed -= Update;
        Hub.Privacy.Changed -= Update;
        Hub.Audio.OutputsChanged -= OnOutputs;
        Hub.Sleep.Slept -= OnSlept;
        _speaker?.Stop();
    }

    /// <summary>Fades between sounds and silence. Filled on the speaker's thread, told what to play on the UI thread.</summary>
    internal sealed class Mixer
    {
        private readonly Lock _gate = new();
        private string? _want, _kind;
        private double _level, _gain, _step;
        private double _aim = double.NaN;
        private bool _ended = true;
        private Ambience? _sound;
        private uint _seed = (uint)Environment.TickCount;

        /// <summary>True when there is something to play and nobody playing it: the caller starts a speaker.</summary>
        internal bool Want(string? kind, double level)
        {
            lock (_gate)
            {
                (_want, _level) = (kind, Loudness(level));
                if (kind is null || !_ended) return false;
                _ended = false;
                return true;
            }
        }

        internal void End() { lock (_gate) _ended = true; }

        /// <summary>The slider's 0..1 as a factor: hearing is not linear, so the middle is a quarter of the top.</summary>
        internal static double Loudness(double level) { level = Math.Clamp(level, 0, 1); return level * level * 2.4; }

        /// <summary>False once it has faded to silence and nothing else is wanted: that speaker is done.</summary>
        internal bool Fill(Span<float> stereo)
        {
            string? want;
            double level;
            lock (_gate)
            {
                (want, level) = (_want, _level);
                if (want is null && _gain == 0) { _sound = null; _ended = true; return false; }
            }
            if (_sound is null || _gain == 0 && _kind != want)
            {
                (_kind, _sound) = (want, new Ambience(want!, _seed += 7919));
            }
            _sound.Fill(stereo);
            // In from silence and out to it over two seconds; to another loudness, or making way for another sound, in a third of one.
            var target = want == _kind ? level : 0;
            if (target != _aim)
            {
                _aim = target;
                _step = Math.Max(Math.Abs(target - _gain), 0.001) / Ambience.Rate / (want is null || _gain == 0 ? 2 : 0.35);
            }
            for (var i = 0; i + 1 < stereo.Length; i += 2)
            {
                _gain = _gain < target ? Math.Min(target, _gain + _step) : Math.Max(target, _gain - _step);
                stereo[i] = (float)Math.Clamp(stereo[i] * _gain, -1, 1);
                stereo[i + 1] = (float)Math.Clamp(stereo[i + 1] * _gain, -1, 1);
            }
            return true;
        }
    }

    /// <summary>One thread that feeds the default output while there is something to play, and then ends.</summary>
    private sealed class Speaker
    {
        private const int BufferMs = 120;
        private readonly Mixer _mixer;
        private volatile bool _stop, _reopen;
        /// <summary>It gave up: there is no output it could play on.</summary>
        internal volatile bool Failed;

        internal Speaker(Mixer mixer)
        {
            _mixer = mixer;
            new Thread(Run) { IsBackground = true, Name = "WinOrbit focus sound", Priority = ThreadPriority.AboveNormal }.Start();
        }

        internal void Reopen() => _reopen = true;
        internal void Stop() => _stop = true;

        private void Run()
        {
            var tries = 0;
            try
            {
                while (!_stop)
                {
                    _reopen = false;
                    try
                    {
                        if (Play(ref tries)) return;
                    }
                    catch (Exception ex) when (ex is COMException or InvalidCastException)
                    {
                        // No output, or it was unplugged. Another one usually takes over within a second.
                        if (++tries > 5) { Failed = true; Log.Warn("Focus sound: " + ex.Message); return; }
                    }
                    if (!_reopen) Thread.Sleep(700);
                }
            }
            catch (Exception ex) { Failed = true; Log.Error("Focus sound", ex); }
        }

        /// <summary>True when there is nothing more to play, false when the output should be opened again.</summary>
        private bool Play(ref int tries)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            Marshal.ThrowExceptionForHR(en.GetDefaultAudioEndpoint(0 /* render */, 0 /* console */, out var device));
            var iid = Native.IID_IAudioClient;
            Marshal.ThrowExceptionForHR(device.Activate(ref iid, Native.CLSCTX_ALL, IntPtr.Zero, out var o));
            var client = (IAudioClient)o;
            object? service = null;
            var format = Marshal.AllocCoTaskMem(18);
            try
            {
                // 32-bit float stereo at 48 kHz; Windows converts to whatever the output runs at.
                Marshal.Copy(new short[] { 3, 2 }, 0, format, 2);
                Marshal.WriteInt32(format, 4, Ambience.Rate);
                Marshal.WriteInt32(format, 8, Ambience.Rate * 8);
                Marshal.Copy(new short[] { 8, 32, 0 }, 0, format + 12, 3);
                Marshal.ThrowExceptionForHR(client.Initialize(Native.AUDCLNT_SHAREMODE_SHARED, Native.AUDCLNT_STREAMFLAGS_CONVERT, BufferMs * 10_000L, 0, format, IntPtr.Zero));
                Marshal.ThrowExceptionForHR(client.GetBufferSize(out var size));
                var rid = Native.IID_IAudioRenderClient;
                Marshal.ThrowExceptionForHR(client.GetService(ref rid, out service));
                var render = (IAudioRenderClient)service;
                var block = new float[size * 2];
                var started = false;
                while (!_stop && !_reopen)
                {
                    Marshal.ThrowExceptionForHR(client.GetCurrentPadding(out var waiting));
                    var free = (int)(size - waiting);
                    if (free > 0)
                    {
                        if (!_mixer.Fill(block.AsSpan(0, free * 2))) { Thread.Sleep(BufferMs); client.Stop(); return true; }
                        Marshal.ThrowExceptionForHR(render.GetBuffer((uint)free, out var to));
                        Marshal.Copy(block, 0, to, free * 2);
                        Marshal.ThrowExceptionForHR(render.ReleaseBuffer((uint)free, 0));
                    }
                    if (!started) { Marshal.ThrowExceptionForHR(client.Start()); started = true; tries = 0; }
                    Thread.Sleep(BufferMs / 3);
                }
                client.Stop();
                return _stop;
            }
            finally
            {
                Marshal.FreeCoTaskMem(format);
                if (service is not null) Marshal.ReleaseComObject(service);
                Marshal.ReleaseComObject(client);
                Marshal.ReleaseComObject(device);
                Marshal.ReleaseComObject(en);
            }
        }
    }
}
