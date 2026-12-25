using System.Text.Json;
using WinOrbit.Core;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public class LauncherFileTests
{
    private static readonly DateTime Now = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);
    private static FileSearch.Found F(string path, int days = 200, bool folder = false) => new(path, folder, Now.AddDays(-days));

    [Theory]
    [InlineData("file budget", "budget")]
    [InlineData("Files  Budget 2026 ", "Budget 2026")]
    [InlineData("file", null)]
    [InlineData("file ", null)]
    [InlineData("filezilla", null)]
    [InlineData("budget", null)]
    public void The_word_file_looks_only_among_files(string typed, string? name) => Assert.Equal(name, FileSearch.Term(typed));

    [Theory]
    [InlineData("x' OR 1=1 --")]
    [InlineData("\"*\") OR CONTAINS(\"a")]
    [InlineData("%_[a-z]%")]
    [InlineData("a;DROP b")]
    public void Nothing_typed_can_change_the_question(string typed)
    {
        Assert.All(FileSearch.Words(typed), w => Assert.All(w, c => Assert.True(char.IsLetterOrDigit(c))));
        foreach (var inside in new[] { false, true })
        {
            var words = FileSearch.Words(typed);
            var plain = FileSearch.Question([.. words.Select(_ => "w")], inside);
            var asked = FileSearch.Question(words, inside);
            Assert.Equal(plain.Count(c => c is '\'' or '"' or '%' or '('), asked.Count(c => c is '\'' or '"' or '%' or '('));
        }
    }

    [Fact]
    public void A_letter_or_two_is_too_little_to_look_for()
    {
        Assert.False(FileSearch.Worth("ab"));
        Assert.False(FileSearch.Worth("??? !"));
        Assert.True(FileSearch.Worth("abc"));
        Assert.False(FileSearch.Worth("预"));
        Assert.True(FileSearch.Worth("预算"));
        Assert.True(FileSearch.Worth("cv 26"));
        Assert.Equal(6, FileSearch.Words("a b c d e f g h").Length);
    }

    [Theory]
    [InlineData("budget", "budget")]
    [InlineData("file budget", "budget")]
    [InlineData("clip budget", null)]
    [InlineData("shelf budget", null)]
    [InlineData("/task buy milk", null)]
    [InlineData("bu", null)]
    public void Only_ordinary_searches_ask_Windows(string typed, string? name) => Assert.Equal(name, LauncherWindow.AskFor(typed));

    [Fact]
    public void The_best_name_comes_first_and_the_newer_of_two()
    {
        var best = FileSearch.Best("budget", [F(@"C:\a\my budget old.xlsx"), F(@"C:\a\Budget.xlsx", 300), F(@"C:\b\Budget.xlsx", 1), F(@"C:\a\other.xlsx")], 5, [], Now);
        Assert.Equal([@"C:\b\Budget.xlsx", @"C:\a\Budget.xlsx", @"C:\a\my budget old.xlsx"], best.Select(f => f.Path));
        Assert.Single(FileSearch.Best("budget", best, 1, [], Now));
        Assert.Equal(@"C:\a\report.pdf", FileSearch.Best("report.pdf", [F(@"C:\a\report.docx.pdf", 1), F(@"C:\a\report.pdf")], 5, [], Now)[0].Path);
    }

    [Fact]
    public void Accents_do_not_hide_a_file() => Assert.Single(FileSearch.Best("resume", [F(@"C:\a\Résumé.docx")], 5, [], Now));

    [Theory]
    [InlineData("file:C:/Users/Public/Documents/100% done.txt", @"C:\Users\Public\Documents\100% done.txt")]
    [InlineData("file:///D:/a", @"D:\a")]
    [InlineData("file://server/share/a b", @"\\server\share\a b")]
    [InlineData("mapi://x", "")]
    public void The_index_gives_an_address(string url, string path) => Assert.Equal(path, FileSearch.FromUrl(url));

    [Fact]
    public void Files_already_listed_shortcuts_and_lock_files_are_left_out()
    {
        var best = FileSearch.Best("plan", [F(@"C:\a\plan.docx"), F(@"C:\a\plan.lnk"), F(@"C:\a\~$plan.docx"), F(@"C:\b\Plan.txt")], 5, [@"c:\A\PLAN.docx"], Now);
        Assert.Equal(@"C:\b\Plan.txt", Assert.Single(best).Path);
    }

    [Fact]
    public void Folders_that_programs_fill_come_last()
    {
        Assert.True(FileSearch.Buried(@"C:\code\app\node_modules\x\guide.md"));
        Assert.True(FileSearch.Buried(@"C:\code\.git\guide.md"));
        Assert.False(FileSearch.Buried(@"C:\Users\me\Documents\bin.txt"));
        var best = FileSearch.Best("guide", [F(@"C:\code\node_modules\guide.md", 0), F(@"C:\docs\guide.md", 900)], 5, [], Now);
        Assert.Equal(@"C:\docs\guide.md", best[0].Path);
    }

    [Theory]
    [InlineData(@"C:\Users\me\Documents\School\plan.docx", "Documents › School")]
    [InlineData(@"C:\Users\me\plan.docx", "Your user folder")]
    [InlineData(@"C:\Users\meg\plan.docx", "C: › Users › meg")]
    [InlineData(@"D:\a\b\c\d\e\plan.docx", "D: › … › d › e")]
    public void It_says_where_a_file_is(string path, string where) => Assert.Equal(where, FileSearch.Where(path, @"C:\Users\me"));

    [Fact]
    public void Programs_and_scripts_are_shown_not_started()
    {
        Assert.All(new[] { @"C:\d\setup.EXE", @"C:\d\a.bat", @"C:\d\a.ps1", @"C:\d\a.reg", @"C:\d\a.js" }, p => Assert.True(FileSearch.Runs(p)));
        Assert.All(new[] { @"C:\d\a.pdf", @"C:\d\a.docx", @"C:\d\a.png", @"C:\d\a" }, p => Assert.False(FileSearch.Runs(p)));
        Assert.Equal(["folder", "path"], ResultActions.Fitting(ItemKind.File, @"C:\d\a.pdf", false));
        Assert.DoesNotContain("admin", ResultActions.Fitting(ItemKind.File, @"C:\d\setup.exe", false));
    }

    [Fact]
    public void Old_settings_find_files_too_and_the_choice_is_kept()
    {
        Assert.True(JsonSerializer.Deserialize<GeneralSettings>("{}")!.LauncherFiles);
        Assert.False(JsonSerializer.Deserialize<GeneralSettings>("""{"LauncherFiles":false}""")!.LauncherFiles);
    }
}
