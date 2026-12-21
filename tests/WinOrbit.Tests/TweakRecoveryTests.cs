using System.IO;
using WinOrbit.WindowsIntegration;
using Xunit;

namespace WinOrbit.Tests;

[Collection("Local storage")]
public sealed class TweakRecoveryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("winorbit-restore-").FullName;
    private string Backup => Path.Combine(_dir, "originals.json");
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Failed_batch_backup_blocks_every_write_and_keeps_previous_originals()
    {
        var journal = new TweakRecovery(Backup);
        var writes = 0;
        var first = new Tweak { Id = "one", Read = () => 7 };
        journal.Change([first], () => { });
        var original = File.ReadAllBytes(Backup);
        Directory.CreateDirectory(Backup + ".tmp"); // force the real atomic writer to fail
        Assert.Throws<IOException>(() => journal.Change([first, new Tweak { Id = "two" }],
            () => writes++, () => "#123456", () => "test.png"));
        Assert.Equal(0, writes);
        Assert.Equal(original, File.ReadAllBytes(Backup));
    }

    [Theory]
    [InlineData("bad json")]
    [InlineData("{}")]
    [InlineData("{\"Values\":null}")]
    public void Corrupt_baseline_never_means_first_run(string contents)
    {
        File.WriteAllText(Backup, contents);
        var writes = 0;
        Assert.Throws<InvalidDataException>(() => new TweakRecovery(Backup).Change([], () => writes++, () => "#abcdef"));
        Assert.Equal(0, writes);
        Assert.Equal(contents, File.ReadAllText(Backup));
    }

    [Fact]
    public void Only_failed_originals_are_retried_after_reopening()
    {
        var calls = new List<string>();
        var value = 1;
        var fail = true;
        var first = new Tweak { Id = "a", Read = () => value, Write = v => calls.Add($"a{v}") };
        var second = new Tweak { Id = "b", Read = () => 2, Write = v =>
        {
            calls.Add($"b{v}");
            if (fail) throw new IOException("busy");
        } };
        var wp = Path.Combine(_dir, "photo.png");
        var recovery = new TweakRecovery(Backup);
        recovery.Change([first, second], () => value = 3, () => "#123456", () => wp);
        recovery.Change([first], () => value = 4);
        var result = recovery.Restore([first, second], calls.Add, _ => throw new Exception("should not run"));
        Assert.Equal(2, result.Restored);
        Assert.Equal(2, result.Problems.Count);
        Assert.Equal(["a1", "b2", "#123456"], calls);
        var reopened = new TweakRecovery(Backup);
        Assert.Equal("busy", reopened.Load().Failures["b"]);
        Assert.Equal(2, reopened.Load().Count);
        File.WriteAllText(wp, "synthetic");
        fail = false;
        calls.Clear();
        result = reopened.Restore([first, second], calls.Add, _ => false);
        Assert.Equal(["b2"], calls);
        Assert.Single(result.Problems);
        Assert.Equal(1, result.Restored);
        var retry = new TweakRecovery(Backup).Restore([], calls.Add, file => file == wp);
        Assert.Empty(retry.Problems);
        Assert.Equal(1, retry.Restored);
        Assert.False(File.Exists(Backup));
    }

    [Fact]
    public void Legacy_backup_keeps_unknown_entries_and_failed_accent()
    {
        File.WriteAllText(Backup, """{"Values":{"future":2},"AccentColor":"#abcdef"}""");
        var journal = new TweakRecovery(Backup);
        var result = journal.Restore([], _ => throw new IOException("refused"), _ => true);
        Assert.Equal(0, result.Restored);
        Assert.Equal(2, result.Problems.Count);
        Assert.Equal(2, journal.Load().Count);
    }

    [Fact]
    public void Unreadable_setting_prevents_a_partial_batch()
    {
        var bad = new Tweak { Id = "bad", Read = () => throw new IOException("unavailable") };
        var writes = 0;
        Assert.Throws<IOException>(() => new TweakRecovery(Backup).Change([new Tweak { Id = "ok" }, bad], () => writes++));
        Assert.Equal(0, writes);
        Assert.False(File.Exists(Backup));
    }

    [Fact]
    public void Failed_checkpoint_stops_the_restore_without_losing_the_last_copy()
    {
        var writes = 0;
        var settings = new[] { "first", "second" }.Select(id => new Tweak { Id = id, Write = _ => writes++ }).ToList();
        var recovery = new TweakRecovery(Backup);
        recovery.Change(settings, () => { });
        Directory.CreateDirectory(Backup + ".tmp");
        Assert.Throws<IOException>(() => recovery.Restore(settings, _ => { }, _ => true));
        Assert.Equal(1, writes);
        Assert.Equal(2, recovery.Load().Count);
    }
}
