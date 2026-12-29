using System.IO;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Rainmeter;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class FolderWatchTests
{
    private static void Until(Func<bool> done)
    {
        var end = DateTime.UtcNow.AddSeconds(10);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < end, "waited too long");
            var frame = new DispatcherFrame();
            var t = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            t.Stop();
        }
    }

    [Fact]
    public void A_folder_that_goes_and_comes_back_is_still_watched() => WpfTest.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("winorbit-watch-").FullName;
        var folder = Path.Combine(root, "Screenshots");
        try
        {
            Directory.CreateDirectory(folder);
            var seen = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var made = 0;
            using var watch = new FolderWatch("Test", () => folder, NotifyFilters.FileName, w => w.Created += (_, e) => seen.Enqueue(e.Name!), Dispatcher.CurrentDispatcher, _ => made++);
            watch.Start();
            File.WriteAllText(Path.Combine(folder, "one.png"), "1");
            Until(() => seen.Contains("one.png"));
            Assert.Equal(0, made);

            Directory.Move(folder, Path.Combine(root, "gone"));   // what the Recycle Bin does
            Until(() => watch.Missing);
            Directory.CreateDirectory(folder);
            Until(() => made == 1);
            File.WriteAllText(Path.Combine(folder, "two.png"), "2");
            Until(() => seen.Contains("two.png"));
        }
        finally { Directory.Delete(root, true); }
    });

    [Fact]
    public void A_folder_that_is_not_there_yet_is_noticed_when_it_is_made() => WpfTest.Run(() =>
    {
        var root = Directory.CreateTempSubdirectory("winorbit-watch-").FullName;
        try
        {
            string? made = null;
            using var watch = new FolderWatch("Test", () => Path.Combine(root, "Later"), NotifyFilters.FileName, _ => { }, Dispatcher.CurrentDispatcher, d => made = d);
            watch.Start();
            Assert.True(watch.Missing);
            Directory.CreateDirectory(Path.Combine(root, "Later"));
            Until(() => made is not null);
            Assert.Equal(Path.Combine(root, "Later"), made);
        }
        finally { Directory.Delete(root, true); }
    });

    [Fact]
    public void A_skin_file_an_editor_is_writing_is_still_read()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var editor = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            editor.Write("[Clock]\nActive=1\n"u8);
            editor.Flush();
            Assert.Equal(["Clock"], Ini.Read(path).Sections);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_chosen_language_is_read_from_any_settings_file()
    {
        var path = Path.GetTempFileName();
        try
        {
            string? Asked(string json) { File.WriteAllText(path, json); return Lang.Asked(path); }
            Assert.Equal("de", Asked("{ \"General\": { \"Language\": \"de\" } }"));
            Assert.Equal("de", Asked("{ /* mine */ \"General\": { \"Language\": \"de\", }, }"));
            foreach (var other in new[] { "", "[]", "{", "{}", "{\"General\":3}", "{\"General\":{\"Language\":5}}" }) Assert.Null(Asked(other));
        }
        finally { File.Delete(path); }
        Assert.Null(Lang.Asked(path));
    }
}
