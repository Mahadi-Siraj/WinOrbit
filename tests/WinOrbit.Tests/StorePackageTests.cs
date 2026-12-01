using System.IO;
using System.Xml.Linq;
using Windows.ApplicationModel;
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
    public void The_Store_build_never_checks_for_updates_itself()
    {
        Assert.True(Updates.CheckAllowed(selfUpdating: true, updateCheck: true, networkAllowed: true));
        Assert.False(Updates.CheckAllowed(selfUpdating: false, updateCheck: true, networkAllowed: true));
        Assert.False(Updates.CheckAllowed(true, updateCheck: false, networkAllowed: true));
        Assert.False(Updates.CheckAllowed(true, true, networkAllowed: false));
        Assert.True(Updates.SelfUpdating);   // tests don't run from a package
    }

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
}
