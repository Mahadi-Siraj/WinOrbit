using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Launcher;

// An explicit slash keeps searches such as "task manager" available to the ordinary launcher.
internal static class TaskCommand
{
    internal static bool Matches(string q) => q.StartsWith("/task", StringComparison.OrdinalIgnoreCase)
        && (q.Length == 5 || char.IsWhiteSpace(q[5]));

    internal static List<LauncherItem> Items(string query, AppSettings settings, UserData data, int max)
    {
        var results = new List<LauncherItem>();
        if (max < 1 || !Matches(query)) return results;
        var term = query[5..].Trim();
        var split = term.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        var mode = split.FirstOrDefault()?.ToLowerInvariant();
        bool add = mode == "add", done = mode == "done";
        if (add || done || mode == "open") term = split.ElementAtOrDefault(1)?.Trim() ?? "";
        var words = term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        List<WidgetInstance?> lists = [.. TaskLists.Visible(settings)];
        if (TaskLists.HasDay(settings, data)) lists.Add(null);
        int number = 0;
        foreach (var widget in lists)
        {
            var title = TaskLists.Title(widget);
            if (lists.Count > 1) title = $"{++number} · {title}";
            if (add && term.Length > 0)
            {
                results.Add(Row(Lang.F($"Add to {title}"), term, () => TaskLists.Add(widget, term)));
                if (results.Count == max) break;
                continue;
            }
            if (add || !data.Tasks.TryGetValue(TaskLists.Key(widget), out var list)) continue;
            foreach (var item in list)
            {
                if (item.Done != done || string.IsNullOrWhiteSpace(item.Text)
                    || !words.All(w => item.Text.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
                results.Add(Row(item.Text, (done ? Lang.F($"{title} · Enter to reopen") : Lang.F($"{title} · Enter to complete")),
                    () => TaskLists.Change(widget, item, !done)));
                if (results.Count == max) return results;
            }
        }
        if (lists.Count == 0)
            results.Add(Row(Lang.T("No visible task lists"), Lang.T("Enter to manage widgets"), () => App.Current.ShowMain("widgets")));
        else if (results.Count == 0)
            results.Add(Row(add ? Lang.T("What do you need to do?") : Lang.T("No matching tasks"),
                Lang.T("Try /task add Buy milk or /task done"), () => { }));
        return results;
    }

    private static LauncherItem Row(string title, string subtitle, Action run) => new()
    {
        Kind = ItemKind.Checklist, Key = "task", Glyph = Glyph.List, Title = title, Subtitle = subtitle, Run = run
    };
}
