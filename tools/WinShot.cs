// Captures one window by its title with PrintWindow (only that window, never the whole screen). Used by tools/winshot.ps1.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
public static class WinShot {
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct R { public int L, T, Ri, B; }
    public static string RectOf(IntPtr h) { return GetWindowRect(h, out var r) ? r.L + "," + r.T + " - " + r.Ri + "," + r.B : "none"; }
    public static bool Visible(IntPtr h) { return h != IntPtr.Zero && IsWindowVisible(h); }
    public static void Aware() { try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } }
    public static IntPtr Find(string title) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, p) => { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); if (IsWindowVisible(h) && sb.ToString() == title) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    /// The window alone, drawn by Windows into a bitmap (nothing else on screen is captured).
    public static bool Save(IntPtr h, string path) {
        if (h == IntPtr.Zero || !GetWindowRect(h, out var r)) return false;
        using var bmp = new Bitmap(r.Ri - r.L, r.B - r.T, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
        bmp.Save(path);
        return true;
    }
}
