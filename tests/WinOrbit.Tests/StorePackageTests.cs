using System.IO;
using System.Xml.Linq;
using Windows.ApplicationModel;
using Windows.Security.Authorization.AppCapabilityAccess;
using WinOrbit.Core;
using WinOrbit.Services;
using WinOrbit.WindowsIntegration;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>The Microsoft Store (MSIX) build: what changes once Windows gives WinOrbit a package identity.</summary>
public class StorePackageTests
{
    private const string Family = "12345Owner.WinOrbit_abcdefghjkmnp";
    private const string Local = @"C:\Users\someone\AppData\Local";
    private const string Roaming = @"C:\Users\someone\AppData\Roaming";
    private const string Exe = @"D:\Apps\WinOrbit\";

    [Fact]
    public void The_Store_build_keeps_its_data_in_the_package_folder_and_the_others_where_they_always_did()
    {
        Assert.Equal(@"C:\Users\someone\AppData\Local\Packages\12345Owner.WinOrbit_abcdefghjkmnp\LocalState", Paths.RootFor(Family, false, Exe, Roaming, Local));
        Assert.Equal(@"D:\Apps\WinOrbit\Data", Paths.RootFor(null, true, Exe, Roaming, Local));
        Assert.Equal(@"C:\Users\someone\AppData\Roaming\WinOrbit", Paths.RootFor(null, false, Exe, Roaming, Local));
        // A package folder is read-only, so a stray portable.flag can't send the Store build there.
        Assert.Equal(AppPackage.LocalState(Local, Family), Paths.RootFor(Family, true, Exe, Roaming, Local));
    }

    [Fact]
    public void The_installer_versions_setup_is_imported_once_and_only_into_an_empty_Store_build()
    {
        Assert.True(AppPackage.ShouldImport(packaged: true, hasOwnSettings: false, installerHasSettings: true));
        Assert.False(AppPackage.ShouldImport(true, hasOwnSettings: true, installerHasSettings: true));    // already set up (or imported)
        Assert.False(AppPackage.ShouldImport(true, false, installerHasSettings: false));                  // nothing to import
        Assert.False(AppPackage.ShouldImport(packaged: false, false, true));                              // the installer itself
    }

    [Theory]
    [InlineData("settings.json", true)]
    [InlineData("data.json", true)]
    [InlineData(@"themes\aurora.json", true)]
    [InlineData(@"profiles\night.json", true)]
    [InlineData(@"backups\windows-settings-backup.json", true)]
    [InlineData(@"wallpapers\gradient-20261101-101010.png", true)]
    [InlineData(@"logs\winorbit.log", false)]
    [InlineData(@"Logs\old.log", false)]
    [InlineData("logs/winorbit.log", false)]
    [InlineData("startup.jitprofile", false)]
    [InlineData("settings.json.tmp", false)]
    [InlineData("data.json.corrupt", false)]
    [InlineData("data.json.newer-20261101-101010-123", false)]
    public void Logs_temporary_files_and_the_start_up_profile_stay_behind(string file, bool copied) =>
        Assert.Equal(copied, AppPackage.Imports(file));

    private const string Desktop6 = "http://schemas.microsoft.com/appx/manifest/desktop/windows10/6";

    private static string Manifest(string properties) =>
        $"""<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10" xmlns:desktop6="{Desktop6}"><Properties><DisplayName>WinOrbit</DisplayName>{properties}</Properties></Package>""";

    [Fact]
    public void Windows_settings_are_writable_only_when_the_package_turns_registry_virtualization_off()
    {
        Assert.True(AppPackage.RegistryWritesReachWindows(Manifest("<desktop6:RegistryWriteVirtualization>disabled</desktop6:RegistryWriteVirtualization>")));
        Assert.True(AppPackage.RegistryWritesReachWindows(Manifest("<desktop6:RegistryWriteVirtualization> Disabled </desktop6:RegistryWriteVirtualization>")));
        Assert.False(AppPackage.RegistryWritesReachWindows(Manifest("")));                                       // built with -Virtualized
        Assert.False(AppPackage.RegistryWritesReachWindows(Manifest("<desktop6:FileSystemWriteVirtualization>disabled</desktop6:FileSystemWriteVirtualization>")));
        Assert.False(AppPackage.RegistryWritesReachWindows(Manifest("<RegistryWriteVirtualization xmlns=\"urn:other\">disabled</RegistryWriteVirtualization>")));
        Assert.False(AppPackage.RegistryWritesReachWindows(null));
        Assert.False(AppPackage.RegistryWritesReachWindows("<Package><Properties>"));                           // unreadable
    }

    [Fact]
    public void An_unpackaged_copy_can_always_change_Windows_settings() =>
        Assert.True(AppPackage.Packaged || AppPackage.CanChangeWindowsSettings);   // tests never run from a package

    [Fact]
    public void Only_the_startup_task_or_the_startup_switch_starts_quietly()
    {
        Assert.True(AppPackage.StartsQuietly(new[] { "--startup" }, startedAtSignIn: false));
        Assert.True(AppPackage.StartsQuietly(new[] { "--STARTUP" }, false));
        Assert.True(AppPackage.StartsQuietly(Array.Empty<string>(), startedAtSignIn: true));   // the Store build's task can't pass arguments
        Assert.False(AppPackage.StartsQuietly(Array.Empty<string>(), false));
        Assert.False(AppPackage.StartsQuietly(new[] { "--page", "startup" }, false));
    }

    [Fact]
    public void Update_checks_stay_opt_in_in_every_version()
    {
        Assert.True(Updates.CheckAllowed(updateCheck: true, networkAllowed: true));
        Assert.False(Updates.CheckAllowed(updateCheck: false, networkAllowed: true));
        Assert.False(Updates.CheckAllowed(updateCheck: true, networkAllowed: false));
        Assert.False(Updates.FromStore);   // tests don't run from a package
    }

    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0);

    [Fact]
    public void The_Store_version_looks_5_minutes_after_every_start_then_every_48_hours()
    {
        // First look of a run: 5 minutes after start, however recently the last run looked.
        Assert.Equal(TimeSpan.FromMinutes(5), Updates.Wait(Now.AddHours(-1), Now, store: true, lookedThisRun: false));
        Assert.Equal(TimeSpan.FromMinutes(5), Updates.Wait(null, Now, store: true, lookedThisRun: false));
        Assert.True(Updates.DueNow(Now.AddHours(-1), Now, store: true, lookedThisRun: false));
        // After that: every 48 hours.
        Assert.False(Updates.DueNow(Now.AddHours(-1), Now, store: true, lookedThisRun: true));
        Assert.Equal(TimeSpan.FromHours(47) + TimeSpan.FromSeconds(5), Updates.Wait(Now.AddHours(-1), Now, store: true, lookedThisRun: true));
        Assert.True(Updates.DueNow(Now.AddHours(-48), Now, store: true, lookedThisRun: true));
        // The GitHub versions keep their rule: at start-up only when 48 hours have passed.
        Assert.False(Updates.DueNow(Now.AddHours(-1), Now, store: false, lookedThisRun: false));
        Assert.Equal(TimeSpan.FromSeconds(40), Updates.Wait(Now.AddHours(-50), Now, store: false, lookedThisRun: false));
    }

    [Fact]
    public void The_Store_answer_reads_as_the_newest_version_or_this_one()
    {
        var current = new Version(2, 0, 0, 0);
        Assert.Equal(new Version(2, 0, 0), Updates.Newest(Array.Empty<PackageVersion>(), current));   // nothing newer: "you have the latest"
        Assert.Equal(new Version(2, 1, 0), Updates.Newest(new[] { new PackageVersion(2, 1, 0, 0) }, current));
        Assert.Equal(new Version(2, 1, 3), Updates.Newest(new[] { new PackageVersion(2, 0, 5, 0), new PackageVersion(2, 1, 3, 0) }, current));
        Assert.True(Updates.ShouldTell(Updates.Newest(new[] { new PackageVersion(2, 1, 0, 0) }, current), current, ""));
        Assert.False(Updates.ShouldTell(Updates.Newest(Array.Empty<PackageVersion>(), current), current, ""));
    }

    [Fact]
    public void Store_errors_without_a_message_keep_their_code()
    {
        Assert.Equal("COMException 0x803FB112", Updates.Describe(new System.Runtime.InteropServices.COMException("", unchecked((int)0x803FB112))));
        Assert.Equal("Exception 0x803FB112", Updates.Describe(new Exception("Exception from HRESULT: 0x803FB112") { HResult = unchecked((int)0x803FB112) }));
        Assert.Equal("Network access is turned off in Settings › Privacy.", Updates.Describe(new InvalidOperationException("Network access is turned off in Settings › Privacy.")));
    }

    [Theory]
    [InlineData(null, true)]                                         // nothing to install, or the Store couldn't be asked: open its Downloads page
    [InlineData(Windows.Services.Store.StorePackageUpdateState.Completed, false)]
    [InlineData(Windows.Services.Store.StorePackageUpdateState.Canceled, false)]    // the person said no
    [InlineData(Windows.Services.Store.StorePackageUpdateState.OtherError, true)]
    [InlineData(Windows.Services.Store.StorePackageUpdateState.ErrorWiFiRequired, true)]
    public void Update_falls_back_to_the_Stores_Downloads_page(Windows.Services.Store.StorePackageUpdateState? state, bool opens) =>
        Assert.Equal(opens, Updates.OpenStoreAfter(state));

    [Theory]
    [InlineData(StartupTaskState.Enabled, true)]
    [InlineData(StartupTaskState.EnabledByPolicy, true)]
    [InlineData(StartupTaskState.Disabled, false)]
    [InlineData(StartupTaskState.DisabledByUser, false)]
    [InlineData(StartupTaskState.DisabledByPolicy, false)]
    public void Only_an_enabled_task_counts_as_on(StartupTaskState state, bool on) => Assert.Equal(on, Startup.IsOn(state));

    [Fact]
    public void The_startup_switch_explains_when_Windows_does_not_follow_it()
    {
        Assert.Null(Startup.Problem(StartupTaskState.Enabled, wanted: true));
        Assert.Null(Startup.Problem(StartupTaskState.Disabled, wanted: false));
        Assert.Null(Startup.Problem(StartupTaskState.DisabledByUser, wanted: false));
        Assert.Contains("Settings › Apps › Startup", Startup.Problem(StartupTaskState.DisabledByUser, wanted: true));
        Assert.Contains("policy", Startup.Problem(StartupTaskState.DisabledByPolicy, wanted: true));
        Assert.Contains("policy", Startup.Problem(StartupTaskState.EnabledByPolicy, wanted: false));
        Assert.NotNull(Startup.Problem(StartupTaskState.Disabled, wanted: true));   // a refusal with no reason still says something
    }

    [Fact]
    public void Hooks_use_the_app_alias_in_the_Store_build_because_its_folder_moves_with_every_update()
    {
        Assert.Equal(@"C:\Users\someone\AppData\Local\Microsoft\WindowsApps\WinOrbit.exe", AgentSetup.HookExe(@"C:\Program Files\WindowsApps\X_2.0.0.0_x64__abc\WinOrbit.exe", true, Local));
        Assert.Equal(@"D:\Apps\WinOrbit\WinOrbit.exe", AgentSetup.HookExe(@"D:\Apps\WinOrbit\WinOrbit.exe", false, Local));
        Assert.Equal("WinOrbit.exe", AgentSetup.HookExe(null, false, Local));
    }

    // ----- live glass in the Store version: Windows' capture permission -----

    [Theory]
    // not packaged: Windows doesn't ask
    [InlineData(false, AppCapabilityAccessStatus.DeniedBySystem, AppCapabilityAccessStatus.DeniedByUser, false, LiveGlass.CaptureStep.Go)]
    [InlineData(true, AppCapabilityAccessStatus.Allowed, AppCapabilityAccessStatus.Allowed, false, LiveGlass.CaptureStep.Go)]
    [InlineData(true, AppCapabilityAccessStatus.Allowed, AppCapabilityAccessStatus.Allowed, true, LiveGlass.CaptureStep.Go)]
    // Windows still has to ask: once
    [InlineData(true, AppCapabilityAccessStatus.UserPromptRequired, AppCapabilityAccessStatus.UserPromptRequired, false, LiveGlass.CaptureStep.Ask)]
    [InlineData(true, AppCapabilityAccessStatus.Allowed, AppCapabilityAccessStatus.UserPromptRequired, false, LiveGlass.CaptureStep.Ask)]
    [InlineData(true, AppCapabilityAccessStatus.UserPromptRequired, AppCapabilityAccessStatus.Allowed, false, LiveGlass.CaptureStep.Ask)]
    [InlineData(true, AppCapabilityAccessStatus.UserPromptRequired, AppCapabilityAccessStatus.UserPromptRequired, true, LiveGlass.CaptureStep.Refused)]
    // a no from the person, the system or a manifest without the capability: no frame round the screen, no live glass
    [InlineData(true, AppCapabilityAccessStatus.Allowed, AppCapabilityAccessStatus.DeniedByUser, false, LiveGlass.CaptureStep.Refused)]
    [InlineData(true, AppCapabilityAccessStatus.DeniedBySystem, AppCapabilityAccessStatus.Allowed, false, LiveGlass.CaptureStep.Refused)]
    [InlineData(true, AppCapabilityAccessStatus.UserPromptRequired, AppCapabilityAccessStatus.NotDeclaredByApp, false, LiveGlass.CaptureStep.Refused)]
    public void The_Store_version_asks_Windows_once_before_capturing_and_never_runs_with_a_frame(
        bool packaged, AppCapabilityAccessStatus programmatic, AppCapabilityAccessStatus borderless, bool asked, LiveGlass.CaptureStep expected) =>
        Assert.Equal(expected, LiveGlass.CaptureDecision(packaged, programmatic, borderless, asked));

    // ----- the manifest template (packaging/msix/AppxManifest.xml) agrees with the code -----

    private static readonly XNamespace Foundation = "http://schemas.microsoft.com/appx/manifest/foundation/windows10";
    private static readonly XNamespace DesktopNs = "http://schemas.microsoft.com/appx/manifest/desktop/windows10";
    private static XDocument Template() => XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "AppxManifest.xml"));

    [Fact]
    public void The_manifest_declares_the_startup_task_the_code_asks_for_switched_off_by_default()
    {
        var task = Template().Descendants(DesktopNs + "StartupTask").Single();
        Assert.Equal(Startup.TaskId, (string?)task.Attribute("TaskId"));
        Assert.Equal("false", (string?)task.Attribute("Enabled"));   // starting at sign-in is the person's choice
        Assert.Equal("WinOrbit.exe", (string?)task.Parent!.Attribute("Executable"));
    }

    [Fact]
    public void The_manifest_declares_the_alias_hooks_run()
    {
        var alias = Template().Descendants(DesktopNs + "ExecutionAlias").Single();
        Assert.Equal(Path.GetFileName(AgentSetup.HookExe(null, true, Local)), (string?)alias.Attribute("Alias"));
    }

    [Fact]
    public void The_default_package_can_change_Windows_settings_and_asks_for_the_capability_that_needs()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "AppxManifest.xml"));
        Assert.True(AppPackage.RegistryWritesReachWindows(text));
        var caps = Template().Descendants().Where(e => e.Name.LocalName == "Capability").Select(e => (string?)e.Attribute("Name")).ToList();
        Assert.Contains("runFullTrust", caps);
        Assert.Contains("unvirtualizedResources", caps);
        // tools/build-msix.ps1 -Virtualized cuts the marked blocks; both must be marked or the package is invalid.
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(text, @"<!-- unvirtualized -->(?s:.*?)<!-- /unvirtualized -->").Count);
    }

    [Fact]
    public void The_manifest_runs_the_same_exe_as_a_full_trust_desktop_app_on_Windows_10_2004_or_later()
    {
        var doc = Template();
        var app = doc.Descendants(Foundation + "Application").Single();
        Assert.Equal("WinOrbit.exe", (string?)app.Attribute("Executable"));
        Assert.Equal("Windows.FullTrustApplication", (string?)app.Attribute("EntryPoint"));
        var family = doc.Descendants(Foundation + "TargetDeviceFamily").Single();
        Assert.Equal("10.0.19041.0", (string?)family.Attribute("MinVersion"));   // the same as the installer's MinVersion
    }

    [Fact]
    public void The_build_script_fills_in_every_value_in_double_braces()
    {
        // tools/build-msix.ps1 replaces exactly these and refuses to pack if any {{ is left (a comment counts too).
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "AppxManifest.xml"));
        var known = new[] { "{{IdentityName}}", "{{Publisher}}", "{{PublisherDisplayName}}", "{{Version}}", "{{Architecture}}" };
        foreach (var token in known) text = text.Replace(token, "x");
        Assert.DoesNotContain("{{", text);
    }

    [Fact]
    public void Every_logo_the_manifest_names_has_a_100_percent_picture()
    {
        var assets = Path.Combine(RepoRoot(), "packaging", "msix", "Assets");
        var names = Template().Descendants().SelectMany(e => e.Attributes().Select(a => a.Value).Append(e.HasElements ? "" : e.Value))
            .Where(v => v.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        Assert.Equal(5, names.Count);   // StoreLogo, Square150x150Logo, Square44x44Logo, Wide310x150Logo, SmallTile
        foreach (var name in names)
        {
            Assert.StartsWith(@"Assets\", name);
            var scaled = Path.GetFileNameWithoutExtension(name) + ".scale-100.png";
            Assert.True(File.Exists(Path.Combine(assets, scaled)), $"{scaled} is missing from packaging/msix/Assets");
        }
    }

    [Theory]
    [InlineData("if CurStep = ssInstall then")]
    [InlineData("if CurUninstallStep = usUninstall then")]
    public void Setup_and_the_uninstaller_first_close_a_running_copy(string step)
    {
        var script = File.ReadAllText(Path.Combine(RepoRoot(), "installer", "WinOrbit.iss"));
        var at = script.IndexOf(step, StringComparison.Ordinal);
        Assert.True(at > 0);
        var next = script[at..].Split('\n').Skip(1).Select(l => l.Trim()).First(l => l is not ("begin" or "") && !l.StartsWith("//"));
        Assert.Equal("CloseRunningCopy();", next);
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "WinOrbit.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("WinOrbit.sln not found above " + AppContext.BaseDirectory);
    }
}
