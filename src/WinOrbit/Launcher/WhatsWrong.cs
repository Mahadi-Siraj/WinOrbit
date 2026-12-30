using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Windows.Networking.Connectivity;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Island;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>
/// "no sound", "wifi not working", "pc slow", "disk full" → what is really the matter on this PC right now, worst first,
/// with what helps on Enter. It only looks when asked, reads what Windows already knows, and sends nothing anywhere.
/// </summary>
internal static partial class WhatsWrong
{
    internal enum With { Sound, Microphone, Internet, Slow, Space, Everything }

    /// <summary>One thing found. <paramref name="Bad"/>: it explains a problem; otherwise it says that all is well.</summary>
    internal sealed record Find(bool Bad, string Title, string Under, string Glyph, Action Run);
    internal sealed record Drive(string Name, long Free, long Total)
    {
        internal bool Low => Below(1);
        /// <summary>Twice the room at which it counts as low.</summary>
        internal bool Roomy => !Below(2);
        private bool Below(int times) => Free < Total * 0.05 * times || Free < Math.Min(Total * 0.15, 10L << 30) * times;
    }

    private const string Subject = "sound|audio|speakers?|headphones?|mic|microphone|internet|wi-?fi|network|connection|pc|computer|laptop|memory|ram|disk|disk space|drive|storage|space";
    [GeneratedRegex("^(?:why (?:is|are|does|do|have i) )?(?:there )?(?:(?:no|fix|low|out of|free up|check) (?:my |the )?(?<s>" + Subject + ")" +
        "|(?:my |the )?(?<s>" + Subject + ")(?: is| are|'s)?(?: so| too| very)? (?:not working|not connected|not connecting|does ?n[o']?t work|do ?n[o']?t work|is ?n[o']?t working|broken|gone|down|slow|laggy|lagging|full|low|quiet|muted|problems?|issues?|health))\\??$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Complaint();

    internal static With? Read(string query)
    {
        var q = query.Trim().Replace('\u2019', '\'').ToLowerInvariant();
        switch (q.TrimEnd('?'))
        {
            case "what's wrong" or "whats wrong" or "what is wrong" or "what's wrong with my pc" or "whats wrong with my pc" or "something is wrong": return With.Everything;
            case "can't hear" or "cant hear" or "can't hear anything" or "cant hear anything" or "i can't hear anything": return With.Sound;
            case "they can't hear me" or "they cant hear me" or "nobody can hear me" or "no one can hear me": return With.Microphone;
        }
        if (Complaint().Match(q) is not { Success: true } m) return null;
        return m.Groups["s"].Value switch
        {
            "sound" or "audio" or "speaker" or "speakers" or "headphone" or "headphones" => With.Sound,
            "mic" or "microphone" => With.Microphone,
            "internet" or "wifi" or "wi-fi" or "network" or "connection" => With.Internet,
            "memory" or "ram" => With.Slow,
            "pc" or "computer" or "laptop" => q.Contains("slow") || q.Contains("lag") ? With.Slow : With.Everything,
            _ => With.Space,
        };
    }

    internal static IEnumerable<LauncherItem> Items(string query)
    {
        if (Read(query) is not { } with) yield break;
        var n = 0;
        foreach (var f in Found(with).Append(new(false, Lang.T("Windows' own troubleshooters"), Lang.T("They can also reset what is stuck"), Glyph.Settings, Settings("troubleshoot"))))
            yield return new LauncherItem { Kind = ItemKind.Calc, Key = "wrong:" + n, Title = f.Title, Subtitle = f.Under, Glyph = f.Glyph, Score = 10_000 - n++, Run = () => { _last = null; f.Run(); } };   // after a fix the next look is a new one
    }

    private static (With With, long At, List<Find> Found)? _last;

    /// <summary>The list is drawn several times for one question; the disks and programs are only looked at once in five seconds.</summary>
    private static List<Find> Found(With with)
    {
        if (_last is not { } l || l.With != with || Environment.TickCount64 - l.At > 5000) _last = l = (with, Environment.TickCount64, Pick(Look(with)));
        return l.Found;
    }

    /// <summary>What is wrong comes first; what is fine is only said when nothing is.</summary>
    internal static List<Find> Pick(IEnumerable<Find> found)
    {
        var all = found.ToList();
        return [.. (all.Exists(f => f.Bad) ? all.Where(f => f.Bad) : all).Take(3)];
    }

    private static IEnumerable<Find> Look(With with) => with switch
    {
        With.Sound => LookSound(),
        With.Microphone => LookMicrophone(),
        With.Internet => LookInternet(),
        With.Slow => LookSlow(),
        With.Space => Space(Drives()),
        _ => [.. LookInternet(), .. LookSlow(), .. LookSound().Take(1)],
    };

    // ---- sound ----

    private static List<Find> LookSound()
    {
        var volume = Audio.GetVolume();
        return Sound(volume, volume is not null && Audio.GetMute(), AudioDevices.List() is { Count: > 0 } all ? (all[0].Name, all.Count - 1) : null,
            [.. AppVolume.List().Where(a => !a.System)]);
    }

    internal static List<Find> Sound(double? volume, bool muted, (string Name, int Others)? speaker, IReadOnlyList<AppVolume.App> apps)
    {
        if (volume is not { } v) return [new(true, Lang.T("Windows finds nothing to play sound on"), Lang.T("Check the plug, or that the headphones are on and connected"), Glyph.Sound, Settings("sound"))];
        var found = new List<Find>();
        var low = v < 0.05;
        if (muted || low)
            found.Add(new(true, !muted ? Lang.F($"The volume is at {v * 100:0}%") : low ? Lang.F($"The sound is muted, and at {v * 100:0}%") : Lang.T("The sound is muted"),
                low ? Lang.F($"Enter {(muted ? Lang.T("turns it on again, at") : Lang.T("sets it to"))} 30%") : Lang.F($"Enter turns it on again, at {v * 100:0}%"), muted ? Glyph.Mute : Glyph.Volume, () =>
                {
                    if (low) Audio.SetVolume(0.3);     // first the level, then the sound
                    if (muted) Audio.SetMute(false);
                    Say(Glyph.Volume, Lang.F($"Sound on · {(low ? 30 : v * 100):0}%"));
                }));
        foreach (var app in apps.Where(a => a.Muted || a.Volume < 0.02).OrderByDescending(a => a.Active).Take(2))
            found.Add(new(true, app.Muted ? Lang.F($"{app.Name} is muted") : Lang.F($"{app.Name} is turned all the way down"), Lang.T("In Windows' volume mixer. Enter turns it up again"), Glyph.Mute,
                () => { AppVolume.SetMute(app.Key, false); if (app.Volume < 0.02) AppVolume.SetVolume(app.Key, 1); Say(Glyph.Volume, Lang.F($"{app.Name} can be heard again")); }));
        // Not a fault by itself, but what it is when nothing else is: the sound goes somewhere else.
        if (speaker is { } s)
            found.Add(new(false, Lang.F($"Sound plays on {s.Name}, at {v * 100:0}%"), s.Others switch { 0 => Lang.T("It is the only one Windows finds. Enter opens the sound settings"), 1 => Lang.T("There is one more to choose. Enter opens the sound settings"), _ => Lang.F($"There are {s.Others} more to choose. Enter opens the sound settings") }, Glyph.Sound, Settings("sound")));
        return found;
    }

    private static List<Find> LookMicrophone() => Microphone(Audio.GetMicMute());

    internal static List<Find> Microphone(bool? muted) => muted switch
    {
        null => [new(true, Lang.T("Windows finds no microphone"), Lang.T("Check the plug, or that the headset is on and connected"), Glyph.Sound, Settings("sound"))],
        true => [new(true, Lang.T("The microphone is muted"), Lang.T("Enter turns it on again"), Glyph.Mute, () => { Audio.SetMicMute(false); Say(Glyph.Sound, Lang.T("Microphone on")); })],
        _ => [new(false, Lang.T("The microphone is on"), Lang.T("Enter shows which apps may use it"), Glyph.Sound, Settings("privacy-microphone"))],
    };

    // ---- internet ----

    private static List<Find> LookInternet()
    {
        try
        {
            var p = NetworkInformation.GetInternetConnectionProfile();
            return Internet(ReachNews.Of(p), p?.ProfileName, p?.IsWlanConnectionProfile == true, p?.IsWlanConnectionProfile == true ? p.GetSignalBars() : null);
        }
        catch (Exception ex) { Log.WarnOnce("What's wrong: internet", ex); return []; }
    }

    /// <summary>Windows itself keeps checking whether the internet can be reached; this only reads its answer.</summary>
    internal static List<Find> Internet(NetReach net, string? name, bool wifi, int? bars)
    {
        var on = string.IsNullOrWhiteSpace(name) ? Lang.T("the network") : name;
        return net switch
        {
            NetReach.None => [new(true, Lang.T("This PC isn't connected to a network"), Lang.T("Enter shows the networks in reach. If there are none, check airplane mode or the cable"), Glyph.Wifi, () => IslandWindow.OpenUri("ms-availablenetworks:"))],
            NetReach.Local => [new(true, Lang.F($"Connected to {on}, but there is no internet behind it"), Lang.T("Usually the router or the provider: switch the router off and on"), Glyph.Globe, Settings("network-status"))],
            NetReach.SignIn => [new(true, Lang.F($"{on} wants you to sign in first"), Lang.T("Hotels and cafés do that. Enter opens the network's page in Settings"), Glyph.Lock, Settings("network-status"))],
            _ when wifi && bars is <= 2 => [new(true, Lang.F($"The Wi-Fi is weak here: {bars} of 5 bars"), Lang.F($"{on} is connected. Move closer to the router, or use a cable"), Glyph.Wifi, Settings("network-wifi"))],
            _ => [new(false, Lang.F($"Windows is online through {on}"), Lang.T("If one site doesn't open, it is probably that site"), wifi ? Glyph.Wifi : Glyph.Ethernet, Settings("network-status"))],
        };
    }

    // ---- slow, full ----

    private static List<Find> LookSlow()
    {
        var full = Native.Memory()?.dwMemoryLoad / 100.0;
        return Slow(full, full >= Crowded ? Biggest(Running()) : null, Drives(), TimeSpan.FromMilliseconds(Environment.TickCount64), RestartDue());
    }

    private const double Crowded = 0.85;

    internal static List<Find> Slow(double? memory, (string Name, long Bytes)? biggest, IReadOnlyList<Drive> drives, TimeSpan up, bool restart)
    {
        var found = new List<Find>();
        if (memory >= Crowded)
            found.Add(new(true, Lang.F($"Memory is {memory * 100:0}% full"), biggest is { } b ? Lang.F($"{b.Name} uses about {Fmt.Size(b.Bytes)} of it. Enter opens Task Manager") : Lang.T("Enter opens Task Manager"), Glyph.Chip, Tasks));
        if (restart) found.Add(new(true, Lang.T("Windows is waiting for a restart"), Lang.T("An update isn't finished until then. Enter opens Windows Update"), Glyph.Refresh, Settings("windowsupdate")));
        found.AddRange(Space(drives).Where(d => d.Bad));
        if (up.TotalDays >= 7) found.Add(new(true, Lang.F($"Windows has been running for {(int)up.TotalDays} days"), Lang.T("Shutting down doesn't always start it afresh, a restart does: type restart here when your work is saved"), Glyph.Clock, Tasks));
        if (memory is { } m) found.Add(new(false, Lang.T("Nothing stands out"), Lang.F($"Memory is {m * 100:0}% full and the drives have room. Enter opens Task Manager, which shows what is busy"), Glyph.Check, Tasks));
        return found;
    }

    internal static List<Find> Space(IReadOnlyList<Drive> drives) =>
        [.. drives.OrderByDescending(d => d.Low).ThenBy(d => d.Free).Select(d => new Find(d.Low, d.Low ? Lang.F($"{d.Name} is almost full: {Fmt.Size(d.Free)} left") : Lang.F($"{d.Name} has {Fmt.Size(d.Free)} free"),
            Lang.F($"Of {Fmt.Size(d.Total)}. Enter shows what takes the space"), Glyph.Diagnostic, Settings("storagesense")))];

    internal static List<Drive> Drives()
    {
        var list = new List<Drive>();
        foreach (var d in DriveInfo.GetDrives())
            try { if (d is { DriveType: DriveType.Fixed, IsReady: true, TotalSize: > 0 }) list.Add(new(d.Name.TrimEnd('\\'), d.AvailableFreeSpace, d.TotalSize)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }     // a drive locked by BitLocker
        return list;
    }

    private static List<(string Name, long Bytes)> Running()
    {
        var list = new List<(string, long)>();
        foreach (var p in Process.GetProcesses())
            using (p)
                try { list.Add((p.ProcessName, p.WorkingSet64)); } catch (InvalidOperationException) { }     // gone in the meantime
        return list;
    }

    /// <summary>The app with the most memory. Browsers and the like are many processes of one name.</summary>
    internal static (string Name, long Bytes)? Biggest(IEnumerable<(string Name, long Bytes)> running) =>
        running.Where(p => p.Name is not ("Memory Compression" or "System" or "Registry" or "svchost" or "Idle")).GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: char.ToUpperInvariant(g.Key[0]) + g.Key[1..], Bytes: g.Sum(p => p.Bytes))).OrderByDescending(p => p.Bytes).Select(p => ((string, long)?)p).FirstOrDefault();

    internal static bool RestartDue()
    {
        try { using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"); return key is not null; }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    private static Action Settings(string page) => () => IslandWindow.OpenUri("ms-settings:" + page);
    private static void Tasks() => IslandWindow.OpenUri("taskmgr.exe");
    private static void Say(string glyph, string text) => Hub.Island.Peek(glyph, text);
}
