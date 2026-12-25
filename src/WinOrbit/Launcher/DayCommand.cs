using WinOrbit.Day;
using WinOrbit.Island;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

/// <summary>"water", "study 45m", "start work", "reading 12" and "stop" typed into the launcher, once you use the day at all.</summary>
internal static class DayCommand
{
    internal static LauncherItem? Item(string query)
    {
        if (!Hub.Day.InUse || DayWords.Read(query, Hub.Settings.Day.Kinds, Hub.Day.Run is not null, Hub.Settings.Day.Water) is not { } ask) return null;
        var today = Hub.Day.Sips(DateTime.Now).Count;
        var name = Hub.Day.Name(ask.Kind.Length > 0 ? ask.Kind : Hub.Day.Run?.Kind ?? "");
        var (key, title, about) = ask.Act switch
        {
            DayAct.Water => ("act:day-water", Lang.T("Drink a glass of water"), Lang.F($"{today} of {Hub.Day.WaterGoal} today")),
            DayAct.Note => ("act:day-note", Noted(name, ask), Hub.Day.State(Hub.Day.Kind(ask.Kind), DateTime.Today) is var s ? s.Under.Length > 0 ? $"{s.Big} · {s.Under}" : s.Big : ""),
            DayAct.Stop when Hub.Day.Run is not { } run || ask.Kind.Length > 0 && ask.Kind != run.Kind => ("", "", ""),
            DayAct.Stop => ("act:day-stop", Lang.F($"Stop {name}"), Lang.F($"{DayMath.Long(Hub.Day.RunTime)} so far")),
            _ when ask.Minutes > 0 => ("act:day-for", Lang.F($"{name} for {DayMath.Long(TimeSpan.FromMinutes(ask.Minutes))}"), Lang.T("A focus block that counts for your day")),
            _ when Hub.Day.Run?.Kind == ask.Kind => ("", "", ""),
            _ => ("act:day-start", Lang.F($"Start {name}"), Lang.F($"Counts in your day until you stop it{(Hub.Day.Run is { } now ? Lang.F($" · ends {Hub.Day.Name(now.Kind)}") : "")}")),
        };
        if (key.Length == 0) return null;
        return new LauncherItem
        {
            Kind = ItemKind.Action, Key = key, Title = title, Subtitle = about, Glyph = ask.Act == DayAct.Water ? IslandWindow.GlyphWater : IslandWindow.GlyphDay,
            Score = Score(query, ask.Act is DayAct.Start or DayAct.Note ? name : ""), Run = () => { var said = DayBoard.Do(ask); Hub.Island.Peek(ask.Act == DayAct.Water ? IslandWindow.GlyphWater : IslandWindow.GlyphDay, said); }
        };
    }

    private static string Noted(string name, DayAsk ask)
    {
        var kind = Hub.Day.Kind(ask.Kind);
        var amount = kind.Measure switch { Trackers.Money => Trackers.Cash(ask.Amount, kind.Unit), Trackers.Tick => "", _ => Trackers.With(ask.Amount, kind.Unit) };
        if (kind.Measure == Trackers.Tick && Hub.Day.State(kind, DateTime.Today) is { Week: { Length: 7 } week, DayOfWeek: var d } && week[d]) return Lang.F($"{name} is ticked off for today");
        return amount.Length == 0 ? Lang.F($"Tick off {name}") : Lang.F($"Note for {name}: {amount}{(ask.Note.Length > 0 ? $" ({ask.Note})" : "")}");
    }

    internal const double WordScore = 60;

    /// <summary>One word, or no more than a kind's name ("VS Code"), may as well be an app's name, so the app stays first.</summary>
    internal static double Score(string query, string name)
    {
        query = query.Trim();
        return query.Contains(' ') && !query.Equals(name, StringComparison.OrdinalIgnoreCase) ? 10_000 : WordScore;
    }
}
