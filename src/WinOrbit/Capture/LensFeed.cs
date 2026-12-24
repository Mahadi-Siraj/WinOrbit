using System.Runtime.InteropServices;
using System.Windows;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Capture;

/// <summary>
/// One screen, live, for the magnifying lens. The latest picture stays on the graphics card; only the small square under
/// the lens is ever read back, when the lens asks for it. Nothing is kept once the lens is closed.
/// </summary>
internal sealed class LensFeed : IDisposable
{
    private readonly Gpu _gpu;
    private readonly GraphicsCaptureItem _item;
    private readonly Direct3D11CaptureFramePool _pool;
    private readonly GraphicsCaptureSession _session;
    private readonly Action _arrived;
    private readonly Action<Exception?> _lost;
    private readonly int _side;
    private IntPtr _whole, _small;
    private Int32Rect _asked;
    private bool _asking, _closed;
    private long _pictures;

    internal MonitorInfo Screen { get; }
    /// <summary>How many pictures of the screen have come in; 0 until the first.</summary>
    internal long Pictures => Interlocked.Read(ref _pictures);

    /// <param name="side">The largest square, in pixels, that will be asked for.</param>
    /// <param name="arrived">A new picture is here (any thread).</param>
    /// <param name="lost">The screen went away or changed size (null), or the graphics card gave up (any thread).</param>
    internal LensFeed(MonitorInfo screen, int side, Action arrived, Action<Exception?> lost)
    {
        Screen = screen; _side = side; _arrived = arrived; _lost = lost;
        _gpu = Gpu.Create();
        try
        {
            _item = GpuCapture.ForMonitor(screen.Handle);
            _whole = Texture(_item.Size.Width, _item.Size.Height, false);
            _small = Texture(side, side, true);
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_gpu.WinRt, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _item.Size);
            _session = _pool.CreateCaptureSession(_item);
            _session.IsCursorCaptureEnabled = false;   // the real pointer is drawn on top of the lens
            GpuCapture.TryNoBorder(_session);          // Windows 10 shows its yellow frame while the lens is open
            _pool.FrameArrived += OnFrame;
            _item.Closed += OnClosed;
            _session.StartCapture();
        }
        catch { Dispose(); throw; }
    }

    private IntPtr Texture(int width, int height, bool readable)
    {
        var desc = new Native.D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = Native.DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1,
            Usage = readable ? Native.D3D11_USAGE_STAGING : Native.D3D11_USAGE_DEFAULT,
            BindFlags = readable ? 0 : Native.D3D11_BIND_SHADER_RESOURCE,
            CPUAccessFlags = readable ? Native.D3D11_CPU_ACCESS_READ : 0
        };
        Marshal.ThrowExceptionForHR(_gpu.CreateTexture2D(_gpu.Device, ref desc, IntPtr.Zero, out var texture));
        return texture;
    }

    private void OnClosed(GraphicsCaptureItem item, object _) => _lost(null);

    private void OnFrame(Direct3D11CaptureFramePool pool, object _)
    {
        try
        {
            lock (_gpu.Gate)
            {
                if (_closed) return;
                using var frame = pool.TryGetNextFrame();
                if (frame is null) return;
                if (frame.ContentSize.Width != _item.Size.Width || frame.ContentSize.Height != _item.Size.Height
                    || frame.ContentSize.Width != Screen.Bounds.Width || frame.ContentSize.Height != Screen.Bounds.Height) { _lost(null); return; }
                var texture = GpuCapture.TextureOf(frame.Surface);
                try
                {
                    var all = new Native.D3D11_BOX { Right = (uint)frame.ContentSize.Width, Bottom = (uint)frame.ContentSize.Height, Back = 1 };
                    _gpu.Copy(_gpu.Context, _whole, 0, 0, 0, 0, texture, 0, ref all);
                }
                finally { Marshal.Release(texture); }
                Interlocked.Increment(ref _pictures);
            }
            _arrived();
        }
        catch (Exception ex) { _lost(ex); }
    }

    /// <summary>The part of a square that lies on a screen of this size; empty when none of it does.</summary>
    internal static Int32Rect OnScreen(Int32Rect area, int width, int height)
    {
        int left = Math.Max(0, area.X), top = Math.Max(0, area.Y), right = Math.Min(width, area.X + area.Width), bottom = Math.Min(height, area.Y + area.Height);
        return right <= left || bottom <= top ? Int32Rect.Empty : new(left, top, right - left, bottom - top);
    }

    /// <summary>Have the card copy <paramref name="area"/> (in the screen's own pixels; it may hang over the edge).</summary>
    internal void Ask(Int32Rect area)
    {
        if (area.Width > _side || area.Height > _side) throw new ArgumentOutOfRangeException(nameof(area));
        lock (_gpu.Gate)
        {
            if (_closed) return;
            _asked = area; _asking = true;
            var part = OnScreen(area, Screen.Bounds.Width, Screen.Bounds.Height);
            if (part.IsEmpty) return;
            var box = new Native.D3D11_BOX { Left = (uint)part.X, Top = (uint)part.Y, Right = (uint)(part.X + part.Width), Bottom = (uint)(part.Y + part.Height), Back = 1 };
            _gpu.Copy(_gpu.Context, _small, 0, (uint)(part.X - area.X), (uint)(part.Y - area.Y), 0, _whole, 0, ref box);
        }
    }

    /// <summary>
    /// The square asked for, as rows of <c>area.Width</c> pixels, black where there is no screen. False while the card
    /// is still copying: nothing here waits for it.
    /// </summary>
    internal bool TryTake(byte[] into)
    {
        lock (_gpu.Gate)
        {
            if (_closed || !_asking) return false;
            var part = OnScreen(_asked, Screen.Bounds.Width, Screen.Bounds.Height);
            var row = _asked.Width * 4;
            if (part.IsEmpty) Array.Clear(into, 0, row * _asked.Height);
            else
            {
                var hr = _gpu.Map(_gpu.Context, _small, 0, Native.D3D11_MAP_READ, Native.D3D11_MAP_FLAG_DO_NOT_WAIT, out var mapped);
                if (hr == Native.DXGI_ERROR_WAS_STILL_DRAWING) return false;
                Marshal.ThrowExceptionForHR(hr);
                try
                {
                    if (part.Width != _asked.Width || part.Height != _asked.Height) Array.Clear(into, 0, row * _asked.Height);
                    int x = part.X - _asked.X, y = part.Y - _asked.Y;
                    for (var i = 0; i < part.Height; i++)
                        Marshal.Copy(mapped.pData + (y + i) * (int)mapped.RowPitch + x * 4, into, (y + i) * row + x * 4, part.Width * 4);
                }
                finally { _gpu.Unmap(_gpu.Context, _small, 0); }
            }
            _asking = false;
            return true;
        }
    }

    public void Dispose()
    {
        lock (_gpu.Gate)
        {
            if (_closed) return;
            _closed = true;
        }
        if (_pool is not null) _pool.FrameArrived -= OnFrame;
        if (_item is not null) _item.Closed -= OnClosed;
        try { _session?.Dispose(); _pool?.Dispose(); }
        catch (Exception ex) { Core.Log.WarnOnce("Closing the lens's picture of the screen", ex); }
        lock (_gpu.Gate)
        {
            if (_small != IntPtr.Zero) { Marshal.Release(_small); _small = IntPtr.Zero; }
            if (_whole != IntPtr.Zero) { Marshal.Release(_whole); _whole = IntPtr.Zero; }
        }
        _gpu.Dispose();
    }
}
