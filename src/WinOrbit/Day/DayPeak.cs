using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Widgets;

namespace WinOrbit.Day;

/// <summary>
/// The hill of one kind: the same curve as on the day's line, but it grows with the time you give it, inside the outline
/// of the hill it wants to be (the goal). Past the goal it stands a little above the outline.
/// </summary>
internal sealed class HillFace : FrameworkElement
{
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(HillFace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty GhostProperty = DependencyProperty.Register("Ghost", typeof(Brush), typeof(HillFace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty HeightNowProperty = DependencyProperty.Register("HeightNow", typeof(double), typeof(HillFace), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The highest a hill gets, where 1 is its goal.</summary>
    internal const double Top = 1.12;

    internal HillFace(string ink)
    {
        IsHitTestVisible = false;
        SetResourceReference(InkProperty, ink);
        SetResourceReference(GhostProperty, "T.Text2");
    }

    /// <summary>How high for so much time. No goal: an hour is a whole hill, so there is still something to see.</summary>
    internal static double Level(TimeSpan time, int goalMinutes)
    {
        var level = time.TotalMinutes / (goalMinutes > 0 ? goalMinutes : 60);
        return level <= 0 ? 0 : Math.Clamp(level, 0.04, goalMinutes > 0 ? Top : 1);
    }

    internal void Grow(double level, bool move)
    {
        if (!move || Motion.Intensity <= 0.01) { Rest(); SetValue(HeightNowProperty, level); return; }
        Springs.To(this, HeightNowProperty, level, 0.5, 0.6);
    }

    internal void Rest() => Springs.Stop(this, HeightNowProperty);

    private static StreamGeometry Hill(double w, double floor, double tall)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, floor), true, false);
            c.BezierTo(new Point(w * 0.24, floor), new Point(w * 0.26, floor - tall), new Point(w * 0.5, floor - tall), true, true);
            c.BezierTo(new Point(w * 0.74, floor - tall), new Point(w * 0.76, floor), new Point(w, floor), true, true);
        }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 12 || h < 12 || GetValue(InkProperty) is not Brush ink || GetValue(GhostProperty) is not Brush ghost) return;
        double floor = h - 1, goal = (h - 3) / Top;
        var level = Math.Clamp((double)GetValue(HeightNowProperty), 0, Top);
        if (level > 0)
        {
            var hill = Hill(w, floor, goal * level);
            dc.PushOpacity(0.26);
            dc.DrawGeometry(ink, null, hill);
            dc.Pop();
            var pen = new Pen(ink, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawGeometry(null, pen, hill);
        }
        var dots = new Pen(ghost, 1.2) { DashStyle = new DashStyle([0.1, 3.2], 0), DashCap = PenLineCap.Round };
        dots.Freeze();
        dc.PushOpacity(0.8);
        dc.DrawGeometry(null, dots, Hill(w, floor, goal));
        dc.Pop();
    }
}

/// <summary>A hill with its time and name under it. Press to start the kind, press again to stop.</summary>
internal sealed class DayPeak : Button
{
    private readonly string _kind;
    private readonly HillFace _hill;
    private readonly TextBlock _icon, _time, _name;
    private bool _shown;

    internal DayPeak(string kind)
    {
        _kind = kind;
        var key = DayLine.ColourKey(kind);
        SetResourceReference(StyleProperty, "Button.Ghost");
        Padding = new Thickness(6, 2, 6, 5);
        MinWidth = 0;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        _hill = new HillFace(key);
        _icon = Ui.Icon(Glyph.Play, 9, key);
        _icon.VerticalAlignment = VerticalAlignment.Center;
        _icon.Margin = new Thickness(0, 0, 6, 0);
        _time = WidgetLook.Data("", 14, "T.Text");
        _name = WidgetLook.Caps("", 9.5);
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.Children.Add(_hill);
        g.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 1), Children = { _icon, _time } }.At(1, 0));
        g.Children.Add(_name.At(2, 0));
        Content = g;
        Click += (_, _) => Hub.Day.Toggle(_kind);
    }

    internal void Show(TimeSpan today, bool running)
    {
        var name = Hub.Day.Name(_kind);
        var goal = Math.Clamp(Hub.Day.Kind(_kind).GoalMinutes, 0, 24 * 60);
        var reached = goal > 0 && today.TotalMinutes >= goal;
        _hill.Grow(HillFace.Level(today, goal), _shown && IsVisible);
        _shown = true;
        _icon.Text = running ? "\uE71A" : reached ? Glyph.Check : Glyph.Play;
        _time.Text = DayMath.Short(today);
        WidgetLook.SetCaps(_name, name);
        _name.SetResourceReference(TextBlock.ForegroundProperty, running ? DayLine.ColourKey(_kind) : "T.Text2");
        var of = goal > 0 ? Lang.F($" of {DayMath.Long(TimeSpan.FromMinutes(goal))}") : "";
        AutomationProperties.SetName(this, Lang.F($"{name}: {DayMath.Long(today)}{of} today{(reached ? Lang.T(", goal reached") : "")}, {(running ? Lang.T("running. Press to stop") : Lang.T("press to start"))}"));
        ToolTip = (running ? Lang.F($"{DayMath.Long(today)}{of} · press to stop") : Lang.F($"{DayMath.Long(today)}{of} · press to start"));
    }

    internal void Rest() => _hill.Rest();
}
