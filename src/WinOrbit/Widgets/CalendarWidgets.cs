using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Shapes = System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

internal sealed class CalendarWidget : WidgetView
{
    private readonly MonthView _month = new();
    private readonly DispatcherTimer _midnight = new();

    public CalendarWidget(WidgetInstance i) : base(i)
    {
        Children.Add(_month);
        SizeChanged += (_, e) => { _month.CellSize = Math.Clamp(Math.Min((e.NewSize.Width - 8) / 7.4, (e.NewSize.Height - 54) / 6.3), 20, 44); _month.Build(); };
        _midnight.Tick += (_, _) => { _month.ShowToday(); Arm(); };
    }

    private void Arm() { _midnight.Interval = DateTime.Today.AddDays(1) - DateTime.Now + TimeSpan.FromSeconds(2); _midnight.Start(); }
    protected override void OnStart() { _month.ShowToday(); Arm(); }
    protected override void OnStop() => _midnight.Stop();
    public override void BuildMenu(ItemCollection items) => items.Add(Item("Go to today", _month.ShowToday));
}
