using System.IO;
using WinOrbit.WindowsIntegration;
using Xunit;

namespace WinOrbit.Tests;

public sealed class WindowsRecoveryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("winorbit-recovery-").FullName;
    private string FileName => Path.Combine(_root, "originals.json");
    private WindowsRecovery Recovery => new(FileName);
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void Durably_records_every_original_before_the_first_change_and_keeps_it()
    {
        int a = 1, b = 0;
        var first = new Tweak { Id = "first", Read = () => a, Write = v =>
        {
            var before = Recovery.Read();
            Assert.Equal(1, before.Values["first"]);
            Assert.Equal(0, before.Values["second"]);
            Assert.Equal("#438EF1", before.AccentColor);
            a = v;
        } };
        var second = new Tweak { Id = "second", Read = () => b, Write = v => b = v };
        Recovery.Apply([(first, 0), (second, 1)], () => "#438EF1", () => { });
        Recovery.Apply([(first, 0)]);
        Assert.Equal(0, a);
        Assert.Equal(1, b);
        Assert.Equal(1, Recovery.Read().Values["first"]);
    }

    [Fact]
    public void No_windows_call_if_saving_fails()
    {
        // A directory in place of the destination reliably blocks the write even for privileged test runners.
        bool changed = false;
        var tweak = new Tweak { Id = "mode", Read = () => { Directory.CreateDirectory(FileName); return 0; }, Write = _ => changed = true };
        Assert.Throws<IOException>(() => Recovery.Apply([(tweak, 1)]));
        Directory.Delete(FileName);
        Assert.Throws<IOException>(() => Recovery.ApplyWallpaper(() => { Directory.CreateDirectory(FileName); return "old"; }, () => changed = true));
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
        Assert.False(changed);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"Values\":null}")]
    public void A_damaged_recovery_record_is_never_replaced(string contents)
    {
        File.WriteAllText(FileName, contents);
        bool called = false;
        var tweak = new Tweak { Id = "mode", Write = _ => called = true };
        Assert.Throws<InvalidDataException>(() => Recovery.Apply([(tweak, 1)]));
        Assert.False(called);
        Assert.Equal(contents, File.ReadAllText(FileName));
    }

    [Fact]
    public void Failed_or_unrecognised_original_read_aborts_the_entire_batch()
    {
        var first = new Tweak { Id = "one", Write = _ => throw new Exception("Should not write") };
        var second = new Tweak { Id = "two", Read = () => -1 };
        Assert.Throws<InvalidDataException>(() => Recovery.Apply([(first, 1), (second, 0)]));
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void Windows_picks_the_accent_itself_again_if_it_did_before()
    {
        var auto = "1";
        Recovery.Apply([], () => "#162233", () => auto = "0", () => auto);
        Recovery.Apply([], () => "#445566", () => auto = "0", () => auto);   // a second change keeps the first original
        var said = new List<string>();
        Assert.Equal(1, Recovery.Restore([], hex => { said.Add(hex); auto = "0"; }, _ => true, null, v => { said.Add(v); auto = v; }).Restored);
        Assert.Equal(["#162233", "1"], said);
        Assert.Equal("1", auto);
    }

    [Fact]
    public void Retry_restores_only_failed_settings_and_archives_after_success()
    {
        bool reject = false;
        int attempts = 0;
        var a = new Tweak { Id = "one", Write = _ => attempts++ };
        var b = new Tweak { Id = "two", Write = _ => { if (reject) throw new IOException(); } };
        Recovery.Apply([(a, 1), (b, 1)], () => "#162233", () => { });
        Recovery.ApplyWallpaper(() => "saved.png", () => { });
        reject = true;
        var first = Recovery.Restore([a, b], _ => { }, _ => false);
        Assert.Equal(new WindowsRecovery.Result(2, 2), first);
        var pending = Recovery.Read();
        Assert.Equal("two", Assert.Single(pending.Values).Key);
        Assert.Null(pending.AccentColor);
        Assert.Equal("saved.png", pending.Wallpaper);
        Assert.Empty(Directory.GetFiles(_root, "*.restored-*"));
        reject = false;
        var retry = Recovery.Restore([a, b], _ => throw new Exception(), path => path == "saved.png");
        Assert.Equal(new WindowsRecovery.Result(2, 0), retry);
        Assert.Equal(2, attempts);
        Assert.False(File.Exists(FileName));
        Assert.Single(Directory.GetFiles(_root, "*.restored-*"));
    }

    [Fact]
    public void Unavailable_tweaks_remain_pending_after_restart()
    {
        Recovery.Apply([(new Tweak { Id = "not-installed" }, 1)]);
        Assert.Equal(new WindowsRecovery.Result(0, 1), Recovery.Restore([], _ => { }, _ => true));
        Assert.True(File.Exists(FileName));
    }

    [Fact]
    public void A_deleted_original_wallpaper_is_reported_once_and_then_makes_room_for_a_new_original()
    {
        var gone = Path.Combine(_root, "deleted.png");
        Recovery.ApplyWallpaper(() => gone, () => { });
        var result = Recovery.Restore([], _ => { }, File.Exists, WindowsRecovery.Gone);
        Assert.Equal(new WindowsRecovery.Result(0, 0, 1), result);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("no longer exists", result.Message);
        Assert.False(File.Exists(FileName));
        Assert.Equal(default, Recovery.Restore([], _ => { }, File.Exists, WindowsRecovery.Gone));
        Recovery.ApplyWallpaper(() => "later.png", () => { });
        Assert.Equal("later.png", Recovery.Read().Wallpaper);
    }

    [Fact]
    public void A_deleted_wallpaper_does_not_drop_another_setting_that_failed()
    {
        Recovery.Apply([(new Tweak { Id = "one", Write = _ => { } }, 1)]);
        Recovery.ApplyWallpaper(() => Path.Combine(_root, "deleted.png"), () => { });
        var tweak = new Tweak { Id = "one", Write = _ => throw new IOException() };
        var result = Recovery.Restore([tweak], _ => { }, _ => false, WindowsRecovery.Gone);
        Assert.Equal(new WindowsRecovery.Result(0, 1, 1), result);
        Assert.Equal(1, result.ExitCode);
        Assert.Equal("one", Assert.Single(Recovery.Read().Values).Key);
        Assert.Null(Recovery.Read().Wallpaper);
    }

    [Fact]
    public void A_wallpaper_Windows_refuses_stays_pending()
    {
        var image = Path.Combine(_root, "here.png");
        File.WriteAllText(image, "");
        Recovery.ApplyWallpaper(() => image, () => { });
        var result = Recovery.Restore([], _ => { }, _ => false, WindowsRecovery.Gone);
        Assert.Equal(new WindowsRecovery.Result(0, 1), result);
        Assert.Equal(1, result.ExitCode);
        Assert.Equal(image, Recovery.Read().Wallpaper);
    }

    [Fact]
    public void A_plain_colour_desktop_is_an_original_that_restores()
    {
        Recovery.ApplyWallpaper(() => "", () => { });
        string? set = null;
        Assert.Equal(new WindowsRecovery.Result(1, 0), Recovery.Restore([], _ => { }, path => { set = path; return true; }, WindowsRecovery.Gone));
        Assert.Equal("", set);
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void Only_a_picture_missing_from_a_connected_drive_counts_as_gone()
    {
        Assert.True(WindowsRecovery.Gone(Path.Combine(_root, "no-folder", "a.png")));
        Assert.False(WindowsRecovery.Gone(""));
        var used = DriveInfo.GetDrives().Select(d => char.ToUpperInvariant(d.Name[0])).ToHashSet();
        var free = Enumerable.Range('D', 23).Select(c => (char)c).First(c => !used.Contains(c));
        Assert.False(WindowsRecovery.Gone($@"{free}:\wallpapers\a.png"));
    }
}
