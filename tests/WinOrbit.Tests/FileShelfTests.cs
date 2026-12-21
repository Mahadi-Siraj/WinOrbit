using WinOrbit.Island;
using Xunit;

namespace WinOrbit.Tests;

public class FileShelfTests
{
    [Fact]
    public void Forty_first_file_never_evicts_the_screenshot_and_duplicate_drops_do_not_move_it()
    {
        var shelf = new FileShelf();
        var changes = 0;
        shelf.Changed += () => changes++;
        Assert.Equal(1, shelf.Add(["shot.png"]));
        Assert.Equal(40, shelf.Add(Enumerable.Range(0, 40).Select(i => $"file-{i}")));
        Assert.Equal(0, shelf.Add(["SHOT.PNG", "shot.png", ""]));
        Assert.Equal(2, changes);
        Assert.Equal(41, shelf.Paths.Count);
        Assert.Equal("shot.png", shelf.Paths[^1]);
        Assert.Equal("file-0", shelf.Paths[0]);
    }

    [Fact]
    public void Offline_references_survive_until_explicit_removal()
    {
        var shelf = new FileShelf();
        shelf.Add(["offline/a.png", "offline/b.png", "offline/a.png"]);
        Assert.Equal(["offline/a.png", "offline/b.png"], shelf.Paths);
        shelf.Remove("offline/b.png");
        Assert.Equal("offline/a.png", Assert.Single(shelf.Paths));
        shelf.Clear();
        Assert.Empty(shelf.Paths);
    }
}
