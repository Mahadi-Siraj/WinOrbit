using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Design;

namespace WinOrbit.Launcher;

/// <summary>What one line of a word of your own does.</summary>
internal enum StepKind { Unknown, Link, File, App, Action }

/// <summary>
/// Words of your own in the launcher. One word opens any number of things: apps, files, folders, sites and WinOrbit's own
/// phrases ("study" → a folder, "timer 50 min", "volume 20"). A link with {} in it takes what is typed after the word
/// ("yt lofi beats"). Kept in the settings; nothing runs until the word is chosen in the launcher.
/// </summary>
internal static partial class OwnWords
{
    internal const int MostWords = 60, MostSteps = 12, LongestName = 32;
    internal const string Slot = "{}";

    [GeneratedRegex(@"^(?:www\.)?[\w-]+(?:\.[\w-]+)*\.\p{L}{2,}(?::\d+)?(?:[/?#]\S*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex BareSite();

    /// <summary>What a line means, and the line tidied up. Which apps and actions there are is asked, so this can be tested alone.</summary>
    internal static (StepKind Kind, string Value) Read(string? line, Func<string, bool> isApp, Func<string, bool> isAction)
    {
        var step = (line ?? "").Trim().Trim('"').Trim();
        if (step.Length is 0 or > 2000 || step.Any(char.IsControl)) return (StepKind.Unknown, "");
        if (Link(step, "x") is not null) return (StepKind.Link, step);
        if (ResultActions.Plain(step)) return (StepKind.File, step);
        if (isAction(step)) return (StepKind.Action, step);
        if (isApp(step)) return (StepKind.App, step);      // before the bare site: paint.net is a program
        return BareSite().IsMatch(step) && Link("https://" + step, "x") is not null ? (StepKind.Link, "https://" + step) : (StepKind.Unknown, step);
    }

    /// <summary>
    /// The address to open, with <paramref name="typed"/> in the place of {}, or the site's front page when nothing was typed.
    /// Null for anything but the web, Spotify and Steam: other schemes can start any program with any words.
    /// </summary>
    internal static string? Link(string step, string typed)
    {
        var takes = step.Contains(Slot, StringComparison.Ordinal);
        if (!Uri.TryCreate(step.Replace(Slot, Uri.EscapeDataString(typed.Trim()), StringComparison.Ordinal), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is "spotify" or "steam") return uri.AbsoluteUri;
        if (uri.Scheme is not ("http" or "https") || uri.Host.Length == 0 || uri.UserInfo.Length > 0) return null;
        return takes && string.IsNullOrWhiteSpace(typed) ? uri.GetLeftPart(UriPartial.Authority) + "/" : uri.AbsoluteUri;
    }

    internal static bool Takes(LauncherWord word) => word.Steps.Any(s => s.Contains(Slot, StringComparison.Ordinal) && Link(s, "x") is not null);

    /// <summary>The word a query begins with, and what was typed after it. Words that take nothing must be all there is.</summary>
    internal static (LauncherWord Word, string Typed)? Find(string query, IEnumerable<LauncherWord> words)
    {
        var q = query.Trim();
        return words.Where(w => w.Name.Length > 0 && (q.Equals(w.Name, StringComparison.OrdinalIgnoreCase)
                || q.StartsWith(w.Name + " ", StringComparison.OrdinalIgnoreCase) && Takes(w)))
            .OrderByDescending(w => w.Name.Length)
            .Select(w => ((LauncherWord, string)?)(w, q[Math.Min(q.Length, w.Name.Length)..].Trim())).FirstOrDefault();
    }

    /// <summary>What is wrong with a name, or null.</summary>
    internal static string? Wrong(string name, IEnumerable<LauncherWord> others) =>
        name.Length == 0 ? Lang.T("Give it a word to type.") : name.Length > LongestName ? Lang.F($"At most {LongestName} characters.")
        : name[0] == '/' ? Lang.T("Words that start with / are the launcher's own.")
        : ShelfSearch.Term(name) is not null || ClipSearch.Term(name) is not null || FileSearch.Term(name + " x") is not null ? Lang.T("The launcher uses that word itself.") : others.Any(w => w.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? Lang.T("You already have that word.") : null;

    /// <summary>One line under the word: "Work folder · Spotify · timer 50 min".</summary>
    internal static string Says(LauncherWord word) => string.Join(" · ", word.Steps.Select(Short));

    private static string Short(string step)
    {
        if (ResultActions.Plain(step)) return Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(step)) is { Length: > 0 } name ? name : step;
        return Link(step, "x") is { } link && new Uri(link) is { Host.Length: > 0 } uri ? uri.Host.StartsWith("www.", StringComparison.Ordinal) ? uri.Host[4..] : uri.Host : step;
    }

    internal static LauncherItem? Item(string query) => Find(query, Hub.Settings.General.LauncherWords) is { } found ? Item(found.Word, found.Typed, 20_000) : null;

    /// <summary>All of them, to be found by part of their name like an app.</summary>
    internal static IEnumerable<LauncherItem> Items() => Hub.Settings.General.LauncherWords.Select(w => Item(w, ""));

    private static LauncherItem Item(LauncherWord word, string typed, double score = 0) => new()
    {
        Kind = ItemKind.Action, Key = "word:" + word.Name.ToLowerInvariant(), Glyph = Takes(word) ? Glyph.Search : Glyph.Launch,
        Title = typed.Length > 0 ? $"{word.Name}: {typed}" : word.Name,
        Subtitle = Says(word) + (typed.Length == 0 && Takes(word) ? Lang.T(" · type what to look for after it") : ""),
        Confirm = word.Steps.Any(AsksFirst), Score = score,
        Run = () => Run(word, typed)
    };

    /// <summary>Whether a step locks, sleeps, restarts, shuts down or signs out, however it is written: those wait for a second Enter.</summary>
    internal static bool AsksFirst(string step) =>
        LauncherIndex.AsksFirst.Any(a => a.Equals(step.Trim(), StringComparison.OrdinalIgnoreCase) || Lang.T(a).Equals(step.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>An action by what it is called now or what it is called the other way round ("Hide widgets" while they are hidden).</summary>
    private static readonly string[][] Pairs =
    [
        ["Switch to light mode", "Switch to dark mode"], ["Turn night light on", "Turn night light off"], ["Keep the PC awake", "Stop keeping the PC awake"],
        ["Show widgets", "Hide widgets"], ["Mute microphone", "Unmute microphone"], ["Magnifying lens", "Close the magnifying lens"],
        ["Sleep timer: stop the music in 30 min", "Stop the sleep timer"], ["Record the screen"],
        ["Quiet for an hour", "End quiet"], ["Hide the island for an hour", "Bring the island back"]
    ];
    /// <summary>Away from the launcher's list while the screen is being recorded.</summary>
    private const string Shot = "Take a screenshot";

    /// <summary>The phrases and actions a line can name. The words that open a dialog or need a pointer are left to the launcher.</summary>
    private static LauncherItem? Action(string step, IReadOnlyList<LauncherItem> snapshot) =>
        GlowCommand.Item(step) ?? DayCommand.Item(step)
        ?? (Hub.Sleep.Active && SleepCommand.Parse(step) is { Off: true } ? SleepCommand.Stop(Hub.Sleep) : SleepCommand.Item(step, Hub.Sleep, Hub.Media.IsPlaying))
        ?? LevelCommand.Item(step) ?? RestCommand.Item(step) ?? DeskCommand.Item(step, true) ?? TimerCommand.Item(step, Hub.Timers)
        ?? snapshot.FirstOrDefault(i => i.English.Equals(step, StringComparison.OrdinalIgnoreCase) || i.Title.Equals(step, StringComparison.OrdinalIgnoreCase));

    private static bool Settled(string step) => Pairs.Any(p => p.Contains(step, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// A phrase the launcher knows, also while there is nothing for it to do: "pause" in silence, "stop work" before it began.
    /// Whether a word can be saved must not hang on what the PC is doing at that moment.
    /// </summary>
    /// <param name="kinds">What the day keeps; null while the day isn't in use.</param>
    /// <param name="apps">Apps that may be named ("mute discord"), whether or not they are in the mixer now.</param>
    internal static bool Understood(string step, IEnumerable<DayKind>? kinds, bool water, Func<IReadOnlyList<string>> apps) =>
        kinds is not null && DayWords.Read(step, kinds, running: true, water) is not null || SleepCommand.Parse(step) is not null || LevelCommand.Parse(step, apps) is not null;

    /// <summary>
    /// Whether a phrase with nothing to do has what it asks for already. "Next song" without a song, or "volume 20" with
    /// nothing to hear it on, has not: that did not work.
    /// </summary>
    /// <param name="day">The phrase as the day reads it, or null.</param>
    /// <param name="tracked">The kind that is being timed now, or null.</param>
    internal static bool AlreadySo(string step, DayAsk? day, string? tracked, bool playing, bool sleeping)
    {
        if (day is not null)
            return day.Act switch
            {
                DayAct.Stop => tracked is null || day.Kind.Length > 0 && day.Kind != tracked,
                DayAct.Start => day.Minutes == 0 && day.Kind == tracked,
                _ => false
            };
        if (SleepCommand.Parse(step) is { } sleep) return sleep.Off && !sleeping;
        return LevelCommand.Parse(step, () => [])?.What switch { LevelCommand.What.Pause => !playing, LevelCommand.What.Play => playing, _ => false };
    }

    private static List<DayKind>? DayKinds => Hub.Day.InUse ? Hub.Settings.Day.Kinds : null;

    internal static (StepKind Kind, string Value) Read(string? line, IReadOnlyList<LauncherItem> snapshot) =>
        Read(line, name => LauncherIndex.AppNamed(name) is not null, step => Settled(step) || step.Equals(Shot, StringComparison.OrdinalIgnoreCase)
            || (Action(step, snapshot) is { } a ? !(a.Kind is ItemKind.Setting or ItemKind.WinOrbit && LauncherIndex.AppNamed(step) is not null)
                : LauncherIndex.AppNamed(step) is null && Understood(step, DayKinds, Hub.Settings.Day.Water, LauncherIndex.AppNames)));

    /// <summary>What can be picked instead of typed: the actions there are now, and the other half of each pair.</summary>
    internal static IReadOnlyList<string> Offered() =>
        [.. LauncherIndex.Snapshot().Where(i => i.Kind == ItemKind.Action && i.Key != NewKey && !i.Key.StartsWith("act:desk-") && !i.Key.StartsWith("act:timer-stop") && !i.Key.StartsWith("act:record-stop")).Select(i => i.English)
            .Concat(Pairs.SelectMany(p => p)).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)];

    internal const string NewKey = "act:word-new";

    private static async void Run(LauncherWord word, string typed)
    {
        var failed = new List<string>();
        var snapshot = LauncherIndex.Snapshot();
        foreach (var step in word.Steps.ToArray())
        {
            try
            {
                if (!Do(step, typed, snapshot)) failed.Add(Short(step));
            }
            catch (Exception ex)
            {
                Log.Warn("A step of a launcher word: " + ex.GetType().Name);      // never the step: it can hold a path or a name
                failed.Add(Short(step));
            }
            await Task.Delay(80);       // a breath between them, so the first window is there before the next asks for the screen
        }
        if (failed.Count > 0) Hub.Island.Peek(Glyph.Warning, Lang.F($"Didn't work: {string.Join(", ", failed)}"));
        else if (word.Steps.Count > 1) Hub.Island.Peek(Glyph.Check, word.Name);
    }

    private static bool Do(string step, string typed, IReadOnlyList<LauncherItem> snapshot)
    {
        var (kind, value) = Read(step, snapshot);
        switch (kind)
        {
            case StepKind.Link when Link(value, typed) is { } address:
                Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
                return true;
            case StepKind.File:
                if (!File.Exists(value) && !Directory.Exists(value)) return false;
                Process.Start(new ProcessStartInfo(value) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(value) ?? "" })?.Dispose();
                return true;
            case StepKind.App:
                LauncherIndex.AppNamed(value)!.Run();
                return true;
            case StepKind.Action:
                if (Action(value, snapshot) is not { } action)       // the other half of a pair, or nothing to stop or start: it is that way already
                    return Settled(value) || AlreadySo(value, DayKinds is { } kinds ? DayWords.Read(value, kinds, running: true, Hub.Settings.Day.Water) : null, Hub.Day.Run?.Kind, Hub.Media.IsPlaying, Hub.Sleep.Active);
                action.Run();
                return true;
            default: return false;
        }
    }

    /// <summary>Takes files on other computers out of the words of a backup, except those in use here already. Returns how many.</summary>
    internal static int DropRemote(List<LauncherWord>? words, IEnumerable<LauncherWord> current)
    {
        var known = current.SelectMany(w => w.Steps).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return words?.Sum(w => w.Steps.RemoveAll(s => ResultActions.Plain(s) && !DataBackup.OnThisPc(s) && !known.Contains(s))) ?? 0;
    }
}
