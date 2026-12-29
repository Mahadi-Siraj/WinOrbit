using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Services.Store;
using PackageVersion = Windows.ApplicationModel.PackageVersion;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Services;

/// <summary>
/// Update checks, always through the network gate (so they need the network switch and show in the ledger).
/// <list type="bullet">
/// <item>The installer and portable versions read the one-line VERSION file of the public repository; releases are
/// published from that file, so it names the latest release. Nothing is sent but the request itself, and nothing is
/// downloaded or installed: when there is a newer version, WinOrbit says so and the download link opens in the user's
/// own browser.</item>
/// <item>The Microsoft Store version asks the Store instead, through Windows' Store service (WinOrbit opens no connection
/// itself), and "Update" hands over to the Store, which downloads and installs the new package.</item>
/// <item>"Check now" in Settings asks once, when clicked.</item>
/// <item>The automatic check (off by default, asked once) asks at start-up when 48 hours have passed, then every 48
/// hours; the Store version asks 5 minutes after every start, then every 48 hours.</item>
/// </list>
/// </summary>
public static class Updates
{
    public const string VersionUrl = "https://raw.githubusercontent.com/Mahadi-Siraj/WinOrbit/main/VERSION";
    public static string ReleasesUrl => AppInfo.Repository + "/releases/latest";
    /// <summary>The Store's "Downloads" page, opened when the Store can't be asked to install the update directly.</summary>
    public const string StoreDownloadsUri = "ms-windows-store://downloadsandupdates";
    /// <summary>How the Store check appears in the network ledger.</summary>
    internal const string StoreService = "Microsoft Store (through Windows)";
    internal static readonly TimeSpan Every = TimeSpan.FromHours(48);
    /// <summary>The Store version's first look after it starts.</summary>
    internal static readonly TimeSpan StoreFirstLook = TimeSpan.FromMinutes(5);

    public static Version Current => typeof(Updates).Assembly.GetName().Version ?? new Version(0, 0);

    /// <summary>A newer version found by a check this session (shown on Home until skipped), or null.</summary>
    public static Version? Available { get; private set; }
    public static event Action? AvailableChanged;

    /// <summary>The latest published version, or null if the answer isn't a version number.</summary>
    public static async Task<Version?> LatestAsync(string purpose = "Updates: check now") =>
        FromStore ? await StoreLatestAsync(purpose) : Parse(await Hub.Net.GetStringAsync(VersionUrl, purpose));

    /// <summary>The newest version the Microsoft Store has for this package, or this version when it has nothing newer.</summary>
    private static Task<Version?> StoreLatestAsync(string purpose) =>
        Hub.Net.ThroughWindowsAsync(StoreService, purpose, async () =>
        {
            var updates = await StoreContext.GetDefault().GetAppAndOptionalStorePackageUpdatesAsync();
            return (Version?)Newest(updates.Select(u => u.Package.Id.Version), Current);
        });

    /// <summary>The highest of the Store's package versions and this one (major.minor.build).</summary>
    internal static Version Newest(IEnumerable<PackageVersion> store, Version current) =>
        store.Select(v => new Version(v.Major, v.Minor, v.Build)).Append(Norm(current)).Max()!;

    /// <summary>
    /// "Update" in the Microsoft Store version: the Store downloads and installs the new package with its own window
    /// (WinOrbit may close while it installs). If the Store can't be asked, or it fails, its Downloads page opens instead.
    /// </summary>
    public static async void UpdateFromStore()
    {
        StorePackageUpdateState? state = null;
        try
        {
            state = await Hub.Net.ThroughWindowsAsync(StoreService, "Updates: install through the Microsoft Store", async () =>
            {
                var store = StoreContext.GetDefault();
                // The Store's window needs an owner in a desktop app.
                if (Application.Current.Windows.OfType<Shell.MainWindow>().FirstOrDefault(w => w.IsVisible) is { } main)
                    WinRT.Interop.InitializeWithWindow.Initialize(store, new WindowInteropHelper(main).Handle);
                var updates = await store.GetAppAndOptionalStorePackageUpdatesAsync();
                if (updates.Count == 0) return (StorePackageUpdateState?)null;
                return (await store.RequestDownloadAndInstallStorePackageUpdatesAsync(updates)).OverallState;
            });
            Log.Info("Store update: " + (state?.ToString() ?? "nothing to install"));
        }
        catch (Exception ex) { Log.Warn("Store update: " + Describe(ex)); }
        if (OpenStoreAfter(state)) Island.IslandWindow.OpenUri(StoreDownloadsUri);
    }

    /// <summary>Whether to open the Store's Downloads page after "Update": not when it installed, or when the person cancelled.</summary>
    internal static bool OpenStoreAfter(StorePackageUpdateState? state) =>
        state is not (StorePackageUpdateState.Completed or StorePackageUpdateState.Canceled);

    /// <summary>"1.3.0", "v1.3", "1.3.0\n" → a version; anything else → null.</summary>
    internal static Version? Parse(string text)
    {
        var t = text.Trim().TrimStart('v', 'V');
        if (t.Length == 0 || t.Length > 20 || !Version.TryParse(t, out var v)) return null;
        return v;
    }

    /// <summary>Whether <paramref name="latest"/> is newer, comparing major.minor.build only (1.2.0 equals 1.2.0.0).</summary>
    internal static bool IsNewer(Version latest, Version current) => Norm(latest) > Norm(current);

    internal static Version Norm(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

    /// <summary>What the button reports.</summary>
    internal static string Message(Version? latest, Version current) =>
        latest is null ? Lang.T("Couldn't read the latest version.")
        : IsNewer(latest, current) ? Lang.F($"WinOrbit {Norm(latest).ToString(3)} is available (you have {Norm(current).ToString(3)}).")
        : Lang.F($"You have the latest version ({Norm(current).ToString(3)}).");

    /// <summary>
    /// The file itself, so nobody has to find their way round GitHub: the installer, or the portable zip for a portable
    /// copy. Release files are named after the version (see tools/build-release.ps1 and the release workflow).
    /// </summary>
    internal static string DownloadUrl(Version v, bool portable)
    {
        var n = Norm(v).ToString(3);
        return $"{AppInfo.Repository}/releases/download/v{n}/" + (portable ? $"WinOrbit-Portable-{n}-win-x64.zip" : $"WinOrbit-Setup-{n}.exe");
    }

    // ----- the automatic check -----

    /// <summary>Whether a check is due: never checked, 48 hours gone, or the clock was set back past the last check.</summary>
    internal static bool Due(DateTime? last, DateTime now) => last is not { } l || now - l >= Every || l > now;

    /// <summary>
    /// Whether to look now: when due, and in the Store version also once per start (<paramref name="lookedThisRun"/>).
    /// </summary>
    internal static bool DueNow(DateTime? last, DateTime now, bool store, bool lookedThisRun) => (store && !lookedThisRun) || Due(last, now);

    /// <summary>
    /// How long to wait before the next look: a short pause after start-up when due (5 minutes after every start in the
    /// Store version), else until 48 hours are up.
    /// </summary>
    internal static TimeSpan Wait(DateTime? last, DateTime now, bool store = false, bool lookedThisRun = false) =>
        store && !lookedThisRun ? StoreFirstLook
        : Due(last, now) ? TimeSpan.FromSeconds(40) : last!.Value + Every - now + TimeSpan.FromSeconds(5);

    /// <summary>Whether a found version deserves a card: newer than this one and not the version the user skipped.</summary>
    internal static bool ShouldTell(Version? latest, Version current, string skipped) =>
        latest is not null && IsNewer(latest, current) && (Parse(skipped) is not { } s || Norm(latest) > Norm(s));

    /// <summary>The Microsoft Store version asks the Store and updates through it; the others ask GitHub and link to the download.</summary>
    public static bool FromStore => AppPackage.Packaged;

    /// <summary>The automatic check runs when it's switched on and the network switch is on.</summary>
    internal static bool CheckAllowed(bool updateCheck, bool networkAllowed) => updateCheck && networkAllowed;

    /// <summary>What the automatic check does, for the switch in Settings, Home's question and the welcome page.</summary>
    public static string AutomaticText => FromStore
        ? Lang.T("5 minutes after WinOrbit starts, and then every 48 hours, it asks the Microsoft Store (through Windows) whether there's a newer version. When there is, a card on the island and a note on Home let you update through the Store. Nothing installs without your click, though the Store may also update WinOrbit by itself, as it does other apps.")
        : Lang.T("WinOrbit asks GitHub for the latest version number when it starts (if 48 hours have passed) and every 48 hours. When there's a new version, a card on the island and a note on Home link straight to the download. Nothing else is sent, and nothing is downloaded or installed by itself.");

    private static DispatcherTimer? _timer;
    private static bool _lookedThisRun, _looking;
    private static readonly TimeSpan AfterFailure = TimeSpan.FromHours(1);
    private static PrivacySettings P => Hub.Settings.Privacy;
    private static bool Allowed => CheckAllowed(P.UpdateCheck, P.NetworkAllowed);

    /// <summary>Start, restart or stop the automatic check to match the settings. Costs nothing while it's off.</summary>
    public static void Apply()
    {
        _timer?.Stop();
        if (Allowed) Remember();
        if (!Allowed || _looking) return;   // when it has its answer, it comes back here
        _timer ??= new DispatcherTimer(DispatcherPriority.Background);
        _timer.Tick -= OnTick;
        _timer.Tick += OnTick;
        // A DispatcherTimer can't wait longer than about 24 days; 48 hours is well inside.
        _timer.Interval = Wait(P.UpdateLastCheck, DateTime.Now, FromStore, _lookedThisRun);
        _timer.Start();
    }

    /// <summary>A version an earlier start found is still on Home, without another card, until it is installed or skipped.</summary>
    private static void Remember()
    {
        if (Available is not null || P.UpdateFound.Length == 0) return;
        if (Parse(P.UpdateFound) is { } found && ShouldTell(found, Current, P.UpdateSkipped)) { Available = Norm(found); AvailableChanged?.Invoke(); }
        else { P.UpdateFound = ""; Hub.Store.Save(); }
    }

    private static async void OnTick(object? sender, EventArgs e)
    {
        _timer?.Stop();
        if (!Allowed) return;
        if (!DueNow(P.UpdateLastCheck, DateTime.Now, FromStore, _lookedThisRun)) { Apply(); return; }
        if (Hub.Foreground.IsFullscreen) { _timer!.Interval = TimeSpan.FromMinutes(10); _timer.Start(); return; }   // not during a game
        _looking = true;
        try
        {
            var latest = await LatestAsync(FromStore ? "Updates: automatic check (5 minutes after start, then every 48 hours)" : "Updates: automatic check (every 48 hours)");
            P.UpdateLastCheck = DateTime.Now;
            _lookedThisRun = true;
            var tell = ShouldTell(latest, Current, P.UpdateSkipped);
            P.UpdateFound = tell ? Norm(latest!).ToString(3) : "";
            Hub.Store.Save();
            if (tell) Tell(latest!);
        }
        catch (Exception ex)
        {
            // No internet yet, most often: a laptop that has just woken up. That was no check, so it is tried again soon.
            Log.Info("Update check failed: " + Describe(ex));
            _looking = false;
            if (!Allowed) return;
            _timer!.Interval = AfterFailure;
            _timer.Start();
            return;
        }
        _looking = false;
        Apply();
    }

    /// <summary>
    /// An error for the log and the "Check now" dialog. Windows' Store errors often have no message, only a code
    /// (0x803FB112 when the Store doesn't list this package, as in a test install), so the code is kept.
    /// </summary>
    internal static string Describe(Exception ex) =>
        string.IsNullOrWhiteSpace(ex.Message) || ex.Message.StartsWith("Exception from HRESULT", StringComparison.Ordinal)
            ? $"{ex.GetType().Name} 0x{ex.HResult:X8}" : ex.Message;

    /// <summary>Note the new version for Home and show a card on the island; clicking it opens Home.</summary>
    internal static void Tell(Version latest)
    {
        Available = Norm(latest);
        AvailableChanged?.Invoke();
        if (Hub.Island.Rest.Holds("update")) return;   // Home shows it
        Hub.Island.Card(Glyph.Download, Lang.F($"WinOrbit {Available.ToString(3)} is out"), Lang.T("Click to see what's new and get it"), Color.FromRgb(0x5B, 0x9B, 0xFF), 8,
            () => App.Current.ShowMain("home"));
    }

    /// <summary>"Skip this version": no more cards until a newer one.</summary>
    public static void Skip()
    {
        if (Available is null) return;
        P.UpdateSkipped = Available.ToString(3);
        P.UpdateFound = "";
        Hub.Store.Save();
        Available = null;
        AvailableChanged?.Invoke();
    }

    /// <summary>
    /// The answer to "tell me about updates?". Yes also opens the network switch, which the check needs, but for updates
    /// alone: other features that were paused stay off until they are turned on.
    /// </summary>
    public static void SetAutomatic(bool on)
    {
        Hub.AcceptOnline(s => s.AcceptUpdates(on));
        Apply();
    }
}
