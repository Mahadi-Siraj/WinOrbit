using System.Globalization;
using System.Text.RegularExpressions;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>"volume 40", "louder", "spotify 30%", "mute discord", "brightness 50", "next song", "pause".</summary>
internal static class LevelCommand
{
    internal enum What { Volume, Mute, Unmute, Brightness, Next, Previous, Pause, Play }

    /// <param name="To">Percent to go to, or null.</param>
    /// <param name="By">Percent to go up or down by when there is no <paramref name="To"/>.</param>
    /// <param name="App">The mixer's name for one app, or null for the whole PC.</param>
    /// <param name="Sure">Two words or a number: nothing else can be meant. A bare "next" may still be an app's name.</param>
    internal sealed record Command(What What, int? To = null, int By = 0, string? App = null, bool Sure = true);

    // [0-9]: \d takes every script's digits, int.Parse only these.
    private const string Sound = "(?:volume|vol|sound)", Level = "(?<n>[0-9]{1,3}) ?(?:%|percent)?", To = "(?: to| at)?", Song = "(?:song|track|video)", Music = "(?:the )?(?:music|song|video)";
    private const int Step = 10;

    /// <param name="apps">The apps in Windows' mixer, asked for only when the line may name one.</param>
    internal static Command? Parse(string query, Func<IReadOnlyList<string>> apps)
    {
        var q = Regex.Replace(query.Trim().ToLowerInvariant(), @"\s+", " ");
        if (q.Length is 0 or > 60) return null;
        q = Regex.Replace(q, "^(?:set|turn|put) (?:the |my )?", "");

        switch (q)
        {
            case "louder" or "it up": return new(What.Volume, By: Step);
            case "quieter" or "softer" or "it down": return new(What.Volume, By: -Step);
            case "brighter": return new(What.Brightness, By: Step);
            case "dimmer" or "darker screen": return new(What.Brightness, By: -Step);
            case "mute": return new(What.Mute, Sure: false);
            case "unmute": return new(What.Unmute, Sure: false);
            case "next" or "skip": return new(What.Next, Sure: false);
            case "previous": return new(What.Previous, Sure: false);
            case "pause": return new(What.Pause, Sure: false);
            case "play" or "resume": return new(What.Play, Sure: false);
        }
        if (Regex.IsMatch(q, $"^(?:next|skip)(?: this| the)? {Song}$")) return new(What.Next);
        if (Regex.IsMatch(q, $"^(?:previous|last) {Song}$")) return new(What.Previous);
        if (Regex.IsMatch(q, $"^pause {Music}$")) return new(What.Pause);
        if (Regex.IsMatch(q, $"^(?:play|resume) {Music}$")) return new(What.Play);

        if (Read(q, "(?:the )?(?:screen )?brightness") is { } bright) return bright with { What = What.Brightness };
        if (Read(q, $"(?:the )?{Sound}") is { } level) return level;
        var mute = Regex.Match(q, "^(?<un>un)?mute (?:the )?(?<app>.+)$");
        if (mute.Success)
        {
            var what = mute.Groups["un"].Success ? What.Unmute : What.Mute;
            var name = mute.Groups["app"].Value;
            if (name is "sound" or "volume" or "pc" or "computer" or "everything" or "speakers") return new(what);
            if (name is "mic" or "mike" or "my mic" or "my mike" or "microphone" or "my microphone") return null;   // has its own action, and "mic" is no Microsoft app
            return App(name) is { } app ? new(what, App: app) : null;
        }

        // One app: "spotify volume 30", "volume spotify 30", "spotify 30%". Without a sign or the word, "word 97" is a search.
        var one = Regex.Match(q, $"^(?<app>.+?) {Sound}{To} {Level}$");
        if (!one.Success) one = Regex.Match(q, $"^{Sound} (?:of |for )?(?<app>.+?){To} {Level}$");
        if (!one.Success) one = Regex.Match(q, "^(?<app>.+?)(?: to| at)? (?<n>[0-9]{1,3}) ?(?:%|percent)$");
        return one.Success && Percent(one) is { } n && App(one.Groups["app"].Value) is { } found ? new(What.Volume, n, App: found) : null;

        string? App(string typed) => typed.Length < 2 ? null
            : apps() is var all && all.FirstOrDefault(a => a.Equals(typed, StringComparison.OrdinalIgnoreCase)) is { } exact ? exact
            : all.FirstOrDefault(a => a.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
              ?? all.FirstOrDefault(a => a.Contains(' ' + typed, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What follows or leads the word itself: a number, up, down, max, half, off.</summary>
    private static Command? Read(string q, string word)
    {
        var m = Regex.Match(q, $"^(?:{word}{To} {Level}|{Level} {word})$");
        if (m.Success) return Percent(m) is { } n ? new(What.Volume, n) : null;
        m = Regex.Match(q, $"^(?:{word} (?<way>up|down)|(?<way>up|down) {word})(?: by)?(?: {Level})?$");
        if (m.Success)
        {
            var by = m.Groups["n"].Success ? Percent(m) : Step;
            return by is { } b ? new(What.Volume, By: m.Groups["way"].Value == "up" ? b : -b) : null;
        }
        m = Regex.Match(q, $"^(?:{word}{To} (?<end>max|full|half|min)|(?<end>max|full|half|min) {word})$");
        return m.Success ? new(What.Volume, m.Groups["end"].Value switch { "half" => 50, "min" => 0, _ => 100 }) : null;
    }

    private static int? Percent(Match m) => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) is var n and <= 100 ? n : null;

    /// <summary>Where a level ends up: at the number, or a step from now.</summary>
    internal static int Target(Command c, int now) => Math.Clamp(c.To ?? now + c.By, 0, 100);

    internal static LauncherItem? Item(string query)
    {
        List<AppVolume.App>? mixer = null;
        List<AppVolume.App> Mixer() => mixer ??= AppVolume.List();
        if (Parse(query, () => [.. Mixer().Select(a => a.Name)]) is not { } c) return null;
        switch (c.What)
        {
            case What.Next or What.Previous or What.Pause or What.Play:
                var m = Hub.Media;
                if (!m.HasTrack || c.What == What.Pause && !m.IsPlaying || c.What == What.Play && m.IsPlaying) return null;
                return c.What switch
                {
                    What.Next => Row(Lang.T("Next song"), Lang.F($"After {m.DisplayTitle}"), Glyph.Music, m.Next),
                    What.Previous => Row(Lang.T("Previous song"), Lang.F($"Before {m.DisplayTitle}"), Glyph.Music, m.Previous),
                    What.Pause => Row(Lang.T("Pause"), m.DisplayTitle, Glyph.Pause, m.PlayPause),
                    _ => Row(Lang.T("Play"), m.DisplayTitle, Glyph.Play, m.PlayPause),
                };
            case What.Brightness:   // asking the monitor takes a moment, so its level is read when it is needed
                return Row(c.To is { } to ? Lang.F($"Brightness to {to}%") : c.By > 0 ? Lang.F($"Brightness up by {c.By}%") : Lang.F($"Brightness down by {-c.By}%"), Lang.T("This screen"), Glyph.Brightness, () => Shine(c));
        }

        if (c.App is { } name)
        {
            if (Mixer().FirstOrDefault(a => a.Name == name) is not { } app) return null;
            var was = app.Muted ? Lang.T("Muted now") : Lang.F($"{app.Volume * 100:0}% now, in Windows' volume mixer");
            if (c.What is What.Mute or What.Unmute)
            {
                var off = c.What == What.Mute;
                return Row((off ? Lang.T("Mute ") : Lang.T("Unmute ")) + name, was, off ? Glyph.Mute : Glyph.Volume, () => { AppVolume.SetMute(app.Key, off); Say(off ? Glyph.Mute : Glyph.Volume, name + (off ? Lang.T(" muted") : Lang.T(" unmuted"))); });
            }
            var n = Target(c, 0);
            return Row(Lang.F($"{name} to {n}%"), was, Glyph.Volume, () => { AppVolume.SetMute(app.Key, false); AppVolume.SetVolume(app.Key, n / 100.0); Say(Glyph.Volume, $"{name} · {n}%"); });
        }

        if (Audio.GetVolume() is not { } volume) return null;   // nothing to hear it on
        var percent = (int)Math.Round(volume * 100);
        var now = Audio.GetMute() ? Lang.F($"Muted now, at {percent}%") : Lang.F($"{percent}% now");
        if (c.What == What.Mute) return Row(Lang.T("Mute"), now, Glyph.Mute, () => Audio.SetMute(true));
        if (c.What == What.Unmute) return Row(Lang.T("Unmute"), now, Glyph.Volume, () => Audio.SetMute(false));
        var target = Target(c, percent);
        return Row(Lang.F($"Volume to {target}%"), now, Glyph.Volume, () => { if (target > 0) Audio.SetMute(false); Audio.SetVolume(target / 100.0); });

        LauncherItem Row(string title, string about, string glyph, Action run) => new()
        {
            Kind = ItemKind.Action, Key = "act:level", Glyph = glyph, Score = c.Sure ? 10_000 : WordScore, Title = title, Subtitle = about, Run = run
        };
    }

    /// <summary>"Next" or "mute" alone may be the start of a file's name.</summary>
    internal const double WordScore = 640;

    private static void Say(string glyph, string text) => Hub.Island.Peek(glyph, text);

    private static async void Shine(Command c)
    {
        var level = await Task.Run(() =>
        {
            if (Brightness.Get() is not { } now) return (int?)null;
            var to = Target(c, now);
            Brightness.Set(to);
            return to;
        });
        Say(level is null ? Glyph.Warning : Glyph.Brightness, level is { } l ? Lang.F($"Brightness {l}%") : Lang.T("This screen doesn't let apps change its brightness"));
    }
}
