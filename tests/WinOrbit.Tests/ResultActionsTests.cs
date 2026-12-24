using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public class ResultActionsTests
{
    [Theory]
    [InlineData(ItemKind.App, @"C:\Program Files\VideoLAN\VLC\vlc.exe", true, "folder path admin forget")]
    [InlineData(ItemKind.App, @"C:\Tools\setup.msc", false, "folder path")]
    [InlineData(ItemKind.App, null, false, "")]                                   // a Store app
    [InlineData(ItemKind.App, "https://example.org", false, "")]                  // a web app
    [InlineData(ItemKind.Recent, @"D:\Notes\plan.exe", false, "folder path")]     // a file is opened, not started with more rights
    [InlineData(ItemKind.Shelf, @"\\nas\share\a.png", false, "path")]
    [InlineData(ItemKind.Action, @"C:\a.exe", true, "forget")]
    [InlineData(ItemKind.Web, null, false, "")]
    public void Each_result_offers_what_fits(ItemKind kind, string? path, bool used, string expected) =>
        Assert.Equal(expected, string.Join(' ', ResultActions.Fitting(kind, path, used)));

    [Theory]
    [InlineData(@"C:\a b\c.txt", true)]
    [InlineData("C:\\a\" & calc", false)]
    [InlineData("notes.txt", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_whole_paths_reach_Explorer(string? path, bool plain) => Assert.Equal(plain, ResultActions.Plain(path));
}
