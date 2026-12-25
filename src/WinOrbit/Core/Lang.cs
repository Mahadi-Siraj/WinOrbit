using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows.Markup;

namespace WinOrbit;

/// <summary>
/// WinOrbit's own words in another language. The English text is the key: <c>Lang.T("Keep open")</c> looks it up in the
/// chosen language's file and gives the English back when it isn't there, so a missing line is never a hole. The language
/// is picked once, before any window exists; changing it starts WinOrbit again.
/// <para>What the user typed, and names that come from Windows, players or files, never goes through here.</para>
/// </summary>
internal static class Lang
{
    /// <param name="Own">What the language calls itself: that is what somebody looks for in the list.</param>
    internal sealed record Language(string Code, string Own);

    /// <summary>Every language with a file in <c>Languages</c>, after English.</summary>
    internal static readonly IReadOnlyList<Language> All =
    [
        new("en", "English"),
        new("es", "Español"), new("fr", "Français"), new("de", "Deutsch"), new("pt", "Português (Brasil)"),
    ];

    private static Dictionary<string, string>? _words;

    /// <summary>The language in use ("en" unless another one was loaded).</summary>
    internal static string Code { get; private set; } = "en";

    /// <summary>The language Windows shows its own windows in, as it was before WinOrbit chose one.</summary>
    internal static string Windows { get; private set; } = "en";

    internal static bool IsEnglish => _words is null;

    /// <summary>
    /// The text in the chosen language, or itself. "Light|theme" and "Light|weight" both read "Light" in English; what follows
    /// the bar only says which one it is, because most languages have two words for it.
    /// </summary>
    internal static string T(string english) => _words is { } w && w.TryGetValue(english, out var there) ? there
        : english.IndexOf('|') is var bar and > 0 ? english[..bar] : english;

    /// <summary>A sentence with values in it. The key is the sentence with its holes: "{0} of {1} on".</summary>
    internal static string F(FormattableString sentence)
    {
        if (_words is not { } w || !w.TryGetValue(sentence.Format, out var there)) return sentence.ToString();
        try { return string.Format(CultureInfo.CurrentCulture, Form(there, sentence.GetArguments(), Code), sentence.GetArguments()); }
        catch (FormatException) { return sentence.ToString(); }   // a bad line in somebody's own file
    }

    /// <summary>The same words with a capital first, by the rules of the language they are in ("i" is not "I" in Turkish).</summary>
    internal static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.GetCultureInfo(Code)) + text[1..];

    /// <summary>Marks a text that is translated somewhere else, for the tool that collects them.</summary>
    internal static string Key(string english) => english;

    /// <summary>Whether the text is known in the chosen language. Always in English.</summary>
    internal static bool Knows(string english) => _words is null || _words.ContainsKey(english);

    /// <summary>
    /// "{0} plik¦{0} pliki¦{0} plików": the form that goes with the first whole number in the sentence. English makes do
    /// with two sentences, which the code picks between, so only the rest of the plural needs this.
    /// </summary>
    internal static string Form(string text, object?[] values, string code)
    {
        if (!text.Contains('¦')) return text;
        var forms = text.Split('¦');
        var n = values.Select(v => v is int i ? i : v is long l ? l : (long?)null).FirstOrDefault(v => v is not null) ?? 1;
        return forms[Math.Min(PluralForm(code, Math.Abs(n)), forms.Length - 1)];
    }

    /// <summary>0: one, 1: a few, 2: many. Languages with two forms only ever get 0 or 1.</summary>
    internal static int PluralForm(string code, long n) => code switch
    {
        "pl" => n == 1 ? 0 : n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? 1 : 2,
        "ru" or "uk" => n % 10 == 1 && n % 100 != 11 ? 0 : n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14 ? 1 : 2,
        "cs" => n == 1 ? 0 : n is >= 2 and <= 4 ? 1 : 2,
        "ro" => n == 1 ? 0 : n == 0 || n % 100 is >= 1 and <= 19 ? 1 : 2,
        _ => n == 1 ? 0 : 1,
    };

    /// <summary>The language to use: the one asked for, else the one Windows is in if WinOrbit speaks it, else English.</summary>
    /// <param name="own">Codes with a file of the user's own.</param>
    internal static string Pick(string? asked, string windows, IEnumerable<string>? own = null)
    {
        var known = All.Select(l => l.Code).Concat(own ?? []).ToList();
        if (asked is { Length: > 0 } && known.FirstOrDefault(c => c.Equals(asked, StringComparison.OrdinalIgnoreCase)) is { } wanted) return wanted;
        return All.Select(l => l.Code).FirstOrDefault(c => c.Equals(windows, StringComparison.OrdinalIgnoreCase))
            ?? All.Select(l => l.Code).FirstOrDefault(c => c.Split('-')[0].Equals(windows.Split('-')[0], StringComparison.OrdinalIgnoreCase))
            ?? "en";
    }

    /// <summary>Own files: <c>%APPDATA%\WinOrbit\languages\xx.json</c>. One with a known code adds to WinOrbit's own words.</summary>
    internal static string Folder => Path.Combine(Core.Paths.Root, "languages");

    internal static IEnumerable<string> OwnCodes()
    {
        try { return Directory.Exists(Folder) ? [.. Directory.EnumerateFiles(Folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Where(IsCode)] : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>What can be chosen: "auto" (the language of Windows) first, then every language there is a file for, by its own name.</summary>
    internal static IReadOnlyList<Language> Choices(IEnumerable<string> own) =>
        [new("auto", Lang.T("Same as Windows")), .. All, .. own.Where(c => All.All(l => !l.Code.Equals(c, StringComparison.OrdinalIgnoreCase))).Select(c => new Language(c, NameOf(c)))];

    private static string NameOf(string code)
    {
        try { return CultureInfo.GetCultureInfo(code, true).NativeName; }
        catch (CultureNotFoundException) { return code; }
    }

    /// <summary>"es", "pt-BR", "zh-Hans": also what keeps a file name from being anything else.</summary>
    internal static bool IsCode(string s) => s.Length is >= 2 and <= 11 && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    /// <summary>Called once, before the first window or style is made.</summary>
    internal static void Start()
    {
        try
        {
            Windows = CultureInfo.CurrentUICulture.Name;
            Use(Pick(Asked(Core.Paths.Settings), Windows, OwnCodes()));
        }
        catch (Exception ex) { Use("en"); Core.Log.Warn("Language: " + ex.Message); }
    }

    /// <summary>The language in the settings file, read on its own: the settings themselves load long after the first words are needed.</summary>
    internal static string? Asked(string settings)
    {
        try
        {
            if (!File.Exists(settings)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(settings).AsMemory().TrimBom(), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("General", out var g) && g.ValueKind == JsonValueKind.Object
                && g.TryGetProperty("Language", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static ReadOnlyMemory<byte> TrimBom(this Memory<byte> bytes) => bytes.Span.StartsWith("\uFEFF"u8) ? bytes[3..] : bytes;

    /// <summary>Loads a language. English needs no file.</summary>
    internal static void Use(string code)
    {
        Dictionary<string, string>? words = null;
        if (code != "en" && IsCode(code))
        {
            words = Shipped(code);
            foreach (var (k, v) in Own(code)) (words ??= [])[k] = v;
        }
        _words = words;
        Code = words is null ? "en" : code;
    }

    /// <summary>The words WinOrbit brings along, or null.</summary>
    internal static Dictionary<string, string>? Shipped(string code)
    {
        using var file = typeof(Lang).Assembly.GetManifestResourceStream($"Languages.{code}.json");
        return file is null ? null : Read(file);
    }

    private static Dictionary<string, string> Own(string code)
    {
        try
        {
            var path = Path.Combine(Folder, code + ".json");
            if (!File.Exists(path)) return [];
            using var file = File.OpenRead(path);
            return Read(file);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { Core.Log.Warn($"Language file {code}: {ex.Message}"); return []; }
    }

    private static Dictionary<string, string> Read(Stream file)
    {
        var words = new Dictionary<string, string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(file, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return words;
        foreach (var line in doc.RootElement.EnumerateObject())
            if (line.Value.ValueKind == JsonValueKind.String && line.Value.GetString() is { Length: > 0 } said) words[line.Name] = said;
        return words;
    }
}

/// <summary>A text in a layout file: <c>ToolTip="{w:Text 'Keep open'}"</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension(string english) : MarkupExtension
{
    [ConstructorArgument("english")]
    public string English { get; } = english;

    public override object ProvideValue(IServiceProvider serviceProvider) => Lang.T(English);
}
