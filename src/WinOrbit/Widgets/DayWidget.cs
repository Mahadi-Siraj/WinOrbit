using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Day;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>Your day on the desktop: the same board as the island's Day tab. In a low size only the line, the times and the glass.</summary>
internal sealed class DayWidget : WidgetView
{
    /// <summary>Below this height there is no room for what is next, the tasks and the week.</summary>
    internal const double Low = 280;
    private readonly DayBoard _board;

    public DayWidget(WidgetInstance i) : base(i)
    {
        _board = new DayBoard(i.Height < Low ? DayPlace.Medium : DayPlace.Large);
        Children.Add(_board);
        // Pulled past the border between the two layouts with the corner grip.
        SizeChanged += (_, _) => { if (Running && Instance.Height < Low != (_board.Place == DayPlace.Medium)) Dispatcher.BeginInvoke(() => Host?.Rebuild()); };
    }

    protected override void OnStart() => _board.Start();
    protected override void OnStop() => _board.Stop();

    public override void BuildMenu(ItemCollection items) => DayMenu(items);

    /// <summary>What every widget of the day can do from its menu.</summary>
    internal static void DayMenu(ItemCollection items)
    {
        items.Add(Item("Drink a glass of water", Hub.Day.Sip));
        foreach (var id in DayBook.KindIds)
        {
            var kind = id;
            var runs = Hub.Day.Run?.Kind == kind;
            items.Add(Item((runs ? Lang.T("Stop ") : Lang.T("Start ")) + Hub.Day.Name(kind), () => Hub.Day.Toggle(kind), runs));
        }
        if (Hub.Day.CanUndo) items.Add(Item("Undo the last correction", Hub.Day.Undo));
        items.Add(new Separator());
        items.Add(Item("Names, goals and water…", () => App.Current.ShowSetting("island", "Day tab")));
    }
}
