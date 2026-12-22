using WinOrbit.Core;

namespace WinOrbit.Services;

internal static class TaskLists
{
    internal static IEnumerable<WidgetInstance> Visible(AppSettings settings) =>
        settings.Layout.WidgetsVisible
            ? settings.Widgets.Where(w => w.Visible && w.Kind == "tasks").DistinctBy(w => w.Id)
            : [];

    internal static string Title(WidgetInstance widget) =>
        widget.Variant == "objectives" ? "Today's objectives" : widget.Opt("title", "Tasks");

    internal static bool Open(TaskItem item) => !item.Done && !string.IsNullOrWhiteSpace(item.Text);

    internal static bool TryChange(List<TaskItem> list, TaskItem task, bool done, out bool finished)
    {
        finished = false;
        if (!list.Contains(task) || task.Done == done || string.IsNullOrWhiteSpace(task.Text)) return false;
        task.Done = done;
        finished = done && !list.Any(Open);
        return true;
    }

    internal static void Change(WidgetInstance widget, TaskItem task, bool done)
    {
        if (!Visible(Hub.Settings).Contains(widget) || !Hub.Store.Data.Tasks.TryGetValue(widget.Id, out var list)
            || !TryChange(list, task, done, out bool finished)) return;
        Save(widget);
        if (finished) Hub.Island.Feedback.ListFinished(list.Count(t => !string.IsNullOrWhiteSpace(t.Text)));
    }

    internal static void Add(WidgetInstance widget, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !Visible(Hub.Settings).Contains(widget)) return;
        var lists = Hub.Store.Data.Tasks;
        if (!lists.TryGetValue(widget.Id, out var list)) lists[widget.Id] = list = [];
        list.Add(new TaskItem { Text = text.Trim() });
        Save(widget);
    }

    private static void Save(WidgetInstance widget)
    {
        Hub.Store.SaveData();
        Hub.Widgets.WindowOf(widget)?.RefreshTasks();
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
