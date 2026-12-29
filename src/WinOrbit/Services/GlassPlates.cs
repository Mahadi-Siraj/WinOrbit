using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using WinOrbit.Core;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>
/// What a plate's shaders need to draw one glass: the constants of Design/Shaders/GlassPlate.fx, in its order.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PlateLook
{
    /// <summary>The glass in its window, and the part of the screen's picture behind it: left, top, width, height as fractions.</summary>
    public Vector4 Place, View;
    /// <summary>The same as the lens effects' constants (LiquidLensEffect, LiquidGlassEffect).</summary>
    public Vector4 Shape, Radii, Light, Lens, Pad;

    /// <summary>The part of the screen's picture it reads.</summary>
    internal readonly Rect Seen => new(View.X, View.Y, Math.Max(0, View.Z), Math.Max(0, View.W));

    internal static Vector4 Of(Rect r) => new((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);
    internal static Vector4 Of(System.Windows.Media.Media3D.Point4D p) => new((float)p.X, (float)p.Y, (float)p.Z, (float)p.W);
}

/// <summary>
/// Live glass at rest, drawn by the graphics card alone.
///
/// WPF redraws a whole see-through window whenever one pixel of it changes, and all windows share one drawing thread. With
/// a moving picture behind a dozen widgets and the island that was a dozen whole windows for every picture, too much for
/// 60 a second, and every animation waited in the same queue. So while a glass stays where it is, its backdrop is drawn
/// into a thin sheet of its own right under WinOrbit's window (a plate): the feed's thread uploads the new picture, runs
/// the lens and shows it, and WPF, which only draws what is on top, has nothing to do. While a glass moves, grows or fades,
/// WPF draws the backdrop as before, because only then do the two have to match to the pixel in every frame
/// (Design/GlassSurface.Rest.cs decides when to change over).
///
/// A plate is an ordinary window without content of its own that clicks fall through; it follows its window in place,
/// size, order and visibility, and is in or out of captures together with it. If any of it isn't available, live glass goes
/// on as before, drawn by WPF.
/// </summary>
internal sealed unsafe class GlassPlates : IDisposable
{
    private readonly Gpu _gpu;
    private IntPtr _composition, _corners, _liquid, _curved, _constants, _sampler, _blend;
    private readonly Dictionary<string, Picture> _pictures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<IntPtr, Sheet> _sheets = new();
    private bool _closed;

    /// <summary>One glass on a sheet.</summary>
    private sealed class Plate(object glass)
    {
        public readonly object Glass = glass;
        public PlateLook Look;
        public bool Liquid;
    }

    /// <summary>One screen's blurred picture on the graphics card.</summary>
    private sealed class Picture { public IntPtr Texture, View; public int Width, Height; public byte[] Pixels = []; }

    private readonly Action<Exception> _failed;
    private readonly object _showing = new();
    private int _drawQueued;

    /// <param name="failed">Told, on any thread, when drawing broke down: nothing more is shown from then on.</param>
    public GlassPlates(Gpu gpu, Action<Exception> failed)
    {
        _gpu = gpu;
        _failed = failed;
        lock (gpu.Gate)
        {
            try
            {
                var d = gpu.Device;
                _composition = Direct3D.Composition(d);
                _corners = Direct3D.VertexShader(d, Code("Corners"));
                _liquid = Direct3D.PixelShader(d, Code("Liquid"));
                _curved = Direct3D.PixelShader(d, Code("Curved"));
                _constants = Direct3D.Constants(d, sizeof(PlateLook));
                _sampler = Direct3D.SmoothSampler(d);
                _blend = Direct3D.OverBlend(d);
            }
            catch { Free(); throw; }
        }
    }

    private static byte[] Code(string name)
    {
        using var s = Application.GetResourceStream(new Uri($"pack://application:,,,/WinOrbit;component/Design/Shaders/GlassPlate{name}.cso")).Stream;
        var code = new byte[s.Length];
        s.ReadExactly(code);
        return code;
    }

    // ----- from the UI thread -----

    /// <summary>
    /// Put <paramref name="glass"/> on the sheet under <paramref name="host"/>, or change how it looks there: drawn right
    /// away with <paramref name="now"/>, else in a moment and on another thread. False when it couldn't be drawn (there is
    /// no picture of that screen yet).
    /// </summary>
    public bool Set(object glass, IntPtr host, string device, in PlateLook look, bool liquid, bool inCaptures, bool now)
    {
        lock (_gpu.Gate) if (_closed || !_pictures.ContainsKey(device)) return false;   // before it is on the sheet, where nobody would take it off again
        if (!_sheets.TryGetValue(host, out var sheet))
        {
            sheet = new Sheet(this, host, inCaptures);
            lock (_gpu.Gate) _sheets[host] = sheet;
        }
        lock (_gpu.Gate)
        {
            if (sheet.Plates.Find(p => ReferenceEquals(p.Glass, glass)) is not { } plate) sheet.Plates.Add(plate = new Plate(glass));
            plate.Look = look; plate.Liquid = liquid;
            sheet.Device = device;
            sheet.Changed = true;
        }
        sheet.Want();
        if (!now) { DrawSoon(); return true; }
        DrawChanged();
        lock (_gpu.Gate) return !_closed && !sheet.Changed;
    }

    private void DrawSoon()
    {
        if (Interlocked.Exchange(ref _drawQueued, 1) == 0) Task.Run(() => { Volatile.Write(ref _drawQueued, 0); DrawChanged(); });
    }

    /// <summary>Take <paramref name="glass"/> off its sheet; a sheet with nothing left on it goes with it.</summary>
    public void Remove(object glass)
    {
        foreach (var (host, sheet) in _sheets)
        {
            bool empty;
            lock (_gpu.Gate)
            {
                if (sheet.Plates.RemoveAll(p => ReferenceEquals(p.Glass, glass)) == 0) continue;
                empty = sheet.Plates.Count == 0;
                sheet.Changed = true;
            }
            if (empty) sheet.Hide();   // the window stays for the next time: it costs nothing while hidden
            DrawSoon();                // emptied too, or the next time would begin with a glimpse of this one
            return;
        }
    }

    /// <summary>The window closed.</summary>
    public void Forget(IntPtr host)
    {
        Sheet? sheet;
        lock (_gpu.Gate) _sheets.Remove(host, out sheet);
        sheet?.Dispose();
    }

    /// <summary>A window covers this one entirely, or no longer does. Covered, nothing is drawn; after that it is, right away.</summary>
    public void Cover(IntPtr host, bool covered)
    {
        lock (_gpu.Gate)
        {
            if (!_sheets.TryGetValue(host, out var sheet)) return;
            sheet.Covered = covered;
            if (covered) return;
            sheet.Changed = true;
        }
        DrawSoon();
    }

    /// <summary>Whether <paramref name="any"/> holds for a part of a screen's picture that glass on a sheet shows. Under the gate.</summary>
    public bool Reads(string device, int w, int h, Func<Int32Rect, bool> any)
    {
        lock (_gpu.Gate)
            foreach (var sheet in _sheets.Values)
                if (!sheet.Covered && string.Equals(sheet.Device, device, StringComparison.OrdinalIgnoreCase))
                    foreach (var plate in sheet.Plates)
                        if (any(LiveGlass.Area(plate.Look.Seen, w, h))) return true;
        return false;
    }

    /// <summary>In or out of captures, together with the window. False when Windows refuses.</summary>
    public bool InCaptures(IntPtr host, bool shown) => !_sheets.TryGetValue(host, out var sheet) || sheet.InCaptures(shown);

    /// <summary>The lower of the two windows, for something that belongs behind the glass.</summary>
    public IntPtr LowestOf(IntPtr host) => _sheets.TryGetValue(host, out var sheet) && sheet.Shown ? sheet.Handle : host;

    // ----- drawing, on any thread -----

    /// <summary>
    /// A new picture of a screen: every sheet there on which something changed is drawn again. The gate is let go between
    /// sheets, so that the UI thread never waits for more than one.
    /// </summary>
    public void Show(string device, byte[] px, int w, int h)
    {
        try
        {
            lock (_showing)
            {
                Picture? pic;
                var whole = false;
                var redraw = new List<Sheet>();
                lock (_gpu.Gate)
                {
                    if (_closed) return;
                    if (!_pictures.TryGetValue(device, out pic) || pic.Width != w || pic.Height != h)
                    {
                        if (pic is not null) Free(pic);
                        _pictures[device] = pic = Make(w, h);
                        whole = true;
                    }
                    fixed (byte* p = px) Direct3D.Update(_gpu.Context, pic.Texture, p, w * 4);
                    foreach (var sheet in _sheets.Values)
                        if (sheet.Plates.Count > 0 && !sheet.Covered && string.Equals(sheet.Device, device, StringComparison.OrdinalIgnoreCase)
                            && (whole || sheet.Changed || sheet.Plates.Exists(p => !LiveGlass.Same(px, pic.Pixels, w, LiveGlass.Area(p.Look.Seen, w, h)))))
                            redraw.Add(sheet);
                }
                Buffer.BlockCopy(px, 0, pic.Pixels, 0, w * h * 4);
                foreach (var sheet in redraw)
                    lock (_gpu.Gate)
                    {
                        if (_closed) return;
                        if (string.Equals(sheet.Device, device, StringComparison.OrdinalIgnoreCase)) Draw(sheet, pic);   // not if it went to another screen meanwhile
                    }
            }
        }
        catch (Exception ex) { Fail(ex); }
    }

    /// <summary>Draw the sheets whose glass changed since.</summary>
    private void DrawChanged()
    {
        try
        {
            lock (_gpu.Gate)
            {
                if (_closed) return;
                foreach (var sheet in _sheets.Values)
                    if (sheet.Changed && _pictures.TryGetValue(sheet.Device, out var pic)) Draw(sheet, pic);
            }
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Fail(Exception ex)
    {
        lock (_gpu.Gate) { if (_closed) return; _closed = true; }
        _failed(ex);
    }

    private void Draw(Sheet sheet, Picture pic)
    {
        if (sheet.Plates.Count == 0 && sheet.Chain == IntPtr.Zero) { sheet.Changed = false; return; }
        if (!sheet.Ready(_gpu.Device, _gpu.Context, _composition)) return;
        sheet.Changed = false;
        Direct3D.Prepare(_gpu.Context, _corners, _constants, pic.View, _sampler, _blend);
        Direct3D.Into(_gpu.Context, sheet.Target, sheet.Width, sheet.Height);
        foreach (var plate in sheet.Plates)
        {
            var look = plate.Look;
            Direct3D.Update(_gpu.Context, _constants, &look, 0);
            Direct3D.Quad(_gpu.Context, plate.Liquid ? _liquid : _curved);
        }
        Marshal.ThrowExceptionForHR(Direct3D.Present(sheet.Chain));
        Direct3D.Clear(_gpu.Context);   // showing it unbinds the buffer anyway, and the picture must not stay in use
    }

    private Picture Make(int w, int h)
    {
        var pic = new Picture { Width = w, Height = h, Pixels = new byte[w * h * 4] };
        var desc = new Native.D3D11_TEXTURE2D_DESC
        {
            Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = Native.DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1,
            Usage = Native.D3D11_USAGE_DEFAULT, BindFlags = Native.D3D11_BIND_SHADER_RESOURCE
        };
        Marshal.ThrowExceptionForHR(_gpu.CreateTexture2D(_gpu.Device, ref desc, IntPtr.Zero, out pic.Texture));
        Marshal.ThrowExceptionForHR(_gpu.CreateView(_gpu.Device, pic.Texture, IntPtr.Zero, out pic.View));
        return pic;
    }

    private static void Free(Picture pic) { Direct3D.Release(ref pic.View); Direct3D.Release(ref pic.Texture); }

    private void Free()
    {
        Direct3D.Release(ref _blend); Direct3D.Release(ref _sampler); Direct3D.Release(ref _constants);
        Direct3D.Release(ref _curved); Direct3D.Release(ref _liquid); Direct3D.Release(ref _corners); Direct3D.Release(ref _composition);
    }

    /// <summary>On the UI thread, which made the sheets' windows.</summary>
    public void Dispose()
    {
        lock (_gpu.Gate) _closed = true;
        foreach (var sheet in _sheets.Values) sheet.Dispose();
        lock (_gpu.Gate)
        {
            foreach (var pic in _pictures.Values) Free(pic);
            _pictures.Clear(); _sheets.Clear();
            Free();
        }
    }

    // ------------------------------------------------------------------ the window under a window

    private sealed class Sheet : System.Windows.Forms.NativeWindow, IDisposable
    {
        private const int WmWindowPosChanged = 0x0047, WmNcHitTest = 0x0084, WsPopup = unchecked((int)0x80000000), WsExTopmost = 0x8, Transparent = -1;
        private const uint SwpShow = 0x40, SwpHide = 0x80, SwpNoOwnerZ = 0x200;

        private readonly GlassPlates _owner;
        private readonly IntPtr _host;
        private readonly System.Windows.Interop.HwndSource? _source;
        private IntPtr _target, _visual;
        private bool _shown, _wanted;

        // Under the gate:
        public readonly List<Plate> Plates = new();
        public string Device = "";
        public bool Changed, Covered;
        public IntPtr Chain, Target;
        public int Width, Height;          // what the buffers have
        private int _wide, _tall;          // what the window has

        public Sheet(GlassPlates owner, IntPtr host, bool inCaptures)
        {
            _owner = owner; _host = host;
            CreateHandle(new System.Windows.Forms.CreateParams
            {
                Caption = "", Style = WsPopup, X = -32000, Y = -32000, Width = 1, Height = 1,
                ExStyle = Native.WS_EX_NOREDIRECTIONBITMAP | Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE
            });
            if (!InCaptures(inCaptures))
            {
                DestroyHandle();
                throw new NotSupportedException("The sheet under a window can't be kept out of captures.");
            }
            _source = System.Windows.Interop.HwndSource.FromHwnd(host);
            _source?.AddHook(OnHost);
        }

        public bool Shown => _shown;

        public bool InCaptures(bool shown) => Native.SetWindowDisplayAffinity(Handle, shown ? Native.WDA_NONE : Native.WDA_EXCLUDEFROMCAPTURE);

        public void Hide() { _wanted = false; Follow(); }

        private IntPtr OnHost(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == WmWindowPosChanged) Follow();
            return IntPtr.Zero;
        }

        /// <summary>Be where the window is, right under it, and gone when it is.</summary>
        private void Follow()
        {
            if (Handle == IntPtr.Zero) return;
            var show = _wanted && Native.IsWindowVisible(_host) && !Native.IsIconic(_host);
            if (!show)
            {
                if (!_shown) return;
                _shown = false;
                Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | SwpHide);
                return;
            }
            if (!Native.GetWindowRect(_host, out var r) || r.Width < 1 || r.Height < 1) return;
            // A window can't be put under one of the other kind (always on top or not), so it becomes of that kind first.
            var top = OnTop(_host);
            if (top != OnTop(Handle)) Native.SetWindowPos(Handle, top ? Native.HWND_TOPMOST : Native.HWND_NOTOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
            Native.SetWindowPos(Handle, _host, r.Left, r.Top, r.Width, r.Height, Native.SWP_NOACTIVATE | SwpNoOwnerZ | SwpShow);
            _shown = true;
            if (r.Width == _wide && r.Height == _tall) return;
            lock (_owner._gpu.Gate) { _wide = r.Width; _tall = r.Height; Changed = true; }
        }

        private static bool OnTop(IntPtr hwnd) => (Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64() & WsExTopmost) != 0;

        /// <summary>Show it again after <see cref="Hide"/>.</summary>
        public void Want() { if (_wanted) return; _wanted = true; Follow(); }

        /// <summary>Has buffers of the window's size, shown in the window. Under the gate.</summary>
        public bool Ready(IntPtr device, IntPtr context, IntPtr composition)
        {
            if (_wide < 1 || _tall < 1 || Handle == IntPtr.Zero) return false;
            if (Chain != IntPtr.Zero && Width == _wide && Height == _tall) return true;
            if (Chain == IntPtr.Zero)
            {
                Chain = Direct3D.SwapChain(device, _wide, _tall);
                Direct3D.Attach(composition, Handle, Chain, out _target, out _visual);
            }
            else
            {
                Direct3D.Release(ref Target);
                Direct3D.Clear(context);
                Direct3D.Resize(Chain, _wide, _tall);
            }
            Width = _wide; Height = _tall;
            var buffer = Direct3D.BackBuffer(Chain);
            try { Target = Direct3D.TargetView(device, buffer); }
            finally { Marshal.Release(buffer); }
            return true;
        }

        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == WmNcHitTest) { m.Result = Transparent; return; }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            _source?.RemoveHook(OnHost);
            lock (_owner._gpu.Gate)
            {
                Plates.Clear();
                Direct3D.Release(ref Target); Direct3D.Release(ref _visual); Direct3D.Release(ref _target); Direct3D.Release(ref Chain);
            }
            DestroyHandle();
        }
    }
}
