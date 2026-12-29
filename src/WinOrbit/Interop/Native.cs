using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinOrbit.Interop;

/// <summary>
/// Every native function WinOrbit calls, in one auditable place, grouped by the Windows DLL it lives in. All of them
/// act on WinOrbit's own windows or read public system state; nothing here injects into, patches or hooks another
/// process. The calls use [LibraryImport], so their marshalling code is generated at compile time (no runtime
/// marshalling stubs) and every string is passed as UTF-16 to the Windows "W" function, named explicitly.
/// Functions that take a callback have a small wrapper that passes the delegate as a function pointer; whoever
/// registers a callback must keep the delegate alive for as long as Windows may call it.
/// </summary>
public static partial class Native
{
    private const string User32 = "user32.dll", Kernel32 = "kernel32.dll", Gdi32 = "gdi32.dll", Shell32 = "shell32.dll",
        Dwmapi = "dwmapi.dll", Advapi32 = "advapi32.dll", Combase = "combase.dll", Powrprof = "powrprof.dll";

    // ======================================================================================== structs

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    // Fixed-size UTF-16 text inside a struct (WCHAR name[32] and so on), held as 16-bit units so the structs stay
    // blittable and are passed to Windows as they are; the string properties read and write them.
    [InlineArray(32)] public struct Chars32 { private ushort _c; }
    [InlineArray(64)] public struct Chars64 { private ushort _c; }
    [InlineArray(80)] public struct Chars80 { private ushort _c; }
    [InlineArray(128)] public struct Chars128 { private ushort _c; }
    [InlineArray(256)] public struct Chars256 { private ushort _c; }
    [InlineArray(260)] public struct Chars260 { private ushort _c; }

    private static string Text(ReadOnlySpan<ushort> units)
    {
        var s = MemoryMarshal.Cast<ushort, char>(units);
        var end = s.IndexOf('\0');
        return new string(end < 0 ? s : s[..end]);
    }

    private static void SetText(Span<ushort> units, string? value)
    {
        var target = MemoryMarshal.Cast<ushort, char>(units);
        target.Clear();
        value ??= "";
        value.AsSpan(0, Math.Min(value.Length, target.Length - 1)).CopyTo(target);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        private Chars32 _device;
        public string szDevice { get => Text(_device); set => SetText(_device, value); }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FILETIME { public uint Low, High; public readonly ulong Value => ((ulong)High << 32) | Low; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID, uFlags, uCallbackMessage;
        public IntPtr hIcon;
        private Chars128 _tip;
        public uint dwState, dwStateMask;
        private Chars256 _info;
        public uint uVersion;
        private Chars64 _infoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
        public string szTip { get => Text(_tip); set => SetText(_tip, value); }
        public string szInfo { get => Text(_info); set => SetText(_info, value); }
        public string szInfoTitle { get => Text(_infoTitle); set => SetText(_infoTitle, value); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    public struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage, uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        private Chars260 _displayName;
        private Chars80 _typeName;
        public string szDisplayName { get => Text(_displayName); set => SetText(_displayName, value); }
        public string szTypeName { get => Text(_typeName); set => SetText(_typeName, value); }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        private Chars128 _description;
        public string szPhysicalMonitorDescription { get => Text(_description); set => SetText(_description, value); }
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    public struct PDH_FMT_COUNTERVALUE
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NvmlUtilization { public uint Gpu, Memory; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT { public POINT Pt; public int MouseData; public int Flags; public int Time; public IntPtr ExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct D3D11_TEXTURE2D_DESC { public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CPUAccessFlags, MiscFlags; }
    [StructLayout(LayoutKind.Sequential)]
    public struct D3D11_MAPPED_SUBRESOURCE { public IntPtr pData; public uint RowPitch, DepthPitch; }
    [StructLayout(LayoutKind.Sequential)]
    public struct D3D11_BOX { public uint Left, Top, Front, Right, Bottom, Back; }

    // Display adapters and the monitors plugged into them (read-only), so the render check can tell
    // "no monitor connected" (a switched-off DisplayPort screen) from a GPU that failed to present.
    [StructLayout(LayoutKind.Sequential)]
    public struct DISPLAY_DEVICE
    {
        public int cb;
        private Chars32 _name;
        private Chars128 _string;
        public int StateFlags;
        private Chars128 _id;
        private Chars128 _key;
        public string DeviceName { get => Text(_name); set => SetText(_name, value); }
        public string DeviceString { get => Text(_string); set => SetText(_string, value); }
        public string DeviceID { get => Text(_id); set => SetText(_id, value); }
        public string DeviceKey { get => Text(_key); set => SetText(_key, value); }
    }

    // Display paths (read-only). Some drivers list no monitors under the adapter in EnumDisplayDevices even while
    // one is plugged in and showing the desktop; the display configuration still has an active path to it.
    [StructLayout(LayoutKind.Sequential)]
    public struct DISPLAYCONFIG_PATH_INFO
    {
        public uint SourceAdapterLow; public int SourceAdapterHigh; public uint SourceId, SourceModeIndex, SourceStatus;
        public uint TargetAdapterLow; public int TargetAdapterHigh; public uint TargetId, TargetModeIndex;
        public int OutputTechnology, Rotation, Scaling;
        public uint RefreshNumerator, RefreshDenominator;
        public int ScanLineOrdering, TargetAvailable;
        public uint TargetStatus, Flags;
    }
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    public struct DISPLAYCONFIG_MODE_INFO { public int InfoType; }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    // ======================================================================================== constants

    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    public const int WS_SYSMENU = 0x00080000;
    public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_NOREDIRECTIONBITMAP = 0x200000;
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    public static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2), HWND_BOTTOM = new(1), HWND_BROADCAST = new(0xffff);

    public const int WM_HOTKEY = 0x0312, WM_SETTINGCHANGE = 0x001A, WM_DISPLAYCHANGE = 0x007E,
        WM_WINDOWPOSCHANGING = 0x0046, WM_MOUSEACTIVATE = 0x0021, WM_APP = 0x8000, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203,
        WM_RBUTTONUP = 0x0205, WM_CONTEXTMENU = 0x007B,
        WM_MOUSEHWHEEL = 0x020E;   // sideways scroll: a tilting mouse wheel or a two-finger swipe on a touchpad
    public const int MA_NOACTIVATE = 3;

    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_SYSTEMBACKDROP_TYPE = 38;
    public const int DWMSBT_MAINWINDOW = 2, DWMSBT_TRANSIENTWINDOW = 3;
    public const int DWMWCP_ROUND = 2;

    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003, EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_OUTOFCONTEXT = 0;

    public const uint SPI_SETDESKWALLPAPER = 0x0014, SPI_GETCLIENTAREAANIMATION = 0x1042, SPI_SETCLIENTAREAANIMATION = 0x1043,
        SPIF_UPDATEINIFILE = 1, SPIF_SENDCHANGE = 2;

    public const uint NIM_ADD = 0, NIM_DELETE = 2;
    public const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;

    public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

    public const uint ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    public const int ABS_AUTOHIDE = 1, ABS_ALWAYSONTOP = 2;

    public const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0, SHGFI_USEFILEATTRIBUTES = 0x10;
    public const uint SHERB_NOCONFIRMATION = 1;

    public const uint PDH_FMT_DOUBLE = 0x200, PDH_MORE_DATA = 0x800007D2;

    public const byte VK_MEDIA_NEXT_TRACK = 0xB0, VK_MEDIA_PREV_TRACK = 0xB1, VK_MEDIA_PLAY_PAUSE = 0xB3;
    public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_ESCAPE = 0x1B, VK_SNAPSHOT = 0x2C, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    // Low-level mouse hook (WH_MOUSE_LL). It runs in WinOrbit's own process (nothing is injected anywhere), and the
    // island installs it only while the pointer is over it, to catch the scroll wheel (see IslandWindow.Call.cs).
    public const int WH_MOUSE_LL = 14, WM_MOUSEWHEEL = 0x020A;

    public const uint WDA_NONE = 0, WDA_EXCLUDEFROMCAPTURE = 0x11;

    public const int D3D_DRIVER_TYPE_HARDWARE = 1;
    public const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20, D3D11_SDK_VERSION = 7;
    public const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;
    public const uint D3D11_USAGE_DEFAULT = 0, D3D11_USAGE_STAGING = 3;
    public const uint D3D11_BIND_SHADER_RESOURCE = 0x8, D3D11_BIND_RENDER_TARGET = 0x20, D3D11_CPU_ACCESS_READ = 0x20000, D3D11_RESOURCE_MISC_GENERATE_MIPS = 0x1;
    public const uint D3D11_MAP_READ = 1, D3D11_MAP_FLAG_DO_NOT_WAIT = 0x100000;
    public const int DXGI_ERROR_WAS_STILL_DRAWING = unchecked((int)0x887A000A);
    public static readonly Guid IID_IDXGIDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    /// <summary>ID3D10Multithread: screen capture uses the device from its own threads too, so the device must lock itself.</summary>
    public static readonly Guid IID_ID3D10Multithread = new("9b7e4e00-342c-4106-a19f-4f2704f689f0");
    public static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    public static readonly Guid IID_IDirect3DDxgiInterfaceAccess = new("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1");
    public static readonly Guid IID_IGraphicsCaptureItemInterop = new("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
    public static readonly Guid IID_IGraphicsCaptureItem = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
    /// <summary>IGraphicsCaptureSession3 (Windows 11): IsBorderRequired, so a capture needs no yellow frame round the screen.</summary>
    public static readonly Guid IID_IGraphicsCaptureSession3 = new("f2cdd966-22ae-5ea1-9596-3a289344c3be");
    public static readonly Guid IID_IDXGISurface = new("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");
    public static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    public static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
    /// <summary>IAudioClient::Initialize: shared mode, and loopback (record what an output device plays).</summary>
    public const int AUDCLNT_SHAREMODE_SHARED = 0, AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000, AUDCLNT_BUFFERFLAGS_SILENT = 0x2, CLSCTX_ALL = 23;
    /// <summary>AUTOCONVERTPCM and SRC_DEFAULT_QUALITY: play in a format of your own, and Windows converts it to the device's.</summary>
    public const int AUDCLNT_STREAMFLAGS_CONVERT = unchecked((int)0x88000000);
    public static readonly Guid IID_IAudioRenderClient = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");

    public const uint GW_HWNDPREV = 3;
    public const int DISPLAY_DEVICE_ACTIVE = 0x1, DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x1;
    public const uint QDC_ONLY_ACTIVE_PATHS = 0x2, DISPLAYCONFIG_PATH_ACTIVE = 0x1;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;
    public const uint PW_RENDERFULLCONTENT = 2;
    public const uint SRCCOPY = 0x00CC0020, CAPTUREBLT = 0x40000000;
    public const int SM_XVIRTUALSCREEN = 76, SM_YVIRTUALSCREEN = 77, SM_CXVIRTUALSCREEN = 78, SM_CYVIRTUALSCREEN = 79;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    // ======================================================================================== callbacks

    public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr rect, IntPtr data);
    public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    public delegate IntPtr LowLevelMouseProc(int code, IntPtr wParam, IntPtr lParam);
    public delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    public delegate void WlanCallback(IntPtr data, IntPtr context);

    // COM methods called by their place in the interface's table (slot numbers from the Windows SDK headers), for the
    // Direct3D and screen-capture objects that have no .NET wrapper (Services/LiveGlass.cs).
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int D3DSetMultithreadProtected(IntPtr multithread, int protect);                                                  // ID3D10Multithread 5
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int D3DCreateTexture2D(IntPtr device, ref D3D11_TEXTURE2D_DESC desc, IntPtr initialData, out IntPtr texture);      // ID3D11Device 5
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int D3DCreateShaderResourceView(IntPtr device, IntPtr resource, IntPtr desc, out IntPtr view);                 // ID3D11Device 7
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int D3DMap(IntPtr context, IntPtr resource, uint subresource, uint mapType, uint flags, out D3D11_MAPPED_SUBRESOURCE mapped); // ID3D11DeviceContext 14
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void D3DUnmap(IntPtr context, IntPtr resource, uint subresource);                                               // ID3D11DeviceContext 15
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void D3DCopySubresourceRegion(IntPtr context, IntPtr dst, uint dstSub, uint x, uint y, uint z, IntPtr src, uint srcSub, ref D3D11_BOX box); // 46
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void D3DGenerateMips(IntPtr context, IntPtr view);                                                             // ID3D11DeviceContext 54
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int DxgiGetInterface(IntPtr access, ref Guid iid, out IntPtr result);                                         // IDirect3DDxgiInterfaceAccess 3
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int CaptureItemForMonitor(IntPtr interop, IntPtr monitor, ref Guid iid, out IntPtr item);                      // IGraphicsCaptureItemInterop 4
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int WinRtPutBool(IntPtr self, byte value);                                                                     // IGraphicsCaptureSession3 put_IsBorderRequired 7

    /// <summary>The method in slot <paramref name="slot"/> of a COM object's interface table.</summary>
    public static T ComSlot<T>(IntPtr com, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(com), slot * IntPtr.Size));

    // ======================================================================================== user32: windows

    [LibraryImport(User32, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport(User32, EntryPoint = "GetWindowLongPtrW")] public static partial IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [LibraryImport(User32, EntryPoint = "SetWindowLongPtrW")] public static partial IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);
    [LibraryImport(User32)] public static partial IntPtr GetForegroundWindow();
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetForegroundWindow(IntPtr hWnd);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool AllowSetForegroundWindow(int processId);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindowVisible(IntPtr hWnd);
    [LibraryImport(User32)] public static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [LibraryImport(User32)] public static partial IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsIconic(IntPtr hWnd);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsWindow(IntPtr hWnd);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT place);
    [LibraryImport(User32, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT place);
    public const uint SW_SHOWNORMAL = 1, SW_SHOWMINIMIZED = 2, SW_SHOWMAXIMIZED = 3, SW_SHOWNOACTIVATE = 4, SW_SHOWMINNOACTIVE = 7, WPF_ASYNCWINDOWPLACEMENT = 4;
    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT
    {
        public uint length, flags, showCmd;
        public POINT ptMinPosition, ptMaxPosition;
        public RECT rcNormalPosition;
        public static WINDOWPLACEMENT New() => new() { length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>() };
    }
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ShowWindowAsync(IntPtr hWnd, int command);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool ScreenToClient(IntPtr hWnd, ref POINT point);
    public const uint WM_SYSCOMMAND = 0x0112;
    public static readonly IntPtr SC_MONITORPOWER = 0xF170, ScreensOff = 2;
    [LibraryImport(User32, EntryPoint = "PostMessageW", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [LibraryImport(User32)] public static partial IntPtr GetAncestor(IntPtr hWnd, uint flags);
    [LibraryImport(User32)] public static partial IntPtr WindowFromPoint(POINT point);
    [LibraryImport(User32, EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr FindWindow(string? cls, string? title);
    [LibraryImport(User32, EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [LibraryImport(User32, EntryPoint = "GetWindowTextLengthW")] public static partial int GetWindowTextLength(IntPtr hWnd);
    [LibraryImport(User32, EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)] private static partial int GetWindowText(IntPtr hWnd, Span<char> text, int max);
    [LibraryImport(User32, EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)] private static partial int GetClassName(IntPtr hWnd, Span<char> name, int max);
    /// <summary>Keep a window out of screen captures (Windows 10 2004+), so live glass never captures itself.</summary>
    [LibraryImport(User32, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyIcon(IntPtr icon);

    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumWindows(IntPtr proc, IntPtr lParam);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool EnumChildWindows(IntPtr parent, IntPtr proc, IntPtr lParam);

    /// <summary>Calls <paramref name="proc"/> for every top-level window until it returns false.</summary>
    public static bool EnumWindows(EnumProc proc, IntPtr lParam)
    {
        var ok = EnumWindows(Marshal.GetFunctionPointerForDelegate(proc), lParam);
        GC.KeepAlive(proc);
        return ok;
    }

    /// <summary>Calls <paramref name="proc"/> for every child window of <paramref name="parent"/> until it returns false.</summary>
    public static bool EnumChildWindows(IntPtr parent, EnumProc proc, IntPtr lParam)
    {
        var ok = EnumChildWindows(parent, Marshal.GetFunctionPointerForDelegate(proc), lParam);
        GC.KeepAlive(proc);
        return ok;
    }

    /// <summary>A window's title text ("" when it has none).</summary>
    public static string WindowText(IntPtr hwnd)
    {
        var length = GetWindowTextLength(hwnd);
        if (length <= 0) return "";
        Span<char> buffer = length < 512 ? stackalloc char[length + 1] : new char[length + 1];
        var n = GetWindowText(hwnd, buffer, buffer.Length);
        return n > 0 ? new string(buffer[..Math.Min(n, buffer.Length)]) : "";
    }

    /// <summary>A window's class name (Windows caps them at 256 characters).</summary>
    public static string ClassNameOf(IntPtr hwnd)
    {
        Span<char> buffer = stackalloc char[257];
        var n = GetClassName(hwnd, buffer, buffer.Length);
        return n > 0 ? new string(buffer[..n]) : "";
    }

    public static void AddExStyle(IntPtr hwnd, int flags)
    {
        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex | (uint)flags));
    }

    public static void RemoveExStyle(IntPtr hwnd, int flags)
    {
        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex & ~(uint)flags));
    }

    /// <summary>Clears window style bits (GWL_STYLE); does nothing when they're already clear.</summary>
    public static void RemoveStyle(IntPtr hwnd, int flags)
    {
        var style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        if ((style & (uint)flags) != 0) SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(style & ~(uint)flags));
    }

    // ======================================================================================== user32: monitors and display

    [LibraryImport(User32)] public static partial IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [LibraryImport(User32)] public static partial IntPtr MonitorFromPoint(POINT pt, uint flags);
    public const int WM_GETMINMAXINFO = 0x24;
    /// <summary>MINMAXINFO: reserved, the maximised size, the maximised place, then the smallest and largest sizes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }

    /// <summary>Answer WM_GETMINMAXINFO for a window without a system frame, which would otherwise cover the taskbar.</summary>
    internal static void MaximiseInWorkArea(IntPtr hwnd, IntPtr lParam)
    {
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return;
        var size = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        size.MaxPosition = new POINT { X = info.rcWork.Left - info.rcMonitor.Left, Y = info.rcWork.Top - info.rcMonitor.Top };
        size.MaxSize = new POINT { X = info.rcWork.Width, Y = info.rcWork.Height };
        Marshal.StructureToPtr(size, lParam, false);
    }

    [LibraryImport(User32, EntryPoint = "GetMonitorInfoW")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, IntPtr proc, IntPtr data);

    /// <summary>Calls <paramref name="proc"/> for every monitor until it returns false.</summary>
    public static bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data)
    {
        var ok = EnumDisplayMonitors(hdc, clip, Marshal.GetFunctionPointerForDelegate(proc), data);
        GC.KeepAlive(proc);
        return ok;
    }

    [LibraryImport(User32, EntryPoint = "EnumDisplayDevicesW", StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnumDisplayDevices(string? device, int index, ref DISPLAY_DEVICE info, int flags);
    [LibraryImport(User32)] public static partial int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [LibraryImport(User32)]
    public static partial int QueryDisplayConfig(uint flags, ref uint paths, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray, ref uint modes, [Out] DISPLAYCONFIG_MODE_INFO[] modeArray, IntPtr topology);
    [LibraryImport(User32)] public static partial int GetSystemMetrics(int index);

    /// <summary>State flags of every monitor on an adapter that is part of the desktop.</summary>
    public static List<int> DesktopMonitorFlags()
    {
        var flags = new List<int>();
        for (var i = 0; i < 16; i++)
        {
            var adapter = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref adapter, 0)) break;
            if ((adapter.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) == 0) continue;
            for (var j = 0; j < 16; j++)
            {
                var monitor = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevices(adapter.DeviceName, j, ref monitor, 0)) break;
                flags.Add(monitor.StateFlags);
            }
        }
        return flags;
    }

    /// <summary>Active display paths that lead to a monitor that is there, or -1 when Windows can't say.</summary>
    public static int ShownDisplayTargets()
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out var pathCount, out var modeCount) != 0) return -1;
            if (pathCount == 0) return 0;
            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[Math.Max(1, modeCount)];
            var rc = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (rc == ERROR_INSUFFICIENT_BUFFER) continue;   // the setup changed between the two calls
            if (rc != 0) return -1;
            return ShownTargets(paths.AsSpan(0, (int)Math.Min(pathCount, (uint)paths.Length)));
        }
        return -1;
    }

    /// <summary>How many of these paths are active and lead to a monitor Windows sees as available.</summary>
    internal static int ShownTargets(ReadOnlySpan<DISPLAYCONFIG_PATH_INFO> paths)
    {
        var n = 0;
        foreach (var p in paths)
            if ((p.Flags & DISPLAYCONFIG_PATH_ACTIVE) != 0 && p.TargetAvailable != 0) n++;
        return n;
    }

    // ======================================================================================== user32: input, hooks, messages

    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetCursorPos(out POINT pt);
    [LibraryImport(User32)] public static partial short GetKeyState(int key);
    [LibraryImport(User32)] public static partial short GetAsyncKeyState(int key);
    /// <summary>The keyboard layout (input language in the low word) a thread is using. Reads no keystrokes.</summary>
    [LibraryImport(User32)] public static partial IntPtr GetKeyboardLayout(uint threadId);
    [LibraryImport(User32)] public static partial int GetKeyboardLayoutList(int count, [In, Out] IntPtr[]? list);
    [LibraryImport(User32)] public static partial void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnregisterHotKey(IntPtr hWnd, int id);

    [LibraryImport(User32, EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static partial IntPtr SetWindowsHookEx(int idHook, IntPtr fn, IntPtr module, uint threadId);
    /// <summary>Install a hook in WinOrbit's own process. Keep <paramref name="fn"/> alive until it is unhooked.</summary>
    public static IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc fn, IntPtr module, uint threadId) =>
        SetWindowsHookEx(idHook, Marshal.GetFunctionPointerForDelegate(fn), module, threadId);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnhookWindowsHookEx(IntPtr hook);
    [LibraryImport(User32)] public static partial IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [LibraryImport(User32, EntryPoint = "SetWinEventHook")]
    private static partial IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, IntPtr proc, uint pid, uint thread, uint flags);
    /// <summary>Listen for window events (out of context: nothing runs inside other processes). Keep <paramref name="proc"/> alive until unhooked.</summary>
    public static IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags) =>
        SetWinEventHook(min, max, mod, Marshal.GetFunctionPointerForDelegate(proc), pid, thread, flags);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnhookWinEvent(IntPtr hook);

    [LibraryImport(User32, EntryPoint = "SendMessageTimeoutW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string? lParam, uint flags, uint timeout, out IntPtr result);
    [LibraryImport(User32, EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterWindowMessage(string name);

    [LibraryImport(User32, EntryPoint = "SystemParametersInfoW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SystemParametersInfo(uint action, uint param, string? pv, uint winIni);
    [LibraryImport(User32, EntryPoint = "SystemParametersInfoW", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SystemParametersInfoBool(uint action, uint param, ref int pv, uint winIni);
    [LibraryImport(User32, EntryPoint = "SystemParametersInfoW", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SystemParametersInfoSet(uint action, uint param, IntPtr pv, uint winIni);

    /// <summary>Tell running apps a user setting changed (documented broadcast, same as Settings does).</summary>
    public static void BroadcastSettingChange(string area)
        => SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, IntPtr.Zero, area, 0x0002 /*SMTO_ABORTIFHUNG*/, 800, out _);

    // ======================================================================================== user32: clipboard, power, session

    [LibraryImport(User32, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool AddClipboardFormatListener(IntPtr hwnd);
    [LibraryImport(User32, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool RemoveClipboardFormatListener(IntPtr hwnd);
    [LibraryImport(User32, EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterClipboardFormat(string name);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool IsClipboardFormatAvailable(uint format);
    /// <summary>Goes up with every change of the clipboard, whoever makes it.</summary>
    [LibraryImport(User32)] public static partial uint GetClipboardSequenceNumber();
    [LibraryImport(User32)] public static partial IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, int flags);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool UnregisterPowerSettingNotification(IntPtr handle);
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool LockWorkStation();

    // ======================================================================================== gdi32 (snapshots of WinOrbit's own windows and the wallpaper layer)

    [LibraryImport(User32)] public static partial IntPtr GetDC(IntPtr hwnd);
    [LibraryImport(User32)] public static partial int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [LibraryImport(Gdi32)] public static partial IntPtr CreateCompatibleDC(IntPtr hdc);
    [LibraryImport(Gdi32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteDC(IntPtr hdc);
    [LibraryImport(Gdi32)] public static partial IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [LibraryImport(Gdi32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DeleteObject(IntPtr obj);
    [LibraryImport(Gdi32, EntryPoint = "GetObjectW")] public static partial int GetObject(IntPtr h, int size, ref BITMAP bmp);
    [LibraryImport(Gdi32)] public static partial int GetDIBits(IntPtr hdc, IntPtr bitmap, uint firstRow, uint rows, [Out] byte[] bits, ref BITMAPINFOHEADER layout, uint usage);
    [LibraryImport(Gdi32)] public static partial IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [LibraryImport(Gdi32)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);

    // ======================================================================================== dwmapi
    [LibraryImport(Dwmapi)] public static partial int DwmFlush();

    [LibraryImport(Dwmapi)] public static partial int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [LibraryImport(Dwmapi)] public static partial int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    /// <summary>A window's rectangle as drawn (DWMWA_EXTENDED_FRAME_BOUNDS), without the invisible resize borders GetWindowRect counts.</summary>
    [LibraryImport(Dwmapi, EntryPoint = "DwmGetWindowAttribute")] public static partial int DwmGetWindowRect(IntPtr hwnd, int attr, out RECT value, int size);
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAK = 13, DWMWA_CLOAKED = 14;

    /// <summary>The PC's memory now, or null when Windows won't say.</summary>
    public static MEMORYSTATUSEX? Memory()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref mem) ? mem : null;
    }

    /// <summary>Keep one of our own windows off the screen while it works as usual: it draws, and can have the keyboard.</summary>
    public static void Cloak(IntPtr hwnd, bool on)
    {
        var value = on ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int));
    }

    /// <summary>"Visible" to Windows but not drawn: on another desktop, or a sleeping Store app.</summary>
    public static bool IsCloaked(IntPtr hwnd) => DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0;

    /// <summary>Where a window is drawn, or where it says it is when Windows can't tell. False: it is gone.</summary>
    public static bool DrawnAt(IntPtr hwnd, out RECT at) =>
        DwmGetWindowRect(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out at, Marshal.SizeOf<RECT>()) == 0 || GetWindowRect(hwnd, out at);

    /// <summary>When the last input was. Windows doesn't say what it was.</summary>
    [LibraryImport(User32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetLastInputInfo(ref LASTINPUTINFO info);
    public struct LASTINPUTINFO
    {
        public uint Size, Time;
        public static LASTINPUTINFO Create() => new() { Size = 8 };
    }

    // ======================================================================================== shell32

    [LibraryImport(Shell32)] public static partial int SHQueryUserNotificationState(out int state);
    [LibraryImport(Shell32, EntryPoint = "Shell_NotifyIconW")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);
    [LibraryImport(Shell32, EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);
    [LibraryImport(Shell32, EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);
    [LibraryImport(Shell32, EntryPoint = "SHFileOperationW")] private static partial int SHFileOperation(ref SHFILEOPSTRUCT operation);
    [StructLayout(LayoutKind.Sequential)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr Hwnd;
        public uint Func;
        public IntPtr From, To;
        public ushort Flags;
        public int Aborted;
        public IntPtr NameMappings, ProgressTitle;
    }

    /// <summary>Puts one file in the Recycle Bin, without a window or a question. False when Windows didn't.</summary>
    public static bool Recycle(string path)
    {
        const uint delete = 3;
        const ushort silent = 0x4, noConfirmation = 0x10, allowUndo = 0x40, noErrorWindow = 0x400;
        var from = Marshal.StringToHGlobalUni(path + '\0');   // a list of one: it ends with two zeros
        try
        {
            var it = new SHFILEOPSTRUCT { Func = delete, From = from, Flags = silent | noConfirmation | allowUndo | noErrorWindow };
            return SHFileOperation(ref it) == 0 && it.Aborted == 0;
        }
        finally { Marshal.FreeHGlobal(from); }
    }

    [LibraryImport(Shell32)] public static partial UIntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [LibraryImport(Shell32)] public static partial int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);
    [LibraryImport(Shell32, EntryPoint = "SHGetFileInfoW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);
    [LibraryImport(Shell32, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, IntPtr bindCtx, in Guid riid, out IntPtr item);

    /// <summary>A known folder's path (it follows the user if they moved it, e.g. to OneDrive), or null.</summary>
    public static string? KnownFolder(Guid id)
    {
        if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>The shell item for a path or shell: name, as the interface that draws its icon or thumbnail; null when there is none.</summary>
    internal static IShellItemImageFactory? ShellImageFactory(string parsingName)
    {
        if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var p) != 0 || p == IntPtr.Zero) return null;
        try { return (IShellItemImageFactory)Marshal.GetObjectForIUnknown(p); }
        finally { Marshal.Release(p); }
    }

    [LibraryImport(Shell32)] private static partial int SHGetPropertyStoreForWindow(IntPtr hWnd, in Guid iid, out IntPtr store);

    /// <summary>The app id a window says it belongs to (a Store app inside its frame), or null.</summary>
    internal static string? AppIdOfWindow(IntPtr hWnd)
    {
        if (SHGetPropertyStoreForWindow(hWnd, typeof(IPropertyStore).GUID, out var p) != 0 || p == IntPtr.Zero) return null;
        IPropertyStore store;
        try { store = (IPropertyStore)Marshal.GetObjectForIUnknown(p); }
        finally { Marshal.Release(p); }
        try
        {
            return store.Text(new PropertyKey { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 });     // PKEY_AppUserModel_ID
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    // ======================================================================================== kernel32

    [LibraryImport(Kernel32, StringMarshalling = StringMarshalling.Utf16)] private static partial int GetApplicationUserModelId(IntPtr process, ref uint length, Span<char> id);

    /// <summary>The id of an app that came as a package (Notepad, Terminal), or null for an ordinary program.</summary>
    internal static string? AppIdOfProcess(uint pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            Span<char> buffer = stackalloc char[256];
            var length = (uint)buffer.Length;
            return GetApplicationUserModelId(h, ref length, buffer) == 0 && length > 1 ? new string(buffer[..(int)(length - 1)]) : null;
        }
        finally { CloseHandle(h); }
    }

    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
    [LibraryImport(Kernel32)] public static partial ulong GetTickCount64();
    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
    [LibraryImport(Kernel32)] public static partial uint SetThreadExecutionState(uint flags);
    [LibraryImport(Kernel32)] public static partial IntPtr LocalFree(IntPtr mem);
    [LibraryImport(Kernel32, EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr GetModuleHandle(string? name);
    /// <summary>
    /// The package family name of this process (the Microsoft Store build). Returns APPMODEL_ERROR_NO_PACKAGE (15700) for a copy
    /// that wasn't installed from an MSIX package, and ERROR_INSUFFICIENT_BUFFER (122) with the needed length when <paramref name="name"/> is null.
    /// </summary>
    [LibraryImport(Kernel32, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GetCurrentPackageFamilyName(ref uint length, [Out] char[]? name);
    [LibraryImport(Kernel32, EntryPoint = "GetShortPathNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetShortPathName(string longPath, Span<char> shortPath, uint size);

    /// <summary>The 8.3 form of a path (no spaces), for commands that other programs run through a shell; null if Windows has none.</summary>
    public static string? ShortPath(string path)
    {
        Span<char> buffer = stackalloc char[520];
        var n = GetShortPathName(path, buffer, (uint)buffer.Length);
        return n > 0 && n < buffer.Length ? new string(buffer[..(int)n]) : null;
    }

    /// <summary>Which process is on the other end of a named pipe (the island's local card pipe names its sender).</summary>
    [LibraryImport(Kernel32, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);
    [LibraryImport(Kernel32, EntryPoint = "GetNamedPipeClientComputerNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientComputerName(SafePipeHandle pipe, Span<char> name, uint sizeInBytes);

    /// <summary>True only for a client on another computer (a local client fails with ERROR_PIPE_LOCAL), so the pipe can refuse it.</summary>
    public static bool PipeClientIsRemote(SafePipeHandle pipe)
    {
        Span<char> name = stackalloc char[256];
        return GetNamedPipeClientComputerName(pipe, name, (uint)name.Length * 2);
    }

    [LibraryImport(Kernel32, SetLastError = true)] private static partial IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct PROCESSENTRY32W
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public nuint th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        public fixed char szExeFile[260];
    }

    [LibraryImport(Kernel32)] private static partial IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool Process32FirstW(IntPtr snapshot, ref PROCESSENTRY32W entry);
    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool Process32NextW(IntPtr snapshot, ref PROCESSENTRY32W entry);

    /// <summary>Every running program: its number, the one that started it and its name without ".exe". Empty when Windows refuses.</summary>
    public static unsafe Dictionary<uint, (uint Parent, string Name)> Processes()
    {
        var all = new Dictionary<uint, (uint, string)>();
        var snapshot = CreateToolhelp32Snapshot(2 /* TH32CS_SNAPPROCESS */, 0);
        if (snapshot == new IntPtr(-1)) return all;
        try
        {
            var e = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
            for (var ok = Process32FirstW(snapshot, ref e); ok; ok = Process32NextW(snapshot, ref e))
                all[e.th32ProcessID] = (e.th32ParentProcessID, System.IO.Path.GetFileNameWithoutExtension(new string(e.szExeFile)));
        }
        finally { CloseHandle(snapshot); }
        return all;
    }

    [LibraryImport(Kernel32)] private static partial IntPtr CreateWaitableTimerExW(IntPtr attributes, IntPtr name, uint flags, uint access);
    [LibraryImport(Kernel32)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWaitableTimer(IntPtr timer, in long due, int period, IntPtr completion, IntPtr argument, [MarshalAs(UnmanagedType.Bool)] bool resume);

    /// <summary>A timer that rings once after so many milliseconds, exact to about one (Windows 10 1803 and later), or zero. Close it after use.</summary>
    public static IntPtr HighResolutionTimer(int ms)
    {
        const uint highResolution = 2, synchronizeAndModify = 0x00100002;
        var timer = CreateWaitableTimerExW(IntPtr.Zero, IntPtr.Zero, highResolution, synchronizeAndModify);
        if (timer == IntPtr.Zero) return timer;
        if (SetWaitableTimer(timer, -ms * 10_000L, 0, IntPtr.Zero, IntPtr.Zero, false)) return timer;
        CloseHandle(timer);
        return IntPtr.Zero;
    }
    [LibraryImport(Kernel32, EntryPoint = "QueryFullProcessImageNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(IntPtr process, uint flags, Span<char> name, ref uint size);

    /// <summary>
    /// The full path of a running program, or null. Asks only for "limited information", which works for most apps,
    /// including many that run elevated.
    /// </summary>
    public static string? ProcessImagePath(uint pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            Span<char> buffer = stackalloc char[1024];
            var size = (uint)buffer.Length;
            return QueryFullProcessImageName(h, 0, buffer, ref size) ? new string(buffer[..(int)size]) : null;
        }
        finally { CloseHandle(h); }
    }

    // ======================================================================================== advapi32

    /// <summary>Ask Windows to signal an event when a registry key (or its subkeys) changes, instead of polling it.</summary>
    [LibraryImport(Advapi32)]
    public static partial int RegNotifyChangeKeyValue(SafeRegistryHandle key, [MarshalAs(UnmanagedType.Bool)] bool watchSubtree, uint filter, SafeWaitHandle evt, [MarshalAs(UnmanagedType.Bool)] bool asynchronous);

    // Windows Credential Manager: where the AI chat's key is kept (per user, encrypted by Windows, never in settings.json).
    // Strings are passed as pointers so the struct stays blittable.
    [StructLayout(LayoutKind.Sequential)]
    public struct CREDENTIAL
    {
        public uint Flags, Type;
        public IntPtr TargetName, Comment;
        public uint LastWrittenLow, LastWrittenHigh;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist, AttributeCount;
        public IntPtr Attributes, TargetAlias, UserName;
    }

    private const uint CRED_TYPE_GENERIC = 1, CRED_PERSIST_LOCAL_MACHINE = 2;

    [LibraryImport(Advapi32, EntryPoint = "CredWriteW", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredWrite(ref CREDENTIAL credential, uint flags);
    [LibraryImport(Advapi32, EntryPoint = "CredReadW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredRead(string target, uint type, uint flags, out IntPtr credential);
    [LibraryImport(Advapi32, EntryPoint = "CredDeleteW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredDelete(string target, uint type, uint flags);
    [LibraryImport(Advapi32)] private static partial void CredFree(IntPtr buffer);

    /// <summary>Saves a secret for this Windows user on this PC (Control Panel › Credential Manager › Windows Credentials shows and removes it).</summary>
    public static bool SaveSecret(string target, string userName, string secret)
    {
        var blob = Marshal.StringToHGlobalUni(secret);
        var name = Marshal.StringToHGlobalUni(target);
        var user = Marshal.StringToHGlobalUni(userName);
        try
        {
            var c = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC, TargetName = name, UserName = user, Persist = CRED_PERSIST_LOCAL_MACHINE,
                CredentialBlob = blob, CredentialBlobSize = (uint)(secret.Length * 2),
            };
            return CredWrite(ref c, 0);
        }
        finally
        {
            for (var i = 0; i < secret.Length * 2; i++) Marshal.WriteByte(blob, i, 0);   // don't leave the key in freed memory
            Marshal.FreeHGlobal(blob);
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(user);
        }
    }

    /// <summary>The secret saved under <paramref name="target"/>, or null.</summary>
    public static string? ReadSecret(string target)
    {
        if (!CredRead(target, CRED_TYPE_GENERIC, 0, out var p) || p == IntPtr.Zero) return null;
        try
        {
            var c = Marshal.PtrToStructure<CREDENTIAL>(p);
            return c.CredentialBlob == IntPtr.Zero || c.CredentialBlobSize == 0 ? null : Marshal.PtrToStringUni(c.CredentialBlob, (int)c.CredentialBlobSize / 2);
        }
        finally { CredFree(p); }
    }

    public static bool HasSecret(string target)
    {
        if (!CredRead(target, CRED_TYPE_GENERIC, 0, out var p) || p == IntPtr.Zero) return false;
        CredFree(p);
        return true;
    }

    public static void DeleteSecret(string target) => CredDelete(target, CRED_TYPE_GENERIC, 0);

    // ======================================================================================== powrprof (power plans and sleep)

    /// <summary>With <see cref="SystemExecutionState"/>: what every app together asks Windows to keep on (ES_ flags).</summary>
    [LibraryImport(Powrprof)] public static partial uint CallNtPowerInformation(int level, IntPtr input, uint inputSize, out uint output, uint outputSize);
    public const int SystemExecutionState = 16;
    public const uint ES_DISPLAY_REQUIRED = 0x2;
    [LibraryImport(Powrprof)] public static partial uint PowerGetEffectiveOverlayScheme(out Guid scheme);
    [LibraryImport(Powrprof)] public static partial uint PowerSetActiveOverlayScheme(Guid scheme);
    [LibraryImport(Powrprof)] public static partial uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [LibraryImport(Powrprof)] [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool disableWake);

    // ======================================================================================== wlanapi (Wi-Fi connect/disconnect events)

    [LibraryImport("wlanapi.dll")] public static partial uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
    [LibraryImport("wlanapi.dll")] public static partial uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
    [LibraryImport("wlanapi.dll")]
    private static partial uint WlanRegisterNotification(IntPtr handle, uint source, [MarshalAs(UnmanagedType.Bool)] bool ignoreDuplicate, IntPtr callback, IntPtr context, IntPtr reserved, out uint previous);
    /// <summary>Register (or, with a null callback, stop) Wi-Fi notifications. Keep <paramref name="callback"/> alive while registered.</summary>
    public static uint WlanRegisterNotification(IntPtr handle, uint source, bool ignoreDuplicate, WlanCallback? callback, IntPtr context, IntPtr reserved, out uint previous) =>
        WlanRegisterNotification(handle, source, ignoreDuplicate, callback is null ? IntPtr.Zero : Marshal.GetFunctionPointerForDelegate(callback), context, reserved, out previous);

    // ======================================================================================== Direct3D and WinRT (live glass, Services/LiveGlass.cs)

    [LibraryImport("d3d11.dll")]
    public static partial int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr featureLevels, uint levels, uint sdkVersion, out IntPtr device, out int featureLevel, out IntPtr context);
    /// <summary>DirectComposition: shows a picture drawn by the graphics card in a window, with see-through pixels (Interop/Direct3D.cs).</summary>
    [LibraryImport("dcomp.dll")] public static partial int DCompositionCreateDevice(IntPtr dxgiDevice, ref Guid iid, out IntPtr composition);
    [LibraryImport("d3d11.dll")] public static partial int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);
    /// <summary>Wraps a texture (as IDXGISurface) as a WinRT IDirect3DSurface, which a MediaStreamSample can carry to the encoder.</summary>
    [LibraryImport("d3d11.dll")] public static partial int CreateDirect3D11SurfaceFromDXGISurface(IntPtr dxgiSurface, out IntPtr graphicsSurface);
    [LibraryImport(Combase, StringMarshalling = StringMarshalling.Utf16)] public static partial int WindowsCreateString(string source, int length, out IntPtr hstring);
    [LibraryImport(Combase)] public static partial int WindowsDeleteString(IntPtr hstring);
    [LibraryImport(Combase)] public static partial int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);

    // ======================================================================================== shcore

    [LibraryImport("shcore.dll")] public static partial int GetDpiForMonitor(IntPtr hMonitor, int type, out uint dpiX, out uint dpiY);

    // ======================================================================================== pdh (performance counters, read-only)

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [LibraryImport("pdh.dll")] public static partial uint PdhCollectQueryData(IntPtr query);
    [LibraryImport("pdh.dll")] public static partial uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out PDH_FMT_COUNTERVALUE value);
    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    public static partial uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);
    [LibraryImport("pdh.dll")] public static partial uint PdhCloseQuery(IntPtr query);

    // ======================================================================================== nvml (ships with the NVIDIA driver; optional)

    [LibraryImport("nvml.dll")] [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])] public static partial int nvmlInit_v2();
    [LibraryImport("nvml.dll")] [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])] public static partial int nvmlShutdown();
    [LibraryImport("nvml.dll")] [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])] public static partial int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [LibraryImport("nvml.dll")] [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])] public static partial int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
    [LibraryImport("nvml.dll")] [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])] public static partial int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization util);

    // ======================================================================================== dxva2 (DDC/CI monitor brightness, documented Monitor Configuration API)

    [LibraryImport("dxva2.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);
    [LibraryImport("dxva2.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);
    [LibraryImport("dxva2.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool GetMonitorBrightness(IntPtr monitor, out uint min, out uint current, out uint max);
    [LibraryImport("dxva2.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool SetMonitorBrightness(IntPtr monitor, uint value);
    [LibraryImport("dxva2.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static partial bool DestroyPhysicalMonitors(uint count, [In] PHYSICAL_MONITOR[] monitors);

    // ======================================================================================== ole32

    [LibraryImport("ole32.dll")] internal static partial int PropVariantClear(ref PropVariant pv);
}

// ======================================================================================== COM interfaces
// Classic [ComImport] interfaces: the built-in COM interop that WPF itself relies on. Only the methods WinOrbit calls
// are meaningful; earlier methods are declared to keep each interface's method table in order.

/// <summary>Draws a shell item's icon or thumbnail (what Explorer and Start show).</summary>
[ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemImageFactory { [PreserveSig] int GetImage(Native.SIZE size, int flags, out IntPtr hbitmap); }

// ---------- COM: Core Audio endpoint volume ----------
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorCom { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
    [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}

    [StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey { public Guid fmtid; public int pid; }

/// <summary>Default output device changes (headphones plugged in, etc.).</summary>
[ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMNotificationClient
{
    [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
    [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
    [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
    [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? id);
    [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
}

/// <summary>Called by Windows whenever the endpoint volume or mute changes, from any source.</summary>
[ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolumeCallback
{
    [PreserveSig] int OnNotify(IntPtr data);
}

/// <summary>Per-app audio sessions on a device (what the volume mixer lists).</summary>
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionManager2
{
    [PreserveSig] int GetAudioSessionControl(IntPtr guid, int flags, out IntPtr control);
    [PreserveSig] int GetSimpleAudioVolume(IntPtr guid, int flags, out IntPtr volume);
    [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    /// <summary>Only delivers events on an MTA thread, and only after GetSessionEnumerator has been called once.</summary>
    [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification client);
    [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification client);
    [PreserveSig] int RegisterDuckNotification(IntPtr sessionId, IntPtr client);
    [PreserveSig] int UnregisterDuckNotification(IntPtr client);
}

/// <summary>A new audio session appeared on a device (an app opened the microphone, say).</summary>
[ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionNotification
{
    [PreserveSig] int OnSessionCreated(IntPtr newSession);
}

/// <summary>One audio session's events; WinOrbit only uses OnStateChanged (active, inactive, expired).</summary>
[ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEvents
{
    [PreserveSig] int OnDisplayNameChanged(IntPtr name, IntPtr ctx);
    [PreserveSig] int OnIconPathChanged(IntPtr path, IntPtr ctx);
    [PreserveSig] int OnSimpleVolumeChanged(float volume, int mute, IntPtr ctx);
    [PreserveSig] int OnChannelVolumeChanged(uint count, IntPtr volumes, uint changed, IntPtr ctx);
    [PreserveSig] int OnGroupingParamChanged(IntPtr param, IntPtr ctx);
    [PreserveSig] int OnStateChanged(int state);
    [PreserveSig] int OnSessionDisconnected(int reason);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEnumerator
{
    [PreserveSig] int GetCount(out int count);
    // Returns IAudioSessionControl; take it as IUnknown and cast, so the runtime asks for IAudioSessionControl2 properly.
    [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
}

[ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2
{
    // IAudioSessionControl
    [PreserveSig] int GetState(out int state);
    [PreserveSig] int GetDisplayName(out IntPtr name);
    [PreserveSig] int SetDisplayName(IntPtr name, IntPtr ctx);
    [PreserveSig] int GetIconPath(out IntPtr path);
    [PreserveSig] int SetIconPath(IntPtr path, IntPtr ctx);
    [PreserveSig] int GetGroupingParam(out Guid g);
    [PreserveSig] int SetGroupingParam(IntPtr g, IntPtr ctx);
    [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
    [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
    // IAudioSessionControl2
    [PreserveSig] int GetSessionIdentifier(out IntPtr id);
    [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
    [PreserveSig] int GetProcessId(out uint pid);
    /// <summary>S_OK (0) for the "System sounds" session, S_FALSE (1) for an app.</summary>
    [PreserveSig] int IsSystemSoundsSession();
}

/// <summary>One audio session's own volume and mute — the per-app sliders in the Windows volume mixer.</summary>
[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
    [PreserveSig] int SetMasterVolume(float level, ref Guid ctx);
    [PreserveSig] int GetMasterVolume(out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}

/// <summary>Peak level of what the device is playing (0..1) — the same meter the Windows volume mixer shows.</summary>
[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioMeterInformation
{
    [PreserveSig] int GetPeakValue(out float peak);
}

/// <summary>An audio stream on a device. WinOrbit opens one to record what the speakers play (loopback) during a screen recording, and to play a focus sound.</summary>
[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
    [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
    [PreserveSig] int GetBufferSize(out uint frames);
    [PreserveSig] int GetStreamLatency(out long latency);
    [PreserveSig] int GetCurrentPadding(out uint frames);
    [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
    /// <summary>The device's own format (a WAVEFORMATEX the caller frees with CoTaskMemFree).</summary>
    [PreserveSig] int GetMixFormat(out IntPtr format);
    [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(IntPtr handle);
    [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
}

[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioRenderClient
{
    [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
    [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
}

[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioCaptureClient
{
    /// <summary><paramref name="qpcPosition"/> is when the first frame was recorded, in 100 ns units of the performance counter.</summary>
    [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
    [PreserveSig] int ReleaseBuffer(uint frames);
    [PreserveSig] int GetNextPacketSize(out uint frames);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
    [PreserveSig] int GetId(out IntPtr id);
    [PreserveSig] int GetState(out int state);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    [PreserveSig] int GetCount(out int count);
    [PreserveSig] int Item(int index, out IMMDevice device);
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    [PreserveSig] int GetCount(out int count);
    [PreserveSig] int GetAt(int index, out PropertyKey key);
    [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
}

/// <summary>Enough of PROPVARIANT to read a string property (VT_LPWSTR). Free with PropVariantClear.</summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct PropVariant
{
    [FieldOffset(0)] public ushort Type;
    [FieldOffset(8)] public IntPtr Pointer;
}

internal static class PropVariantNative
{
    /// <summary>One text from a property store, or null when it has none.</summary>
    internal static string? Text(this IPropertyStore store, PropertyKey key)
    {
        if (store.GetValue(ref key, out var v) != 0) return null;
        try { return v.Type == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(v.Pointer) : null; }
        finally { PropVariantClear(ref v); }
    }

    public static int PropVariantClear(ref PropVariant pv) => Native.PropVariantClear(ref pv);
}

/// <summary>
/// Undocumented (but stable since Windows 7) interface Windows' own Sound settings use to change the default audio
/// device; apps such as EarTrumpet use it too. Only <see cref="SetDefaultEndpoint"/> is called. Earlier methods
/// are declared only to keep the vtable order and are never called.
/// </summary>
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    [PreserveSig] int GetMixFormat(IntPtr a, IntPtr b);
    [PreserveSig] int GetDeviceFormat(IntPtr a, int b, IntPtr c);
    [PreserveSig] int ResetDeviceFormat(IntPtr a);
    [PreserveSig] int SetDeviceFormat(IntPtr a, IntPtr b, IntPtr c);
    [PreserveSig] int GetProcessingPeriod(IntPtr a, int b, IntPtr c, IntPtr d);
    [PreserveSig] int SetProcessingPeriod(IntPtr a, IntPtr b);
    [PreserveSig] int GetShareMode(IntPtr a, IntPtr b);
    [PreserveSig] int SetShareMode(IntPtr a, IntPtr b);
    [PreserveSig] int GetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
    [PreserveSig] int SetPropertyValue(IntPtr a, IntPtr b, IntPtr c);
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
}

[ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
internal class PolicyConfigCom { }

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int GetChannelCount(out int count);
    [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid ctx);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
    [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid ctx);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid ctx);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}

// ---------- COM: IDesktopWallpaper (documented shell interface) ----------
[ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
internal class DesktopWallpaperCom { }

[ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDesktopWallpaper
{
    [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
    [PreserveSig] int GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitorId);
    [PreserveSig] int GetMonitorDevicePathCount(out uint count);
    [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out Native.RECT rect);
    [PreserveSig] int SetBackgroundColor(uint color);
    [PreserveSig] int GetBackgroundColor(out uint color);
    [PreserveSig] int SetPosition(int position);
    [PreserveSig] int GetPosition(out int position);
    [PreserveSig] int SetSlideshow(IntPtr items);
    [PreserveSig] int GetSlideshow(out IntPtr items);
    [PreserveSig] int SetSlideshowOptions(uint options, uint tickMs);
    [PreserveSig] int GetSlideshowOptions(out uint options, out uint tickMs);
    [PreserveSig] int AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, int direction);
    [PreserveSig] int GetStatus(out uint state);
    [PreserveSig] int Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
}
