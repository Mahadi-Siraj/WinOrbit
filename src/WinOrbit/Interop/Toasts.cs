using System.Runtime.InteropServices;
using Windows.UI.Notifications;

namespace WinOrbit.Interop;

/// <summary>
/// Whether Windows' "Do not disturb" is on: ToastNotificationManagerForUser.NotificationMode, a public call that newer
/// builds of Windows 11 have and the Windows version WinOrbit is built against doesn't. So it is called by its place in its interface's
/// table (the first after the six every WinRT object has), after asking the object whether it knows that interface.
/// </summary>
internal static unsafe class Toasts
{
    private static readonly Guid IToastNotificationManagerForUser3 = new("3efcb176-6cc1-56dc-973b-251f7aacb1c5");
    private static IntPtr _manager;
    private static bool _asked;

    /// <summary>0 everything pops up, 1 only priority notifications, 2 only alarms; null when this Windows doesn't tell. UI thread.</summary>
    public static int? Mode()
    {
        if (!_asked)
        {
            _asked = true;
            var it = WinRT.MarshalInspectable<ToastNotificationManagerForUser>.FromManaged(ToastNotificationManager.GetDefault());
            try { if (Marshal.QueryInterface(it, in IToastNotificationManagerForUser3, out var known) == 0) _manager = known; }
            finally { Marshal.Release(it); }
        }
        if (_manager == IntPtr.Zero) return null;
        int mode;
        return ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)(*(void***)_manager)[6])(_manager, &mode) == 0 ? mode : null;
    }
}
