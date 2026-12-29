using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>How a recording is made.</summary>
public sealed record RecordOptions(int Fps, bool Pointer, bool Sound);

/// <summary>
/// Records part of one screen to an MP4 file, on this PC. Windows.Graphics.Capture hands over each changed frame of
/// the monitor on the graphics card; the chosen area is copied out there (never through the CPU) into a small pool of
/// textures, and Windows' own encoder (MediaTranscoder, hardware H.264 where the PC has it) writes the file. With sound
/// on, what the speakers play is recorded too (WASAPI loopback: the same mix you hear, never the microphone). Both
/// streams are timed by the performance counter, so they stay in step.
/// </summary>
internal sealed class Recorder
{
    private const int Slots = 4;   // frames waiting for the encoder; more just costs memory

    private readonly Gpu _gpu;
    private readonly GraphicsCaptureItem _item;
    private readonly Direct3D11CaptureFramePool _pool;
    private readonly GraphicsCaptureSession _session;
    private readonly Slot[] _slots = new Slot[Slots];
    private readonly Lane _video = new(), _audio = new();
    private readonly Stopwatch _clock = new();
    private readonly long _start;          // performance counter, 100 ns units
    private readonly long _gap;            // 100 ns between frames at the chosen rate
    private readonly object _turn = new();
    private readonly System.Threading.Timer _later;
    private Direct3D11CaptureFrame? _late; // the newest picture, until the rate and the encoder let it through
    private bool _lateForRoom;
    private long _due;
    private readonly int _itemW, _itemH;
    private Native.D3D11_BOX _box;
    private MediaStreamSource? _mss;
    private IRandomAccessStream? _file;
    private Task? _transcode;
    private Loopback? _loopback;
    private long _lastVideo = long.MinValue;
    private Slot? _lastSlot;
    private int _frames, _dropped;
    private volatile bool _stopping;
    private string? _error;

    public string Path { get; }
    public int Width { get; }
    public int Height { get; }
    public TimeSpan Elapsed => _clock.Elapsed;
    /// <summary>Windows was still writing the file when nobody could wait any longer: it may yet become a good one.</summary>
    public bool Unfinished { get; private set; }

    /// <summary>Something went wrong mid-recording (raised once, on a worker thread); the caller should stop.</summary>
    public event Action<string>? Failed;

    private sealed class Slot
    {
        public IntPtr Texture;
        public IDirect3DSurface Surface = null!;
        public bool Busy;
        public long BusySince;
    }

    private Recorder(IntPtr monitor, Int32Rect area, RecordOptions o, string path)
    {
        Path = path;
        Width = area.Width;
        Height = area.Height;
        _gap = 10_000_000L / Math.Clamp(o.Fps, 10, 120);
        _later = new System.Threading.Timer(_ => Later());
        _gpu = Gpu.Create();
        try
        {
            _item = GpuCapture.ForMonitor(monitor);
            _itemW = _item.Size.Width;
            _itemH = _item.Size.Height;
            if (area.X < 0 || area.Y < 0 || area.X + area.Width > _itemW || area.Y + area.Height > _itemH)
                throw new ArgumentException(Lang.T("The area is outside the screen."));
            _box = new Native.D3D11_BOX { Left = (uint)area.X, Top = (uint)area.Y, Right = (uint)(area.X + area.Width), Bottom = (uint)(area.Y + area.Height), Back = 1 };
            for (var i = 0; i < Slots; i++)
            {
                var desc = new Native.D3D11_TEXTURE2D_DESC
                {
                    Width = (uint)area.Width, Height = (uint)area.Height, MipLevels = 1, ArraySize = 1, Format = Native.DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1,
                    Usage = Native.D3D11_USAGE_DEFAULT, BindFlags = Native.D3D11_BIND_SHADER_RESOURCE | Native.D3D11_BIND_RENDER_TARGET,
                };
                Marshal.ThrowExceptionForHR(_gpu.CreateTexture2D(_gpu.Device, ref desc, IntPtr.Zero, out var tex));
                _slots[i] = new Slot { Texture = tex };
                _slots[i].Surface = GpuCapture.SurfaceOf(tex);
            }
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_gpu.WinRt, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, _item.Size);   // one can be held in _late
            _session = _pool.CreateCaptureSession(_item);
            _session.IsCursorCaptureEnabled = o.Pointer;
            GpuCapture.TryNoBorder(_session);   // Windows 10 shows its yellow frame; that's fine for a recording
            _start = Now();
        }
        catch { Release(); throw; }
    }

    /// <summary>
    /// Start recording <paramref name="area"/> (in the monitor's own pixels; even width and height) into
    /// <paramref name="path"/>. Throws with a readable message when it can't.
    /// </summary>
    public static async Task<Recorder> StartAsync(IntPtr monitor, Int32Rect area, RecordOptions o, string path)
    {
        if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException(Lang.T("This version of Windows can't record the screen."));
        var r = await Task.Run(() => new Recorder(monitor, area, o, path));
        try
        {
            if (o.Sound)
            {
                try { r._loopback = Loopback.Open(r._start, r._audio, msg => r.Fail(msg)); }
                catch (Exception ex) { Log.Warn("Screen recording: no sound — " + ex.Message); }
            }
            await r.BeginAsync(o);
            return r;
        }
        catch
        {
            await r.StopAsync();
            // CreateNew may have failed because another program already owns this name.
            if (r._file is not null) RemovePartial(path);
            throw;
        }
    }

    internal static void RemovePartial(string path) =>
        Cleanup("partial recording", () => System.IO.File.Delete(path));

    // Release each native resource independently, including after a partially constructed capture.
    private static void Cleanup(string name, Action release)
    {
        try { release(); }
        catch (Exception ex) { Log.WarnOnce("Releasing " + name, ex); }
    }

    private async Task BeginAsync(RecordOptions o)
    {
        var input = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)Width, (uint)Height);
        var video = new VideoStreamDescriptor(input);
        _mss = _loopback is { } lb
            ? new MediaStreamSource(video, new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm((uint)lb.Rate, 2, 16)))
            : new MediaStreamSource(video);
        _mss.BufferTime = TimeSpan.Zero;
        _mss.CanSeek = false;
        _mss.Starting += (_, a) => a.Request.SetActualStartPosition(TimeSpan.Zero);
        _mss.SampleRequested += (_, a) => (a.Request.StreamDescriptor is VideoStreamDescriptor ? _video : _audio).Request(a.Request);

        var (ow, oh) = ScreenCapture.OutputSize(Width, Height);
        var profile = new MediaEncodingProfile
        {
            Container = new ContainerEncodingProperties { Subtype = MediaEncodingSubtypes.Mpeg4 },
            Video = new VideoEncodingProperties { Subtype = MediaEncodingSubtypes.H264, Width = (uint)ow, Height = (uint)oh, Bitrate = ScreenCapture.Bitrate(ow, oh, o.Fps) },
            Audio = _loopback is { } l ? AudioEncodingProperties.CreateAac((uint)l.Rate, 2, 192_000) : null,
        };
        profile.Video.FrameRate.Numerator = (uint)o.Fps;
        profile.Video.FrameRate.Denominator = 1;
        profile.Video.PixelAspectRatio.Numerator = 1;
        profile.Video.PixelAspectRatio.Denominator = 1;

        _file = await FileRandomAccessStream.OpenAsync(Path, FileAccessMode.ReadWrite, StorageOpenOptions.None, FileOpenDisposition.CreateNew);
        var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
        var prepared = await transcoder.PrepareMediaStreamSourceTranscodeAsync(_mss, _file, profile);
        if (!prepared.CanTranscode)
            throw new InvalidOperationException(prepared.FailureReason == TranscodeFailureReason.CodecNotFound
                ? Lang.T("Windows has no video encoder on this PC (the Media Feature Pack may be missing).")
                : Lang.F($"Windows couldn't set up the video encoder ({prepared.FailureReason})."));

        _pool.FrameArrived += OnFrame;
        _item.Closed += OnClosed;
        _session.StartCapture();
        _loopback?.Start();
        _clock.Start();
        _transcode = prepared.TranscodeAsync().AsTask();
        _ = _transcode.ContinueWith(t => { if (t.IsFaulted && !_stopping) Fail(Lang.F($"The encoder stopped: {t.Exception?.InnerException?.Message}")); }, TaskScheduler.Default);
        Log.Info($"Screen recording: {Width}×{Height} → {ow}×{oh} at {o.Fps} fps, {(_loopback is null ? "no sound" : $"sound {_loopback.Rate} Hz")}, pointer {(o.Pointer ? "on" : "off")}");
    }

    private void OnFrame(Direct3D11CaptureFramePool pool, object _)
    {
        try
        {
            lock (_turn)
            {
                if (_stopping || pool.TryGetNextFrame() is not { } frame) return;
                if (_lateForRoom) _dropped++;
                _lateForRoom = false;
                _late?.Dispose();
                _late = null;
                if (frame.ContentSize.Width != _itemW || frame.ContentSize.Height != _itemH)
                {
                    frame.Dispose();
                    Fail(Lang.T("The screen's resolution changed, so the recording stopped there."));
                    return;
                }
                _late = frame;
                // Windows takes about half a second to send the first picture: it shows from the very start, so the video
                // doesn't open on black (the sound keeps its own true times, so they stay in step).
                LetThrough(_lastVideo == long.MinValue ? 0 : frame.SystemRelativeTime.Ticks - _start);
            }
        }
        catch (Exception ex) { Fail(Lang.F($"Recording failed: {ex.Message}")); }
    }

    /// <summary>
    /// Windows sends a picture only when something changes. If the last one before the screen stands still came too early,
    /// no other follows it, so it is taken a moment later; in anything that moves, the next one has replaced it by then.
    /// </summary>
    private void Later()
    {
        try
        {
            lock (_turn)
                if (!_stopping && _late is { } frame) LetThrough(Math.Max(_due, frame.SystemRelativeTime.Ticks - _start));
        }
        catch (Exception ex) { Fail(Lang.F($"Recording failed: {ex.Message}")); }
    }

    private void LetThrough(long t)
    {
        var due = _due;
        var slot = Keep(t, _gap, ref due) ? TakeSlot() : null;
        if (slot is null)
        {
            _lateForRoom = due != _due;
            _later.Change(Math.Max(0, (_due - t) / 10_000) + 20, Timeout.Infinite);
            return;
        }
        CopyLate(slot);
        _lateForRoom = false;
        _due = due;
        _lastVideo = t;
        _lastSlot = slot;
        Push(slot, t);
    }

    private void CopyLate(Slot slot)
    {
        var tex = GpuCapture.TextureOf(_late!.Surface);
        try { lock (_gpu.Gate) _gpu.Copy(_gpu.Context, slot.Texture, 0, 0, 0, 0, tex, 0, ref _box); }
        finally { Marshal.Release(tex); }
        _late.Dispose();
        _late = null;
    }

    /// <summary>
    /// Whether the picture at <paramref name="t"/> is kept, and when the next one is due. Counted from when it was due and
    /// not from when it came, so a 75 or 144 Hz screen gives 60 pictures a second too, with half a millisecond of slack.
    /// </summary>
    internal static bool Keep(long t, long gap, ref long due)
    {
        if (t < due - 5_000) return false;
        due = t - due > gap ? t + gap : due + gap;
        return true;
    }

    private void OnClosed(GraphicsCaptureItem item, object _) => Fail(Lang.T("The screen was disconnected, so the recording stopped there."));

    /// <summary>Ends the recording as a good video that says why it stopped.</summary>
    internal void EndEarly(string why) => Fail(why);

    private void Push(Slot slot, long t)
    {
        var sample = MediaStreamSample.CreateFromDirect3D11Surface(slot.Surface, TimeSpan.FromTicks(t));
        sample.Processed += (_, _) => { lock (_slots) slot.Busy = false; };
        _frames++;
        if (!_video.Push(sample)) lock (_slots) slot.Busy = false;
    }

    private Slot? TakeSlot()
    {
        lock (_slots)
        {
            var now = Environment.TickCount64;
            foreach (var s in _slots)
                if (!s.Busy) { s.Busy = true; s.BusySince = now; return s; }
            // In case a pipeline never reports a sample as processed: reuse one that has been out for a long time.
            var oldest = _slots.MinBy(s => s.BusySince)!;
            if (now - oldest.BusySince < 1500) return null;
            oldest.BusySince = now;
            return oldest;
        }
    }

    private void Fail(string message)
    {
        lock (_slots)
        {
            if (_error is not null || _stopping) return;
            _error = message;
        }
        Log.Warn("Screen recording: " + message);
        Failed?.Invoke(message);
    }

    /// <summary>
    /// Stop and finish the file. <c>Saved</c> says whether it's a good video; <c>Problem</c> is why it ended early or
    /// failed (a recording can be saved and still have stopped early, when the screen's resolution changed, say).
    /// </summary>
    public async Task<(bool Saved, string? Problem)> StopAsync()
    {
        if (_stopping) return (false, _error);
        lock (_turn) _stopping = true;
        _clock.Stop();
        _later.Dispose();
        var end = Now() - _start;
        Cleanup("capture events", () => _pool.FrameArrived -= OnFrame);
        Cleanup("capture events", () => _item.Closed -= OnClosed);
        Cleanup("capture session", _session.Dispose);
        if (_loopback is not null)
        {
            await _loopback.StopAsync();
            if (_loopback.LostAt is { } lost) _error ??= Lang.F($"The sound stopped at {Fmt.Clock(lost)}.");
        }

        // A screen that didn't change at the end still lasts until Stop: repeat the last picture there.
        if (_lastSlot is { } last && _frames > 0 && (_late is not null || end - _lastVideo > 1_000_000) && TakeSlot() is { } copy)
        {
            try
            {
                var all = new Native.D3D11_BOX { Right = (uint)Width, Bottom = (uint)Height, Back = 1 };
                if (_late is not null) CopyLate(copy);
                else lock (_gpu.Gate) _gpu.Copy(_gpu.Context, copy.Texture, 0, 0, 0, 0, last.Texture, 0, ref all);
                Push(copy, Math.Max(end, _lastVideo + 1));
            }
            catch (Exception ex) { lock (_slots) copy.Busy = false; Log.Warn("Screen recording: its still ending could not be added: " + ex.Message); }
        }
        Cleanup("recording video stream", _video.End);
        Cleanup("recording audio stream", _audio.End);

        var finished = false;
        if (_transcode is { } t)
        {
            // Long enough for a slow or busy drive; quitting has a shorter limit of its own.
            var done = await Task.WhenAny(t, Task.Delay(TimeSpan.FromMinutes(3)));
            if (done != t) (Unfinished, _error) = (true, Lang.F($"Windows took too long to finish the video. What it wrote is in {Path}"));
            else if (t.IsCanceled) _error ??= Lang.T("The encoder cancelled the recording.");
            else if (t.IsFaulted) _error ??= Lang.F($"The encoder failed: {t.Exception?.InnerException?.Message}");
            else finished = true;
        }
        Cleanup("recording stream", () => _file?.Dispose());
        Release();
        if (_frames == 0) _error ??= Lang.T("Nothing was recorded.");
        var saved = finished && _frames > 0;
        Log.Info($"Screen recording: stopped after {Elapsed.TotalSeconds:0.0} s, {_frames} frames ({_dropped} skipped while the encoder was busy), {(saved ? "saved" : "not saved")}{(_error is null ? "" : " — " + _error)}");
        return (saved, _error);
    }

    private void Release()
    {
        Cleanup("capture timer", () => _later?.Dispose());
        Cleanup("capture frame", () => _late?.Dispose());
        Cleanup("capture frame pool", () => _pool?.Dispose());
        foreach (var s in _slots)
        {
            if (s is null) continue;
            Cleanup("capture surface", () => (s.Surface as IDisposable)?.Dispose());
            if (s.Texture != IntPtr.Zero)
            {
                Cleanup("capture texture", () => Marshal.Release(s.Texture));
                s.Texture = IntPtr.Zero;
            }
        }
        Cleanup("capture device", _gpu.Dispose);
    }

    /// <summary>The performance counter in 100 ns units: the clock both capture frames and sound packets are stamped with.</summary>
    internal static long Now()
    {
        var ts = Stopwatch.GetTimestamp();
        var f = Stopwatch.Frequency;
        return ts / f * 10_000_000 + ts % f * 10_000_000 / f;
    }

    // ------------------------------------------------------------------ handing samples to the encoder

    /// <summary>
    /// One stream's samples. The encoder asks for the next sample whenever it is ready; if none has arrived yet the
    /// request waits (deferred) until one does, so no thread is ever blocked.
    /// </summary>
    internal sealed class Lane
    {
        private readonly object _gate = new();
        private readonly Queue<MediaStreamSample> _ready = new();
        private MediaStreamSourceSampleRequest? _request;
        private MediaStreamSourceSampleRequestDeferral? _deferral;
        private bool _ended;

        public void Request(MediaStreamSourceSampleRequest request)
        {
            lock (_gate)
            {
                if (_ready.Count > 0) { request.Sample = _ready.Dequeue(); return; }
                if (_ended) { request.Sample = null; return; }   // the end of this stream
                _request = request;
                _deferral = request.GetDeferral();
            }
        }

        /// <summary>False when the stream has already ended (the sample is not used).</summary>
        public bool Push(MediaStreamSample sample)
        {
            MediaStreamSourceSampleRequest? request;
            MediaStreamSourceSampleRequestDeferral? deferral;
            lock (_gate)
            {
                if (_ended) return false;
                if (_request is null) { _ready.Enqueue(sample); return true; }
                request = _request; deferral = _deferral;
                _request = null; _deferral = null;
            }
            request.Sample = sample;
            deferral!.Complete();
            return true;
        }

        /// <summary>No more samples: what is queued is still handed over, then the stream ends.</summary>
        public void End()
        {
            MediaStreamSourceSampleRequest? request = null;
            MediaStreamSourceSampleRequestDeferral? deferral = null;
            lock (_gate)
            {
                if (_ended) return;
                _ended = true;
                if (_request is not null && _ready.Count == 0) { request = _request; deferral = _deferral; _request = null; _deferral = null; }
            }
            if (request is null) return;
            request.Sample = null;
            deferral!.Complete();
        }
    }

    // ------------------------------------------------------------------ what the speakers play

    /// <summary>
    /// Records the default output device's mix (loopback) as 16-bit stereo at 44.1 or 48 kHz. Windows sends nothing
    /// while nothing plays, so gaps are filled with silence to keep the sound on the same clock as the picture.
    /// </summary>
    private sealed class Loopback
    {
        private const int ChunkMs = 20;
        private IAudioClient? _client;
        private IAudioCaptureClient? _capture;
        private AudioMath.Format _format;
        private AudioMath.Resampler? _resampler;
        private readonly Lane _lane;
        private readonly Action<string> _fail;
        private readonly long _start;
        private readonly Thread _thread;
        private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _stop, _changed;
        private bool _started;
        private short[] _pending = new short[48_000];
        private int _pendingFrames;
        private long _written;      // frames handed to the encoder
        private long _lastPacket;

        public int Rate { get; }

        /// <summary>When the sound went away for good, because no output could be listened to any more.</summary>
        public TimeSpan? LostAt { get; private set; }

        private Loopback(IAudioClient client, IAudioCaptureClient capture, AudioMath.Format format, long start, Lane lane, Action<string> fail)
        {
            _client = client; _capture = capture; _format = format; _start = start; _lane = lane; _fail = fail;
            Rate = AudioMath.OutputRate(format.Rate);
            if (Rate != format.Rate) _resampler = new AudioMath.Resampler(format.Rate, Rate);
            _thread = new Thread(Run) { IsBackground = true, Name = "WinOrbit recording sound", Priority = ThreadPriority.AboveNormal };
        }

        public static Loopback Open(long start, Lane lane, Action<string> fail)
        {
            var (client, capture, format) = OpenOutput();
            return new Loopback(client, capture, format, start, lane, fail);
        }

        private static (IAudioClient, IAudioCaptureClient, AudioMath.Format) OpenOutput()
        {
            var client = Speakers.Open();
            try
            {
                var format = Speakers.OpenLoopback(client, 2_000_000) ?? throw new NotSupportedException("the speakers use a sound format WinOrbit can't read");
                var cid = Native.IID_IAudioCaptureClient;
                Marshal.ThrowExceptionForHR(client.GetService(ref cid, out var c));
                return (client, (IAudioCaptureClient)c, format);
            }
            catch { Marshal.ReleaseComObject(client); throw; }
        }

        private void OnOutputs() => _changed = true;

        /// <summary>Goes on with the output that is the default now. Until there is one, the video gets silence.</summary>
        private void Reopen()
        {
            _changed = false;
            ReleaseOutput();
            try
            {
                (_client, _capture, _format) = OpenOutput();
                _resampler = _format.Rate == Rate ? null : new AudioMath.Resampler(_format.Rate, Rate);
                Marshal.ThrowExceptionForHR(_client.Start());
                LostAt = null;
            }
            catch (Exception ex)
            {
                Log.WarnOnce("Recording sound: no output to go on with", ex);
                ReleaseOutput();
                LostAt ??= TimeSpan.FromTicks(Recorder.Now() - _start);
            }
        }

        public void Start()
        {
            Marshal.ThrowExceptionForHR(_client!.Start());
            Hub.Audio.OutputsChanged += OnOutputs;
            _lastPacket = Recorder.Now();
            _thread.Start();
            _started = true;
        }

        public async Task StopAsync()
        {
            _stop = true;
            if (!_started) { ReleaseAudio(); return; }
            // A finished worker already released its COM objects. Never release them again on the dispatcher.
            if (await Task.WhenAny(_finished.Task, Task.Delay(1000)) != _finished.Task)
                Log.Warn("Recording sound did not finish within one second.");
        }

        private void ReleaseAudio()
        {
            Hub.Audio.OutputsChanged -= OnOutputs;
            ReleaseOutput();
            Cleanup("recording sound stream", _lane.End);
        }

        private void ReleaseOutput()
        {
            Cleanup("loopback stream", () => _client?.Stop());
            Cleanup("audio capture", () => { if (_capture is not null) Marshal.ReleaseComObject(_capture); });
            Cleanup("audio client", () => { if (_client is not null) Marshal.ReleaseComObject(_client); });
            (_capture, _client) = (null, null);
        }

        private void Run()
        {
            var tolerance = Rate * 20L / 1000;   // 20 ms either way is still "on time"
            var convert = Array.Empty<short>();
            var tried = 0L;
            try
            {
                while (!_stop)
                {
                    Thread.Sleep(10);
                    if (_changed || (_capture is null && Environment.TickCount64 - tried > 1000))
                    {
                        tried = Environment.TickCount64;
                        Reopen();
                    }
                    var got = false;
                    while (_capture is not null)
                    {
                        // An output that was unplugged answers with an error from then on, and throws nothing.
                        if (_capture.GetNextPacketSize(out var next) < 0) { _changed = true; break; }
                        if (next == 0) break;
                        if (_capture.GetBuffer(out var data, out var frames, out var flags, out _, out var qpc) != 0) break;
                        try
                        {
                            got = true;
                            var n = (int)frames;
                            if (convert.Length < n * 2) convert = new short[n * 2];
                            if ((flags & Native.AUDCLNT_BUFFERFLAGS_SILENT) != 0 || data == IntPtr.Zero) Array.Clear(convert, 0, n * 2);
                            else unsafe { AudioMath.ToStereo16(new ReadOnlySpan<byte>((void*)data, n * _format.BlockAlign), n, _format, convert); }
                            var block = new ReadOnlySpan<short>(convert, 0, n * 2);
                            Span<short> resampled = _resampler is { } rs ? rs.Process(block) : default;
                            if (_resampler is not null) block = resampled;
                            // Place the packet on the recording's clock: silence before it if it comes after a gap,
                            // or drop the part that overlaps silence already written.
                            var at = ((long)qpc - _start) * Rate / 10_000_000;
                            var (pad, skip) = AudioMath.Place(_written + _pendingFrames, at, block.Length / 2, tolerance);
                            Append(default, (int)Math.Min(pad, Rate * 10L));
                            if (skip < block.Length / 2) Append(block[(skip * 2)..], -1);
                        }
                        finally { _capture.ReleaseBuffer(frames); }
                    }
                    var now = Recorder.Now();
                    if (got) _lastPacket = now;
                    else if (now - _lastPacket > 1_000_000)
                    {
                        // Nothing has played for a while: write silence up to a little behind now.
                        var wall = (now - _start) * Rate / 10_000_000 - Rate * 50L / 1000;
                        var behind = wall - (_written + _pendingFrames);
                        if (behind > 0) Append(default, (int)Math.Min(behind, Rate * 10L));
                    }
                    Emit(false);
                }
                Emit(true);
            }
            catch (Exception ex) { _fail(Lang.F($"the sound stopped: {ex.Message}")); }
            finally
            {
                ReleaseAudio();
                _finished.TrySetResult();
            }
        }

        /// <summary>Add stereo frames (or, with <paramref name="silence"/> ≥ 0 and an empty span, that many frames of silence).</summary>
        private void Append(ReadOnlySpan<short> frames, int silence)
        {
            var count = silence >= 0 ? silence : frames.Length / 2;
            if (count <= 0) return;
            var need = (_pendingFrames + count) * 2;
            if (_pending.Length < need) Array.Resize(ref _pending, Math.Max(need, _pending.Length * 2));
            if (silence >= 0) Array.Clear(_pending, _pendingFrames * 2, count * 2);
            else frames.CopyTo(_pending.AsSpan(_pendingFrames * 2));
            _pendingFrames += count;
        }

        private void Emit(bool all)
        {
            var chunk = Rate * ChunkMs / 1000;
            var done = 0;
            while (_pendingFrames - done >= chunk || (all && _pendingFrames - done > 0))
            {
                var n = Math.Min(chunk, _pendingFrames - done);
                var bytes = MemoryMarshal.AsBytes(_pending.AsSpan(done * 2, n * 2)).ToArray();
                var sample = MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(), TimeSpan.FromTicks(_written * 10_000_000 / Rate));
                sample.Duration = TimeSpan.FromTicks(n * 10_000_000L / Rate);
                _lane.Push(sample);
                _written += n;
                done += n;
            }
            if (done == 0) return;
            Array.Copy(_pending, done * 2, _pending, 0, (_pendingFrames - done) * 2);
            _pendingFrames -= done;
        }
    }
}

/// <summary>The sound arithmetic of a recording, kept apart so it can be tested.</summary>
internal static class AudioMath
{
    public readonly record struct Format(int Rate, int Channels, int Bits, bool Float)
    {
        public int BlockAlign => Channels * Bits / 8;
    }

    /// <summary>Reads a WAVEFORMATEX (or WAVEFORMATEXTENSIBLE): PCM 16/24/32-bit or 32-bit float, 1–8 channels. Null for anything else.</summary>
    public static Format? ParseFormat(ReadOnlySpan<byte> wave)
    {
        if (wave.Length < 16) return null;
        var tag = BitConverter.ToUInt16(wave[0..2]);
        var channels = BitConverter.ToUInt16(wave[2..4]);
        var rate = BitConverter.ToInt32(wave[4..8]);
        var bits = BitConverter.ToUInt16(wave[14..16]);
        bool isFloat;
        if (tag == 0xFFFE)
        {
            if (wave.Length < 26) return null;
            var sub = BitConverter.ToUInt16(wave[24..26]);   // the first two bytes of the SubFormat GUID
            if (sub is not (1 or 3)) return null;
            isFloat = sub == 3;
        }
        else if (tag is 1 or 3) isFloat = tag == 3;
        else return null;
        if (channels is < 1 or > 8 || rate is < 8000 or > 384_000) return null;
        if (isFloat ? bits != 32 : bits is not (16 or 24 or 32)) return null;
        return new Format(rate, channels, bits, isFloat);
    }

    /// <summary>AAC takes 44.1 or 48 kHz: keep those, and resample anything else to 48 kHz.</summary>
    public static int OutputRate(int rate) => rate is 44_100 or 48_000 ? rate : 48_000;

    /// <summary>
    /// Converts <paramref name="frames"/> frames to 16-bit stereo. Mono plays on both sides; with more than two channels
    /// the centre (dialogue) is mixed into both sides and the rest is left out.
    /// </summary>
    public static void ToStereo16(ReadOnlySpan<byte> src, int frames, Format f, Span<short> dst)
    {
        for (var i = 0; i < frames; i++)
        {
            var (l, r) = Stereo(src, i, f);
            dst[i * 2] = ToShort(l);
            dst[i * 2 + 1] = ToShort(r);
        }
    }

    /// <summary>One frame as left and right, from -1 to 1 (louder when the centre is mixed in).</summary>
    public static (float Left, float Right) Stereo(ReadOnlySpan<byte> src, int frame, Format f)
    {
        var bytes = f.Bits / 8;
        var at = frame * f.BlockAlign;
        var l = Read(src, at, f, bytes);
        var r = f.Channels > 1 ? Read(src, at + bytes, f, bytes) : l;
        if (f.Channels <= 2) return (l, r);
        var c = Read(src, at + 2 * bytes, f, bytes) * 0.7071f;
        return (l + c, r + c);
    }

    private static float Read(ReadOnlySpan<byte> s, int at, Format f, int bytes)
    {
        if (f.Float) return BitConverter.ToSingle(s.Slice(at, 4));
        return bytes switch
        {
            2 => BitConverter.ToInt16(s.Slice(at, 2)) / 32768f,
            3 => ((s[at] << 8) | (s[at + 1] << 16) | (s[at + 2] << 24)) / 2147483648f,
            _ => BitConverter.ToInt32(s.Slice(at, 4)) / 2147483648f,
        };
    }

    private static short ToShort(float v) => (short)Math.Clamp(MathF.Round(v * 32767f), -32768f, 32767f);

    /// <summary>
    /// Where a packet that was recorded at frame <paramref name="at"/> goes when <paramref name="written"/> frames are
    /// already in the track: silence to add first (it came after a gap), or frames to drop from its start (it overlaps
    /// silence that was already written). Within <paramref name="tolerance"/> it simply follows on.
    /// </summary>
    public static (long Pad, int Skip) Place(long written, long at, int frames, long tolerance)
    {
        if (at > written + tolerance) return (at - written, 0);
        if (at < written - tolerance) return (0, (int)Math.Min(frames, written - at));
        return (0, 0);
    }

    /// <summary>Linear resampling of 16-bit stereo, carrying its position from one block to the next.</summary>
    public sealed class Resampler
    {
        private readonly double _step;
        private double _pos;
        private short _lastL, _lastR;
        private short[] _out = new short[4096];

        public Resampler(int inRate, int outRate) => _step = (double)inRate / outRate;

        /// <summary>The block at the new rate (valid until the next call).</summary>
        public Span<short> Process(ReadOnlySpan<short> input)
        {
            var n = input.Length / 2;
            var produced = 0;
            while (true)
            {
                var i0 = (int)Math.Floor(_pos);
                if (i0 + 1 >= n) break;
                var f = _pos - i0;
                short l0 = i0 < 0 ? _lastL : input[2 * i0], r0 = i0 < 0 ? _lastR : input[2 * i0 + 1];
                short l1 = input[2 * (i0 + 1)], r1 = input[2 * (i0 + 1) + 1];
                if (_out.Length < (produced + 1) * 2) Array.Resize(ref _out, _out.Length * 2);
                _out[produced * 2] = (short)Math.Round(l0 + (l1 - l0) * f);
                _out[produced * 2 + 1] = (short)Math.Round(r0 + (r1 - r0) * f);
                produced++;
                _pos += _step;
            }
            if (n > 0) { _lastL = input[2 * (n - 1)]; _lastR = input[2 * (n - 1) + 1]; _pos -= n; }
            return _out.AsSpan(0, produced * 2);
        }
    }
}
