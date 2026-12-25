using WinOrbit.Core;

namespace WinOrbit.Services;

internal static class TaskLists
{
    internal static IEnumerable<WidgetInstance> Visible(AppSettings settings) =>
        settings.Layout.WidgetsVisible
            ? settings.Widgets.Where(w => w.Visible && w.Kind == "tasks").DistinctBy(w => w.Id)
            : [];

    internal static string Title(WidgetInstance? widget) =>
        widget is null ? Lang.T("Your day") : widget.Variant == "objectives" ? Lang.T("Today's objectives") : widget.Opt("title", Lang.T("Tasks"));

    internal static bool Open(TaskItem item) => !item.Done && !string.IsNullOrWhiteSpace(item.Text);

    internal static bool TryChange(List<TaskItem> list, TaskItem task, bool done, out bool finished)
    {
        finished = false;
        if (!list.Contains(task) || task.Done == done || string.IsNullOrWhiteSpace(task.Text)) return false;
        task.Done = done;
        finished = done && !list.Any(Open);
        return true;
    }

    /// <summary>The day's own list, for the launcher: when it has something, or when its board is there to show it.</summary>
    internal static bool HasDay(AppSettings settings, UserData data) =>
        data.Tasks.TryGetValue(UserData.DayTasksKey, out var own) && own.Count > 0 || settings.Island.Modules.Contains("day")
        || settings.Layout.WidgetsVisible && settings.Widgets.Any(w => w.Visible && w.Kind == "day");

    /// <summary>Every list there is to work on: the visible Tasks widgets, and the day's own list (null) when it has something.</summary>
    internal static IEnumerable<(WidgetInstance? Widget, TaskItem Task)> Everything(AppSettings settings, UserData data) =>
        Visible(settings).Select(w => ((WidgetInstance?)w, w.Id)).Append((null, UserData.DayTasksKey))
            .SelectMany(l => data.Tasks.TryGetValue(l.Item2, out var list) ? list.Select(t => (l.Item1, t)) : []);

    private static bool Usable(WidgetInstance? widget) => widget is null || Visible(Hub.Settings).Contains(widget);
    internal static string Key(WidgetInstance? widget) => widget?.Id ?? UserData.DayTasksKey;

    /// <param name="widget">The Tasks widget the list belongs to; null is the day's own list.</param>
    internal static void Change(WidgetInstance? widget, TaskItem task, bool done)
    {
        if (!Usable(widget) || !Hub.Store.Data.Tasks.TryGetValue(Key(widget), out var list)
            || !TryChange(list, task, done, out bool finished)) return;
        Save(widget);
        if (finished) Hub.Island.Feedback.ListFinished(list.Count(t => !string.IsNullOrWhiteSpace(t.Text)));
    }

    internal static void Add(WidgetInstance? widget, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !Usable(widget)) return;
        var lists = Hub.Store.Data.Tasks;
        if (!lists.TryGetValue(Key(widget), out var list)) lists[Key(widget)] = list = [];
        list.Add(new TaskItem { Text = text.Trim() });
        Save(widget);
    }

    /// <summary>Puts a task before all others, or back in its place.</summary>
    internal static void PutFirst(WidgetInstance? widget, TaskItem task, bool first, DateTime now)
    {
        if (!Usable(widget)) return;
        task.First = first ? now : null;
        Save(widget);
    }

    /// <summary>How a day is worked through: what was put first (the last one so put on top), then the lists as they are; what is done at the end.</summary>
    internal static IEnumerable<T> InOrder<T>(IEnumerable<T> tasks, Func<T, TaskItem> task) =>
        tasks.OrderBy(t => task(t).Done).ThenByDescending(t => task(t).First ?? DateTime.MinValue);

    private static void Save(WidgetInstance? widget)
    {
        Hub.Store.SaveData();
        if (widget is not null) Hub.Widgets.WindowOf(widget)?.RefreshTasks();
    }
}

// The undo snapshot lives only as long as its widget and cannot migrate into a restored list.
internal sealed class TaskUndo
{
    private List<TaskItem>? _source;
    private (int Index, TaskItem Item)[] _removed = [];
    internal int Count => _removed.Length;

    internal bool Remove(List<TaskItem> list, TaskItem? single)
    {
        var removed = list.Select((item, index) => (Index: index, Item: item))
            .Where(pair => single is null ? pair.Item.Done : pair.Item == single).ToArray();
        if (removed.Length == 0) return false;
        _source = list;
        _removed = removed;
        for (int i = removed.Length - 1; i >= 0; i--) list.RemoveAt(removed[i].Index);
        return true;
    }

    internal bool Restore(List<TaskItem> list)
    {
        if (_source != list || Count == 0) return false;
        foreach (var (index, item) in _removed)
            list.Insert(Math.Min(index, list.Count), item);
        _removed = [];
        _source = null;
        return true;
    }
}
