using WinOrbit.Core;
using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class TaskCommandTests
{
    [Theory]
    [InlineData("/task", true)]
    [InlineData("/TASK add groceries", true)]
    [InlineData("/task\topen", true)]
    [InlineData("/taskbar", false)]
    [InlineData("task manager", false)]
    public void Explicit_command_keeps_app_search_available(string query, bool matches)
        => Assert.Equal(matches, TaskCommand.Matches(query));

    [Fact]
    public void Rows_are_local_and_include_only_visible_lists()
    {
        var settings = new AppSettings { Widgets = [
            new() { Id = "a", Kind = "tasks" }, new() { Id = "b", Kind = "tasks", Variant = "objectives" },
            new() { Id = "h", Kind = "tasks", Visible = false }, new() { Id = "c", Kind = "clock" }
        ] };
        var data = new UserData { Tasks = {
            ["a"] = [new() { Text = "Buy coffee beans" }, new() { Text = "Done", Done = true }],
            ["h"] = [new() { Text = "Hidden" }], ["c"] = [new() { Text = "Old" }]
        } };
        List<LauncherItem> Find(string q, int max = 8) => TaskCommand.Items(q, settings, data, max);
        Assert.Equal("Buy coffee beans", Assert.Single(Find("/task")).Title);
        Assert.Equal("Buy coffee beans", Assert.Single(Find("/task BEANS buy")).Title);
        Assert.Equal("Done", Assert.Single(Find("/task done")).Title);
        Assert.Equal("No matching tasks", Assert.Single(Find("/task missing")).Title);
        var add = Find("/task add Pack lunch");
        Assert.Equal(2, add.Count);
        Assert.All(add, i =>
        {
            Assert.Equal("Pack lunch", i.Subtitle);
            Assert.Equal(ItemKind.Checklist, i.Kind);
            LauncherIndex.Used(i); // No store or usage history is needed.
        });
        Assert.Single(Find("/task add Pack lunch", 1));
        Assert.Empty(Find("/task", 0));
        settings.Layout.WidgetsVisible = false;
        Assert.Equal("No visible task lists", Assert.Single(Find("/task")).Title);
        // What was typed on the Day tab has no widget, and is a list all the same.
        data.Tasks[UserData.DayTasksKey] = [new() { Text = "Buy milk" }];
        Assert.Equal(("Buy milk", "Your day · Enter to complete"), (Find("/task")[0].Title, Assert.Single(Find("/task")).Subtitle));
        Assert.Equal("Add to Your day", Assert.Single(Find("/task add x")).Title);
    }

    [Fact]
    public void Only_crossing_to_zero_open_items_finishes_a_list()
    {
        TaskItem a = new() { Text = "A" }, b = new() { Text = "B" };
        List<TaskItem> items = [a, b, new() { Text = "  " }];
        Assert.True(TaskLists.TryChange(items, a, true, out var first));
        Assert.False(first);
        Assert.True(TaskLists.TryChange(items, b, true, out var last));
        Assert.True(last);
        Assert.False(TaskLists.TryChange(items, b, true, out _));
        Assert.False(TaskLists.TryChange(items, new() { Text = "A" }, true, out _));
        Assert.True(TaskLists.TryChange(items, b, false, out var reopened));
        Assert.False(reopened);
    }

    [Fact]
    public void Undo_restores_order_without_losing_new_work_or_crossing_lists()
    {
        TaskItem a = new() { Done = true }, b = new(), c = new() { Done = true }, d = new();
        List<TaskItem> items = [a,b,c];
        var undo = new TaskUndo();
        Assert.True(undo.Remove(items, null));
        Assert.Equal(2, undo.Count);
        Assert.Same(b, Assert.Single(items));
        items.Add(d);
        Assert.False(undo.Restore([]));
        Assert.True(undo.Restore(items));
        Assert.Equal([a,b,c,d], items);
        Assert.False(undo.Restore(items));
        Assert.True(undo.Remove(items, b));
        Assert.True(undo.Restore(items));
        Assert.Equal([a,b,c,d], items);
    }
}
