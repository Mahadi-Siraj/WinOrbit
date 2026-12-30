using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>WinOrbit in other languages: which one is chosen, what a missing or broken line does, and that every shipped file is whole.</summary>
[Collection(DataFolderTests.Name)]
public partial class LangTests
{
    public static TheoryData<string> Shipped => [.. Lang.All.Select(l => l.Code).Where(c => c != "en")];

    /// <summary>The texts the app shows, as <c>tools\words</c> last collected them.</summary>
    private static readonly string[] Texts = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "words.json")))!;

    [Theory]
    [InlineData("auto", "es-MX", "es")]
    [InlineData("auto", "en-GB", "en")]
    [InlineData("auto", "ar-SA", "en")]      // not spoken yet
    [InlineData(null, "es", "es")]
    [InlineData("en", "es-ES", "en")]        // the choice wins over Windows
    [InlineData("ES", "en-US", "es")]
    [InlineData("klingon", "en-US", "en")]
    [InlineData("", "", "en")]
    public void The_language_asked_for_wins_then_the_one_of_windows(string? asked, string windows, string expected) =>
        Assert.Equal(expected, Lang.Pick(asked, windows));

    [Fact]
    public void A_file_of_your_own_can_be_chosen_but_never_by_itself()
    {
        Assert.Equal("tlh", Lang.Pick("tlh", "en-US", ["tlh"]));
        Assert.Equal("en", Lang.Pick("auto", "tlh", ["tlh"]));
        Assert.Contains(Lang.Choices(["tlh"]), l => l.Code == "tlh");
        Assert.Single(Lang.Choices(["es"]), l => l.Code == "es");   // adding to a known language is not a second one
        Assert.Equal("auto", Lang.Choices([])[0].Code);
    }

    [Theory]
    [InlineData("es", true)]
    [InlineData("pt-BR", true)]
    [InlineData("..", false)]
    [InlineData("a", false)]
    [InlineData("es\\x", false)]
    [InlineData("averyverylongname", false)]
    public void Only_a_plain_code_is_a_language_file(string name, bool ok) => Assert.Equal(ok, Lang.IsCode(name));

    [Theory]
    [InlineData("es", 1, 0)]
    [InlineData("es", 0, 1)]
    [InlineData("pl", 1, 0)]
    [InlineData("pl", 3, 1)]
    [InlineData("pl", 12, 2)]
    [InlineData("pl", 22, 1)]
    [InlineData("pl", 5, 2)]
    [InlineData("ru", 21, 0)]
    [InlineData("ru", 11, 2)]
    [InlineData("cs", 4, 1)]
    [InlineData("cs", 5, 2)]
    [InlineData("ro", 19, 1)]
    [InlineData("ro", 20, 2)]
    public void Plurals_follow_the_language(string code, long n, int form) => Assert.Equal(form, Lang.PluralForm(code, n));

    [Fact]
    public void The_form_goes_with_the_number_in_the_sentence()
    {
        Assert.Equal("{0} pliki", Lang.Form("{0} plik¦{0} pliki¦{0} plików", [3], "pl"));
        Assert.Equal("{0}: {1} plików", Lang.Form("{0}: {1} plik¦{0}: {1} pliki¦{0}: {1} plików", ["Pulpit", 7L], "pl"));
        Assert.Equal("dwie", Lang.Form("jedna¦dwie", [9], "pl"));   // fewer forms than the language has
        Assert.Equal("nothing to choose", Lang.Form("nothing to choose", [9], "pl"));
    }

    [Theory]
    [InlineData("""{"General":{"Language":"es"}}""", "es")]
    [InlineData("""{"General":{"Language":5}}""", null)]
    [InlineData("""{"General":null}""", null)]
    [InlineData("[1]", null)]
    [InlineData("not json", null)]
    [InlineData("", null)]
    public void The_choice_is_read_from_the_settings_file_or_left_alone(string json, string? expected)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, json);
            Assert.Equal(expected, Lang.Asked(file));
            File.WriteAllText(file, json, new System.Text.UTF8Encoding(true));
            Assert.Equal(expected, Lang.Asked(file));
        }
        finally { File.Delete(file); }
        Assert.Null(Lang.Asked(file));
    }

    [Fact]
    public void A_missing_or_broken_line_is_english_never_a_hole() => With("""{"Keep open":"Abierto","{0} of {1} on":"{0} de {1}","{0} files":"{0} {4}","Empty":"","Odd":7}""", () =>
    {
        Assert.Equal("Abierto", Lang.T("Keep open"));
        Assert.Equal("Not there", Lang.T("Not there"));
        Assert.Equal("Empty", Lang.T("Empty"));
        Assert.Equal("Odd", Lang.T("Odd"));
        Assert.Equal("2 de 5", Lang.F($"{2} of {5} on"));
        Assert.Equal("3 files", Lang.F($"{3} files"));     // asks for a value that isn't there
        Assert.True(Lang.Knows("Keep open"));
        Assert.False(Lang.Knows("Not there"));
    });

    [Fact]
    public void A_file_that_is_no_file_leaves_english() => With("nonsense", () =>
    {
        Assert.Equal("Keep open", Lang.T("Keep open"));
    });

    [Fact]
    public void What_an_agent_does_is_said_in_the_language_but_its_own_words_stay() => With("""{"Running the tests":"Probando","Editing {0}":"Editando {0}","Wants to use {0}":"Quiere usar {0}"}""", () =>
    {
        Assert.Equal("Probando", AgentHook.Shown("Running the tests"));
        Assert.Equal("Editando Island.cs", AgentHook.Shown("Editing Island.cs"));
        Assert.Equal("Quiere usar Bash", AgentHook.Shown("Wants to use Bash"));
        Assert.Equal("Shall I go on?", AgentHook.Shown("Shall I go on?"));
    });

    [Theory, MemberData(nameof(Shipped))]
    public void Every_text_is_in_every_language(string code)
    {
        var words = Lang.Shipped(code);
        Assert.NotNull(words);
        var missing = Texts.Where(t => !words.ContainsKey(t)).ToList();
        Assert.True(missing.Count == 0, $"{code} misses {missing.Count}: " + string.Join(" | ", missing.Take(5)));
    }

    /// <summary>Each value once more in the translation, none made up, and the spaces a sentence is glued together with still there.</summary>
    [Theory, MemberData(nameof(Shipped))]
    public void Every_translation_keeps_its_values(string code)
    {
        var wrong = new List<string>();
        foreach (var (english, there) in Lang.Shipped(code)!)
        {
            var forms = there.Split('¦');
            if (forms.Any(f => !Holes(f).SetEquals(Holes(english)))) wrong.Add("values: " + english);
            if (forms.Any(f => Edge(f) != Edge(english))) wrong.Add("spaces: " + english);
            if (there.Contains('—') && !english.Contains('—')) wrong.Add("dash: " + english);
        }
        Assert.True(wrong.Count == 0, $"{code}: {wrong.Count}: " + string.Join(" | ", wrong.Take(8)));

        static HashSet<string> Holes(string s) => [.. Hole().Matches(s.Replace("{{", "").Replace("}}", "")).Select(m => m.Value)];
        static (bool, bool) Edge(string s) => (char.IsWhiteSpace(s[0]), char.IsWhiteSpace(s[^1]));
    }

    [GeneratedRegex(@"\{\d+[^}]*\}")]
    private static partial Regex Hole();

    /// <summary>In Turkish the capital of i is İ, so "instagram" and "Instagram" are different words there unless the comparison says otherwise.</summary>
    [Fact]
    public void Typing_finds_names_whatever_language_it_is_in()
    {
        var was = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = Fmt.Spoken(CultureInfo.GetCultureInfo("tr-TR"), "tr");
            Assert.Single(ClipSearch.Find([new ClipItem { Kind = ClipKind.Text, Text = "INVOICE from Instagram" }], "invoice instagram"));
            Assert.Equal("Desk 1", DeskCommand.FreeName([]));
            Assert.Equal("Desk 2", DeskCommand.FreeName([new SavedDesk { Name = "DESK 1" }]));
        }
        finally { CultureInfo.CurrentCulture = was; }
    }

    /// <summary>Runs with a language file of the user's own, then goes back to English.</summary>
    /// <summary>Names the program compares, saves or looks things up by are English in every language; only what is shown is translated.</summary>
    [Theory]
    [MemberData(nameof(Shipped))]
    public void What_the_program_goes_by_stays_English(string code)
    {
        try
        {
            Lang.Use(code);
            Assert.True(OwnWords.AsksFirst("Restart the PC"));
            Assert.True(OwnWords.AsksFirst(Lang.T("Restart the PC")));
            Assert.Contains(WinOrbit.WindowsIntegration.Tweaks.All, t => t.Name == "App mode");
            Assert.Equal((Island.GlowCue.Low, Island.GlowEdge.Left), GlowCommand.Parse("glow low battery left"));
            Assert.Equal(Island.GlowCue.Low, GlowCommand.Parse("glow " + Lang.T("Low battery"))?.Cue);
            var city = Widgets.WorldClockWidget.Named("Eastern Standard Time", Lang.T("New York"));
            Assert.Equal(("New York", "Eastern Standard Time"), (city.Name, city.Kept));   // picked by its name here, kept without it
        }
        finally { Lang.Use("en"); }
    }

    [Theory]
    [MemberData(nameof(Shipped))]
    public void Tomorrow_is_never_said_as_today(string code)
    {
        try
        {
            Lang.Use(code);
            var date = new DateTime(2026, 6, 21);
            var midsummer = SunDay.Of(date, 69.65, 18.96, TimeZoneInfo.Utc);   // Tromsø, where it doesn't set
            Assert.NotEqual(midsummer.Stays(false), midsummer.Stays(true));
            TimeSpan ten = TimeSpan.FromHours(10), eleven = TimeSpan.FromHours(11);
            foreach (var (today, before) in new[] { (ten, eleven), (eleven, ten), (ten, ten) })
                Assert.NotEqual(SunDay.Change(today, before), SunDay.Change(today, before, true));
        }
        finally { Lang.Use("en"); }
    }

    [Fact]
    public void A_capital_follows_the_language()
    {
        try { Assert.Equal("In 13 days", Lang.Capital("in 13 days")); Assert.Equal("", Lang.Capital("")); }
        finally { Lang.Use("en"); }
    }

    private static void With(string json, Action check)
    {
        Directory.CreateDirectory(Lang.Folder);
        var file = Path.Combine(Lang.Folder, "tlh.json");
        File.WriteAllText(file, json);
        try { Lang.Use("tlh"); check(); }
        finally { Lang.Use("en"); File.Delete(file); }
    }

    [Theory]
    [InlineData("en", "dddd, d MMMM yyyy", "Friday, 25 December 2026")]
    [InlineData("es", "dddd, d MMMM yyyy", "viernes, 25 de diciembre de 2026")]
    [InlineData("pt", "d MMMM", "25 de dezembro")]
    [InlineData("de", "ddd d MMMM", "Fr 25. Dezember")]
    [InlineData("cs", "d MMMM", "25. prosince")]
    [InlineData("fr", "d MMMM yyyy", "25 décembre 2026")]
    [InlineData("ru", "d MMMM", "25 декабря")]
    public void A_date_reads_the_way_the_language_writes_it(string language, string pattern, string said) =>
        Assert.Equal(said, new DateTime(2026, 12, 25).ToString(Fmt.Joined(pattern, language), new CultureInfo(language)));

    [Fact]
    public void A_text_with_a_hint_reads_without_it_in_English()
    {
        Assert.Equal("Light", Lang.T("Light|thin letters"));
        Assert.Equal("Liquid Clear (custom)", new Theme { Name = "Liquid Clear (custom)" }.Shown);
        Assert.Equal("Midnight", new Theme { Name = "Midnight" }.Shown);
    }

    [Theory]
    [InlineData("es")]
    [InlineData("fr")]
    public void A_hidden_Media_Player_stays_hidden_in_another_language(string code)
    {
        try
        {
            Lang.Use(code);
            var shown = Lang.T("Media Player");
            Assert.NotEqual("Media Player", shown);
            Assert.Equal("Media Player", MediaService.Saved(shown));
            Assert.True(MediaService.SameName("Media Player", shown));   // hidden in English
            Assert.True(MediaService.SameName(shown, shown));            // saved by an earlier version
            Assert.False(MediaService.SameName("Spotify", shown));
        }
        finally { Lang.Use("en"); }
    }

    [Fact]
    public void A_notification_of_this_minute_says_so_in_your_language()
    {
        try
        {
            Lang.Use("es");
            var now = DateTimeOffset.Now;
            Assert.Equal("ahora", WinNotifications.When(now, now));
        }
        finally { Lang.Use("en"); }
    }
}
