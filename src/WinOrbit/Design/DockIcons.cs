using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WinOrbit.Design;

/// <summary>Original 24-unit outlines.</summary>
internal static class DockIcons
{
    internal const string Home = "M3,10 L12,3 21,10 V19 Q21,21 19,21 H15 V14 H9 V21 H5 Q3,21 3,19 Z";
    internal const string Appearance = "M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 M12,2 Q3,12 12,22 M12,2 Q21,12 12,22 M3,9 H21 M3,15 H21";
    internal const string Lens = "M12,2 C9,6 4,11 4,15 A8,7 0 0 0 20,15 C20,11 15,6 12,2 Z M8,15 Q8,18 11,18";
    internal const string Scene = "M5,4 H19 Q22,4 22,7 V17 Q22,20 19,20 H5 Q2,20 2,17 V7 Q2,4 5,4 Z M3,16 L8,11 12,15 17,10 22,15 M8,8 h0.1";
    internal const string Island = "M8,6 H16 A6,6 0 0 1 16,18 H8 A6,6 0 0 1 8,6 Z M7,12 H9 M13,11 V13 M16,10 V14";
    internal const string Master = "M6,3 V8 M6,14 V21 M12,3 V13 M12,19 V21 M18,3 V5 M18,11 V21 M6,8 A3,3 0 1 0 6,14 A3,3 0 1 0 6,8 M12,13 A3,3 0 1 0 12,19 A3,3 0 1 0 12,13 M18,5 A3,3 0 1 0 18,11 A3,3 0 1 0 18,5";
    internal const string Widgets = "M4,3 H9 V10 H3 V4 Q3,3 4,3 Z M14,3 H20 Q21,3 21,4 V10 H14 Z M3,14 H9 V21 H4 Q3,21 3,20 Z M14,14 H21 V20 Q21,21 20,21 H14 Z";
    internal const string Meter = "M4,18 A10,10 0 1 1 20,18 M12,14 L17,8 M8,20 H16 M6,11 h1 M12,6 v1";
    internal const string Desktop = "M4,4 H20 Q22,4 22,6 V15 Q22,17 20,17 H4 Q2,17 2,15 V6 Q2,4 4,4 Z M12,17 V21 M7,21 H17";
    internal const string Profiles = "M12,3 L22,8 12,13 2,8 Z M2,12 L12,17 22,12 M2,16 L12,21 22,16";
    internal const string Settings = "M3,7 H7 M13,7 H21 M3,17 H12 M18,17 H21 M7,7 A3,3 0 1 0 13,7 A3,3 0 1 0 7,7 M12,17 A3,3 0 1 0 18,17 A3,3 0 1 0 12,17";
    internal const string About = "M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2 M12,11 V17 M12,7 V7.3";

    internal static Grid Label(string path, string name)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        var icon = new Path
        {
            Data = geometry, StrokeThickness = 1.85, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        };
        icon.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1)
        });
        row.Children.Add(new Viewbox { Width = 20, Height = 20, Child = new Canvas { Width = 24, Height = 24, Children = { icon } } });
        var label = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(label, 1);
        row.Children.Add(label);
        return row;
    }
}
