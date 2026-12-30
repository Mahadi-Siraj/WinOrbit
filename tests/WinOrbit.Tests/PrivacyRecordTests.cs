using System.Diagnostics;
using Microsoft.Win32;
using WinOrbit.Island;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class PrivacyRecordTests
{
    [Fact]
    public void Every_new_use_of_the_camera_is_told_once_also_late()
    {
        var told = new HashSet<string>();
        Assert.Equal(('l', "Maps"), IslandWindow.NewUse(told, [], [], ["Maps"], true));
        Assert.Null(IslandWindow.NewUse(told, [], [], ["Maps"], true));
        // A camera that starts while the location is in use, with the island open: said once it is closed.
        Assert.Null(IslandWindow.NewUse(told, ["Zoom"], [], ["Maps"], false));
        Assert.Equal(('c', "Zoom"), IslandWindow.NewUse(told, ["Zoom"], [], ["Maps"], true));
        Assert.Null(IslandWindow.NewUse(told, [], [], [], true));
        Assert.Equal(('c', "Zoom"), IslandWindow.NewUse(told, ["Zoom"], [], [], true));   // gone and back: told again
    }

    private static readonly DateTime Since = new(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);
    private const string Brave = @"C:\Program Files\Brave\brave.exe", Key = "C:#Program Files#Brave#brave.exe";
    private const string Phone = @"C:\Program Files\WindowsApps\5319275A.WhatsAppDesktop_2.2.0.0_x64__cv1g1gvanyjgm\WhatsApp.exe";

    [Fact]
    public void A_record_counts_while_the_app_that_made_it_runs()
    {
        Assert.True(PrivacyIndicator.StillOn(Key, false, Since, [new(Phone, Since), new(Brave.ToUpperInvariant(), Since.AddHours(-1))]));
        Assert.True(PrivacyIndicator.StillOn("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", true, Since, [new(Phone, Since.AddMinutes(-1))]));
    }

    [Fact]
    public void A_record_left_by_a_crash_does_not()
    {
        Assert.False(PrivacyIndicator.StillOn(Key, false, Since, []));
        Assert.False(PrivacyIndicator.StillOn(Key, false, Since, [new(Phone, Since.AddHours(-1))]));
        Assert.False(PrivacyIndicator.StillOn(Key, false, Since, [new(Brave, Since.AddMinutes(5))]));   // opened again afterwards
    }

    [Theory]
    [InlineData(Phone, "5319275A.WhatsAppDesktop_cv1g1gvanyjgm")]
    [InlineData(@"C:\Windows\SystemApps\Microsoft.Windows.Search_cw5n1h2txyewy\SearchHost.exe", "Microsoft.Windows.Search_cw5n1h2txyewy")]
    [InlineData(Brave, "")]
    [InlineData(@"C:\Users\x\AppData\Local\Microsoft\WindowsApps\python.exe", "")]
    [InlineData("", "")]
    public void The_package_is_read_from_the_folder(string path, string family) => Assert.Equal(family, PrivacyIndicator.Family(path));

    /// <summary>The same through the registry, in a store of the test's own.</summary>
    [Fact]
    public void Only_a_running_app_is_named()
    {
        const string test = "winorbit-test";
        var store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + test;
        try
        {
            void Put(string exe, DateTime start) { using var k = Registry.CurrentUser.CreateSubKey(store + @"\NonPackaged\" + exe.Replace('\\', '#')); k.SetValue("LastUsedTimeStart", start.ToFileTimeUtc(), RegistryValueKind.QWord); k.SetValue("LastUsedTimeStop", 0L, RegistryValueKind.QWord); }
            Put(Brave + "x", DateTime.UtcNow);
            Assert.Empty(PrivacyIndicator.InUse(test));
            Put(Environment.ProcessPath!, DateTime.UtcNow);
            Assert.Single(PrivacyIndicator.InUse(test));
            using var self = Process.GetCurrentProcess();
            Put(Environment.ProcessPath!, self.StartTime.ToUniversalTime().AddDays(-1));
            // Another copy of the test program may be older than that; this one isn't.
            Assert.False(PrivacyIndicator.StillOn(Environment.ProcessPath!, false, self.StartTime.ToUniversalTime().AddDays(-1), [new(Environment.ProcessPath!, self.StartTime.ToUniversalTime())]));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(store, false); }
    }

    [Fact]
    public void A_packaged_app_that_is_named_already_is_left_out()
    {
        const string test = "winorbit-test-packaged", package = "5319275A.WhatsAppDesktop_cv1g1gvanyjgm";
        var store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + test;
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(store + "\\" + package)) { k.SetValue("LastUsedTimeStart", Since.ToFileTimeUtc(), RegistryValueKind.QWord); k.SetValue("LastUsedTimeStop", 0L, RegistryValueKind.QWord); }
            var running = new Lazy<List<PrivacyIndicator.Running>>(() => [new(Phone, Since.AddMinutes(-1))]);
            Assert.Equal("WhatsAppDesktop", Assert.Single(PrivacyIndicator.InUse(test, running)));
            Assert.Empty(PrivacyIndicator.InUse(test, running, f => f == PrivacyIndicator.Family(Phone)));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(store, false); }
    }
}
