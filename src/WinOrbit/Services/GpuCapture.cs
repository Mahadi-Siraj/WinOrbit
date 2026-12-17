using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using WinOrbit.Interop;

namespace WinOrbit.Services;

/// <summary>One Direct3D 11 device. Its context is used under <see cref="Gate"/>. Used by live glass and the screen recorder.</summary>
internal sealed class Gpu : IDisposable
{
    public readonly object Gate = new();
    public IntPtr Device, Context;
    public IDirect3DDevice WinRt = null!;
    public Native.D3DCreateTexture2D CreateTexture2D = null!;
    public Native.D3DCreateShaderResourceView CreateView = null!;
    public Native.D3DCopySubresourceRegion Copy = null!;
    public Native.D3DGenerateMips GenerateMips = null!;
    public Native.D3DMap Map = null!;
    public Native.D3DUnmap Unmap = null!;

    public static Gpu Create()
    {
        var hr = Native.D3D11CreateDevice(IntPtr.Zero, Native.D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, Native.D3D11_CREATE_DEVICE_BGRA_SUPPORT, IntPtr.Zero, 0, Native.D3D11_SDK_VERSION, out var device, out _, out var context);
        Marshal.ThrowExceptionForHR(hr);
        var gpu = new Gpu { Device = device, Context = context };
        try
        {
            var mt = Native.IID_ID3D10Multithread;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(context, in mt, out var multithread));
            try { Native.ComSlot<Native.D3DSetMultithreadProtected>(multithread, 5)(multithread, 1); }
            finally { Marshal.Release(multithread); }
            var iid = Native.IID_IDXGIDevice;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in iid, out var dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(Native.CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var inspectable));
                gpu.WinRt = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
                Marshal.Release(inspectable);
            }
            finally { Marshal.Release(dxgi); }
            gpu.CreateTexture2D = Native.ComSlot<Native.D3DCreateTexture2D>(device, 5);
            gpu.CreateView = Native.ComSlot<Native.D3DCreateShaderResourceView>(device, 7);
            gpu.Map = Native.ComSlot<Native.D3DMap>(context, 14);
            gpu.Unmap = Native.ComSlot<Native.D3DUnmap>(context, 15);
            gpu.Copy = Native.ComSlot<Native.D3DCopySubresourceRegion>(context, 46);
            gpu.GenerateMips = Native.ComSlot<Native.D3DGenerateMips>(context, 54);
            return gpu;
        }
        catch { gpu.Dispose(); throw; }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            (WinRt as IDisposable)?.Dispose();
            if (Context != IntPtr.Zero) { Marshal.Release(Context); Context = IntPtr.Zero; }
            if (Device != IntPtr.Zero) { Marshal.Release(Device); Device = IntPtr.Zero; }
        }
    }
}

/// <summary>The bits of Windows.Graphics.Capture that need classic COM interop: capture items, the border, raw textures.</summary>
internal static class GpuCapture
{
    /// <summary>A capture item for a whole monitor.</summary>
    public static GraphicsCaptureItem ForMonitor(IntPtr monitor)
    {
        const string name = "Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(Native.WindowsCreateString(name, name.Length, out var hstring));
        IntPtr interop;
        try
        {
            var iid = Native.IID_IGraphicsCaptureItemInterop;
            Marshal.ThrowExceptionForHR(Native.RoGetActivationFactory(hstring, ref iid, out interop));
        }
        finally { Native.WindowsDeleteString(hstring); }
        try
        {
            var item = Native.IID_IGraphicsCaptureItem;
            Marshal.ThrowExceptionForHR(Native.ComSlot<Native.CaptureItemForMonitor>(interop, 4)(interop, monitor, ref item, out var abi));
            try { return GraphicsCaptureItem.FromAbi(abi); }
            finally { Marshal.Release(abi); }
        }
        finally { Marshal.Release(interop); }
    }

    /// <summary>Windows 11 lets a capture run without the yellow frame round the screen; Windows 10 throws.</summary>
    public static void NoBorder(GraphicsCaptureSession session)
    {
        if (!TryNoBorder(session))
            throw new NotSupportedException("Needs Windows 11: this version of Windows marks a captured screen with a yellow frame.");
    }

    /// <summary>Turn the yellow capture frame off where Windows allows it; false where it can't (Windows 10).</summary>
    public static bool TryNoBorder(GraphicsCaptureSession session)
    {
        var iid = Native.IID_IGraphicsCaptureSession3;
        var abi = ((WinRT.IWinRTObject)session).NativeObject.ThisPtr;
        if (Marshal.QueryInterface(abi, in iid, out var s3) != 0 || s3 == IntPtr.Zero) return false;
        try { return Native.ComSlot<Native.WinRtPutBool>(s3, 7)(s3, 0) == 0; }
        finally { Marshal.Release(s3); }
    }

    private static Native.DxgiGetInterface? _getInterface;
    private static IntPtr _getInterfaceFn;

    /// <summary>The ID3D11Texture2D behind a captured frame's surface. The caller releases it.</summary>
    public static IntPtr TextureOf(IDirect3DSurface surface)
    {
        var abi = ((WinRT.IWinRTObject)surface).NativeObject.ThisPtr;
        var iid = Native.IID_IDirect3DDxgiInterfaceAccess;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(abi, in iid, out var access));
        try
        {
            var fn = Marshal.ReadIntPtr(Marshal.ReadIntPtr(access), 3 * IntPtr.Size);
            if (fn != _getInterfaceFn) { _getInterface = Marshal.GetDelegateForFunctionPointer<Native.DxgiGetInterface>(fn); _getInterfaceFn = fn; }
            var tex = Native.IID_ID3D11Texture2D;
            Marshal.ThrowExceptionForHR(_getInterface!(access, ref tex, out var texture));
            return texture;
        }
        finally { Marshal.Release(access); }
    }

    /// <summary>A texture of ours as a WinRT surface (for a MediaStreamSample). The surface holds its own reference to the texture.</summary>
    public static IDirect3DSurface SurfaceOf(IntPtr texture)
    {
        var iid = Native.IID_IDXGISurface;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(texture, in iid, out var dxgi));
        try
        {
            Marshal.ThrowExceptionForHR(Native.CreateDirect3D11SurfaceFromDXGISurface(dxgi, out var inspectable));
            try { return WinRT.MarshalInterface<IDirect3DSurface>.FromAbi(inspectable); }
            finally { Marshal.Release(inspectable); }
        }
        finally { Marshal.Release(dxgi); }
    }
}
