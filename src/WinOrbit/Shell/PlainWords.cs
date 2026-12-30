using WinOrbit.Launcher;

namespace WinOrbit.Shell;

/// <summary>
/// What a sentence means in terms of settings: "make the island smaller" is about island and size. A short hand-made list:
/// words that say nothing are dropped, and each one left must fit the row.
/// </summary>
internal static class PlainWords
{
    /// <param name="Alternatives">The word itself first, then the ones that mean the same.</param>
    internal sealed record Word(string[] Alternatives);
    /// <param name="Flips">It asks for something to be on or off, so a row with a switch is the better answer.</param>
    internal sealed record Sentence(Word[] Words, bool Flips);

    private static readonly (string From, string To)[] Together =
    [
        ("see-through", "transparent"), ("see through", "transparent"), ("log in", "login"), ("log on", "login"), ("sign in", "login"),
        ("start up", "startup"), ("full screen", "fullscreen"), ("full-screen", "fullscreen"), ("pop-up", "popup"), ("pop up", "popup"), ("back up", "backup"),
        ("line up", "tidy"), ("wi-fi", "wifi"), ("24 hour", "24-hour")
    ];

    private static readonly HashSet<string> Filler =
    [
        .. ("a an the my me i it its this that these those is are be do does can could would should will to of in on at from for with and or by " +
            "please how what where why when while want would like make makes change set put get let give go use have has " +
            "too more very so much bit little always never anymore again just only all every new open choose pick " +
            "am i'm there here around behind up down out into as if after before back ask asking tell keep winorbit second using format").Split(' ')
    ];

    private static readonly HashSet<string> Switching = [.. "turn switch on off stop hidden disable disabled enable enabled hide show showing no don't dont remove kill without less fewer".Split(' ')];

    private static readonly string[][] Same = [.. new[]
    {
        "size smaller bigger larger big small large huge tiny",
        "glow light halo shine glowing",
        "sound noise audio volume loud",
        "opacity transparent transparency glass clear",
        "motion animation movement animated moving effects",
        "startup login boot",
        "typeface font lettering",
        "colour color",
        "centre center middle",
        "edge side left right top bottom",
        "auto automatic automatically",
        "music song track",
        "screenshot photo picture capture",
        "alert message notification popup warning",
        "memory ram",
        "internet online offline network",
        "fullscreen game gaming",
        "faster slower fast slow speed",
        "shortcut hotkey",
        "theme look style",
        "wallpaper background",
        "time clock hour",
        "early late delay",
        "round rounder radius corner"
    }.Select(g => g.Split(' '))];

    /// <summary>What people call a row when neither its name nor its description says so.</summary>
    private static readonly Dictionary<string, string> Extra = new()
    {
        ["island/Show the Dynamic Island"] = "notch",
        ["island/Control Centre"] = "tiles switches buttons toggles choose add remove edit move drag resize size layout lock screen off timer screenshot",
        ["settings/Your place"] = "city town location coordinates latitude sunrise sunset moon sky",
        ["settings/Add-ons"] = "plugins extensions extras prayer times",
        ["island/Display"] = "monitor screen island second both",
        ["island/Charging on the island"] = "battery low warning percent level",
        ["island/CPU and memory"] = "usage ram performance island",
        ["island/Screen edge"] = "island move position place left right top bottom side",
        ["island/Centre the island"] = "move position",
        ["island/Screen glow"] = "border",
        ["island/Intensity"] = "glow weaker stronger brighter dimmer strength",
        ["island/Auto-hide"] = "island",
        ["island/Make way for windows"] = "auto-hide dodge cover maximised maximized browser tabs title bar overlap behind island",
        ["island/Hide during fullscreen apps and games"] = "movie film video watching",
        ["island/Expand on hover"] = "island pointer mouse open",
        ["island/Size"] = "island",
        ["island/Clipboard history"] = "remember copied copy paste",
        ["island/Forget copies after"] = "clipboard expire delete clear old",
        ["island/Forget copies when I lock the PC"] = "clipboard clear lock screen private",
        ["island/Words for every song"] = "lyrics early late timing",
        ["island/Day tab"] = "dashboard tracker study work business time tracking habits hours",
        ["island/What you keep track of"] = "drink hydration water glasses goal habits tracker gym pages money weight",
        ["island/Remind me to drink"] = "water reminder hydration",
        ["island/Announce track changes"] = "new song music message",
        ["island/Album colours"] = "art cover",
        ["island/Keep reminders until I answer"] = "missed reminder stay sticky waiting unanswered water event timer",
        ["island/One Lap"] = "focus timer pomodoro progress around screen",
        ["island/Swipe to skip tracks"] = "swiping gesture next",
        ["island/Volume and brightness meter"] = "popup flyout hud",
        ["island/Bluetooth devices"] = "alert",
        ["island/USB devices"] = "alert",
        ["island/Wi-Fi and Ethernet"] = "alert wifi internet",
        ["island/Full drive or restart due"] = "alert disk space storage low windows update reboot",
        ["island/Caps Lock, Num Lock and Scroll Lock"] = "alert keys",
        ["appearance/Reduce motion"] = "animation motion",
        ["appearance/Surface"] = "black solid island widgets transparent",
        ["master/Corner roundness"] = "island round",
        ["studio/Material"] = "blur blurry glass",
        ["appearance/Match my wallpaper"] = "colour accent",
        ["appearance/Animation intensity"] = "faster slower speed",
        ["appearance/Typeface"] = "text",
        ["appearance/Text size"] = "font letters",
        ["appearance/Colour mode"] = "dark light night",
        ["appearance/Themes"] = "look",
        ["appearance/Live glass"] = "windows behind see",
        ["appearance/Liquid glass"] = "transparent glass",
        ["appearance/Glass strength"] = "transparent clear blur stronger intensity liquid live",
        ["master/Opacity"] = "island glass",
        ["widgets/Lock layout"] = "widgets move moving freeze",
        ["widgets/Tidy up"] = "widgets arrange align same size line up",
        ["widgets/Show in full-screen games"] = "cpu gpu fps performance fullscreen",
        ["tweaks/Automatically hide the taskbar"] = "taskbar",
        ["profiles/When a fullscreen app or game is running"] = "play profile",
        ["settings/Language"] = "translation english spanish idioma español langue sprache lingua taal dil bahasa język språk",
        ["settings/Start with Windows"] = "startup login boot launch automatic",
        ["settings/Keep running when the window is closed"] = "quit exit close tray background",
        ["settings/Week starts on"] = "first day sunday monday saturday calendar",
        ["settings/24-hour clock"] = "12 am pm hour time",
        ["settings/Fit to this PC"] = "faster slow performance cpu lighter",
        ["settings/Show the pointer in recordings"] = "mouse cursor record recording",
        ["settings/Low memory mode"] = "ram lighter",
        ["settings/Temperature unit"] = "fahrenheit celsius degrees weather",
        ["settings/Allow optional internet features"] = "offline online",
        ["settings/Open the Dynamic Island"] = "shortcut hotkey",
        ["settings/Search apps, settings and actions"] = "launcher shortcut hotkey",
        ["settings/Copy text from screen"] = "shortcut hotkey",
        ["settings/Screenshot or record the screen"] = "shortcut hotkey",
        ["settings/Show or hide the game bar"] = "shortcut hotkey",
        ["settings/Show or hide widgets"] = "shortcut hotkey",
        ["settings/Back up everything"] = "backup save export settings",
        ["settings/Restore a backup"] = "import",
        ["settings/Reset WinOrbit"] = "everything defaults factory delete erase data",
        ["settings/Keep screenshots"] = "save folder",
        ["settings/Record sound"] = "computer pc",
        ["settings/Synced lyrics"] = "song words",
        ["settings/Weather widget"] = "forecast"
    };

    internal static string ExtraFor(string pageId, string label) => Extra.GetValueOrDefault(pageId + "/" + label, "");
    /// <summary>The rows the list above speaks of, so a test can tell when one is renamed.</summary>
    internal static IEnumerable<string> Named => Extra.Keys;

    /// <summary>Null for anything that isn't at least two words with something to look for in them.</summary>
    internal static Sentence? Read(string text)
    {
        var plain = text.Trim().ToLowerInvariant().Replace('’', '\'');
        var typed = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (typed < 2 || plain.Length > 80) return null;
        foreach (var (from, to) in Together) plain = plain.Replace(from, to);
        var flips = false;
        var words = new List<Word>();
        foreach (var raw in plain.Split([' ', ',', '.', '?', '!', '/', ':', ';', '"', '“', '”'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (Switching.Contains(raw)) { flips = true; continue; }
            if (Filler.Contains(raw)) continue;
            var word = Singular(raw);
            words.Add(new([word, .. Same.Where(g => g.Contains(word) || g.Contains(raw)).SelectMany(g => g).Where(w => w != word).Distinct()]));
        }
        return words.Count == 0 ? null : new(words.ToArray(), flips);
    }

    /// <summary>"games" finds "game", and through its beginning also "Games". Short words and "ss" stay.</summary>
    internal static string Singular(string word) => word.Length > 3 && word[^1] == 's' && word[^2] is not ('s' or 'u' or 'i') ? word[..^1] : word;

    /// <summary>
    /// The words have to fit somewhere, and one of them in the name (or what people call it). Words are matched
    /// as a single one is (<see cref="LauncherIndex.Match"/>); one that means the same counts a fifth less, then come the page and the description.
    /// </summary>
    internal static double Score(Sentence sentence, string label, string extra, string page, string description, bool hasSwitch, bool section)
    {
        double sum = 0;
        int named = 0, called = 0, missed = 0;
        foreach (var word in sentence.Words)
        {
            double best = 0;
            var inName = false;
            for (var i = 0; i < word.Alternatives.Length; i++)
            {
                var name = InName(word.Alternatives[i], label);
                inName |= name > 0;
                best = Math.Max(best, Math.Max(name, Starts(extra, word.Alternatives[i]) ? 600 : 0) * (i == 0 ? 1 : 0.8));
            }
            if (inName) named++;
            if (best > 0) called++;
            else if (Starts(page, word.Alternatives[0])) best = 200;
            else if (Starts(description, word.Alternatives[0])) best = 150;
            else missed++;
            sum += best;
        }
        // One word nobody thought of is forgiven once two others name the row.
        if (called == 0 || missed > (called > 1 ? 1 : 0)) return 0;
        // A short name that is all about these words beats a long one that also mentions them.
        var length = 1 + label.AsSpan().Count(' ');
        var score = sum / sentence.Words.Length + 120.0 * Math.Min(1, (double)named / length) - (section ? 60 : 0);
        if (!sentence.Flips || !hasSwitch) return score;
        return score + (label.StartsWith("Show ", StringComparison.Ordinal) || label.StartsWith("Hide ", StringComparison.Ordinal) ? 180 : 80);
    }

    private static double InName(string word, string label)
    {
        var s = LauncherIndex.Match(word, label);
        // Initials, letters picked out of a name and the middle of a word are for typing one thing quickly, not for sentences.
        if (s is 560 or 420 or 220) return 0;
        return Math.Min(s, 700);   // where in the name the word stands says little here
    }

    private static bool Starts(string text, string word)
    {
        for (var at = 0; word.Length > 1 && (at = text.IndexOf(word, at, StringComparison.OrdinalIgnoreCase)) >= 0; at++)
            if (at == 0 || !char.IsLetterOrDigit(text[at - 1])) return true;
        return false;
    }
}
