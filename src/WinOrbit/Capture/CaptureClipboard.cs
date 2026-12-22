using System.Runtime.InteropServices;
using WinOrbit.Core;

namespace WinOrbit.Capture;

internal static class CaptureClipboard
{
    // The WPF clipboard belongs to the STA dispatcher. Yield to input between attempts.
    internal static async Task<bool> CopyAsync(Action copy, Func<bool>? active = null)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (active is not null && !active()) return false;
            try { copy(); return true; }
            catch (ExternalException ex)
            {
                if (attempt == 4) { Log.WarnOnce("Copying capture to clipboard", ex); break; }
                await Task.Delay(40);
            }
        }
        return false;
    }
}
