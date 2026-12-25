using System.Runtime.InteropServices;

namespace WinOrbit.Interop;

/// <summary>
/// The Direct3D 11, DXGI and DirectComposition calls behind <c>Services/GlassPlates.cs</c>. None of them has a .NET
/// wrapper, so each is called by its place in its interface's table; the places are from the Windows SDK's headers.
/// All of it is in every Windows 10 and 11 and needs no package identity or extra rights.
/// </summary>
internal static unsafe class Direct3D
{
    private static readonly Guid IDXGIFactory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
    private static readonly Guid IDCompositionDevice = new("c37ea93a-e7aa-450d-b16f-9746cb0407f3");

    private const uint DefaultUsage = 0, ConstantBuffer = 0x4, TriangleStrip = 5, RenderTargetOutput = 0x20, FlipSequential = 3, Premultiplied = 1;
    private const uint LinearFilter = 0x15, Clamp = 3, NeverCompare = 1, One = 2, InvSrcAlpha = 6, Add = 1, AllColours = 0xF;

    [StructLayout(LayoutKind.Sequential)]
    private struct SwapChainDesc { public uint Width, Height, Format, Stereo, SampleCount, SampleQuality, BufferUsage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags; }
    [StructLayout(LayoutKind.Sequential)]
    private struct SamplerDesc { public uint Filter, AddressU, AddressV, AddressW; public float MipLodBias; public uint MaxAnisotropy, Comparison; public float B0, B1, B2, B3, MinLod, MaxLod; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BufferDesc { public uint ByteWidth, Usage, BindFlags, CpuAccess, Misc, Stride; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Viewport { public float X, Y, Width, Height, MinDepth, MaxDepth; }

    private static void* Slot(IntPtr com, int slot) => (*(void***)com)[slot];

    private static IntPtr Got(int hr, IntPtr com) { Marshal.ThrowExceptionForHR(hr); return com; }

    /// <summary>Lets a COM object go and clears the variable.</summary>
    public static void Release(ref IntPtr com)
    {
        var was = com;
        com = IntPtr.Zero;
        if (was != IntPtr.Zero) Marshal.Release(was);
    }

    // ----- making things (ID3D11Device) -----

    public static IntPtr VertexShader(IntPtr device, byte[] code) => Shader(device, 12, code);
    public static IntPtr PixelShader(IntPtr device, byte[] code) => Shader(device, 15, code);

    private static IntPtr Shader(IntPtr device, int slot, byte[] code)
    {
        IntPtr made;
        fixed (byte* p = code)
            return Got(((delegate* unmanaged[Stdcall]<IntPtr, void*, nuint, IntPtr, IntPtr*, int>)Slot(device, slot))(device, p, (nuint)code.Length, IntPtr.Zero, &made), made);
    }

    /// <summary>A buffer for a shader's constants; its size must be a multiple of 16.</summary>
    public static IntPtr Constants(IntPtr device, int bytes)
    {
        var desc = new BufferDesc { ByteWidth = (uint)bytes, Usage = DefaultUsage, BindFlags = ConstantBuffer };
        IntPtr made;
        return Got(((delegate* unmanaged[Stdcall]<IntPtr, BufferDesc*, void*, IntPtr*, int>)Slot(device, 3))(device, &desc, null, &made), made);
    }

    /// <summary>Smooth scaling; beyond the picture's edge its edge goes on.</summary>
    public static IntPtr SmoothSampler(IntPtr device)
    {
        var desc = new SamplerDesc { Filter = LinearFilter, AddressU = Clamp, AddressV = Clamp, AddressW = Clamp, MaxAnisotropy = 1, Comparison = NeverCompare, MaxLod = float.MaxValue };
        IntPtr made;
        return Got(((delegate* unmanaged[Stdcall]<IntPtr, SamplerDesc*, IntPtr*, int>)Slot(device, 23))(device, &desc, &made), made);
    }

    /// <summary>Premultiplied colours laid over what is there.</summary>
    public static IntPtr OverBlend(IntPtr device)
    {
        // D3D11_BLEND_DESC: two switches, then eight targets of eight numbers each. Only the first target is used.
        var desc = stackalloc uint[2 + 8 * 8];
        new Span<uint>(desc, 2 + 8 * 8).Clear();
        uint* target = desc + 2;
        target[0] = 1; target[1] = One; target[2] = InvSrcAlpha; target[3] = Add; target[4] = One; target[5] = InvSrcAlpha; target[6] = Add; target[7] = AllColours;
        IntPtr made;
        return Got(((delegate* unmanaged[Stdcall]<IntPtr, uint*, IntPtr*, int>)Slot(device, 20))(device, desc, &made), made);
    }

    public static IntPtr TargetView(IntPtr device, IntPtr texture)
    {
        IntPtr made;
        return Got(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Slot(device, 9))(device, texture, IntPtr.Zero, &made), made);
    }

    // ----- drawing (ID3D11DeviceContext) -----

    public static void Update(IntPtr context, IntPtr resource, void* data, int rowPitch) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void*, void*, uint, uint, void>)Slot(context, 48))(context, resource, 0, null, data, (uint)rowPitch, 0);

    /// <summary>Everything a plate needs that is the same for all of them.</summary>
    public static void Prepare(IntPtr context, IntPtr vertexShader, IntPtr constants, IntPtr picture, IntPtr sampler, IntPtr blend)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, void>)Slot(context, 24))(context, TriangleStrip);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Slot(context, 17))(context, IntPtr.Zero);   // no vertices: the shader makes the corners
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, uint, void>)Slot(context, 11))(context, vertexShader, null, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Slot(context, 7))(context, 0, 1, &constants);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Slot(context, 16))(context, 0, 1, &constants);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Slot(context, 8))(context, 0, 1, &picture);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Slot(context, 10))(context, 0, 1, &sampler);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, uint, void>)Slot(context, 35))(context, blend, null, uint.MaxValue);
    }

    /// <summary>Draw into this window's picture from here on, starting from nothing (fully see-through).</summary>
    public static void Into(IntPtr context, IntPtr target, int width, int height)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Slot(context, 33))(context, 1, &target, IntPtr.Zero);
        var view = new Viewport { Width = width, Height = height, MaxDepth = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>)Slot(context, 44))(context, 1, &view);
        var nothing = stackalloc float[4] { 0, 0, 0, 0 };
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, void>)Slot(context, 50))(context, target, nothing);
    }

    public static void Quad(IntPtr context, IntPtr pixelShader)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, uint, void>)Slot(context, 9))(context, pixelShader, null, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, void>)Slot(context, 13))(context, 4, 0);
    }

    /// <summary>Forget what is set, so that nothing keeps a picture or a window's buffer in use.</summary>
    public static void Clear(IntPtr context) => ((delegate* unmanaged[Stdcall]<IntPtr, void>)Slot(context, 110))(context);

    // ----- a window's picture (DXGI) -----

    /// <summary>Two buffers with see-through pixels, for DirectComposition to show.</summary>
    public static IntPtr SwapChain(IntPtr device, int width, int height)
    {
        IntPtr dxgi, adapter = IntPtr.Zero, factory = IntPtr.Zero;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in Native.IID_IDXGIDevice, out dxgi));
        try
        {
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(dxgi, 7))(dxgi, &adapter));
            var iid = IDXGIFactory2;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Slot(adapter, 6))(adapter, &iid, &factory));
            var desc = new SwapChainDesc
            {
                Width = (uint)width, Height = (uint)height, Format = Native.DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1,
                BufferUsage = RenderTargetOutput, BufferCount = 2, SwapEffect = FlipSequential, AlphaMode = Premultiplied
            };
            IntPtr chain;
            return Got(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, SwapChainDesc*, IntPtr, IntPtr*, int>)Slot(factory, 24))(factory, device, &desc, IntPtr.Zero, &chain), chain);
        }
        finally { Release(ref factory); Release(ref adapter); Release(ref dxgi); }
    }

    public static IntPtr BackBuffer(IntPtr chain)
    {
        var iid = Native.IID_ID3D11Texture2D;
        IntPtr made;
        return Got(((delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, IntPtr*, int>)Slot(chain, 9))(chain, 0, &iid, &made), made);
    }

    /// <summary>Every view of the old buffers must be let go first.</summary>
    public static void Resize(IntPtr chain, int width, int height) =>
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, uint, int>)Slot(chain, 13))(chain, 0, (uint)width, (uint)height, 0, 0));

    /// <summary>Show what was drawn at the next round of Windows putting the screen together; it doesn't wait for that.</summary>
    public static int Present(IntPtr chain) => ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Slot(chain, 8))(chain, 0, 0);

    // ----- putting it in a window (DirectComposition) -----

    public static IntPtr Composition(IntPtr device)
    {
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in Native.IID_IDXGIDevice, out var dxgi));
        try
        {
            var iid = IDCompositionDevice;
            return Got(Native.DCompositionCreateDevice(dxgi, ref iid, out var made), made);
        }
        finally { Marshal.Release(dxgi); }
    }

    /// <summary>Make <paramref name="chain"/> what <paramref name="hwnd"/> shows. The window must be of this process.</summary>
    public static void Attach(IntPtr composition, IntPtr hwnd, IntPtr chain, out IntPtr target, out IntPtr visual)
    {
        IntPtr t, v = IntPtr.Zero;
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)Slot(composition, 6))(composition, hwnd, 1, &t));
        target = t;
        visual = Got(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(composition, 7))(composition, &v), v);
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(v, 15))(v, chain));
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(t, 3))(t, v));
        Commit(composition);
    }

    public static void Commit(IntPtr composition) =>
        Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(composition, 3))(composition));
}
