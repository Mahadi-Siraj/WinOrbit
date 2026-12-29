using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using WinOrbit.Core;
using WinOrbit.Design;

namespace WinOrbit.Widgets;

internal sealed class MediaWidget : WidgetView
{
    private readonly Border _art = new() { CornerRadius = new CornerRadius(14) };
    private readonly TextBlock _artGlyph = Ui.Icon(Glyph.Music, 26, "T.Accent");
    private readonly TextBlock _title = Ui.Text("", "Text.Sub", 16), _artist = Ui.Text("", "Text.Caption", 12.5);
    private readonly TextBlock _source;
    private readonly Button _play;
    private readonly StackPanel _controls = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 6, 0, 0) };

    private bool Caption => Instance.Variant == "caption";
    private bool Listening => Instance.Variant == "listening";
    private readonly System.Windows.Documents.Run _first = new(), _second = new();

    public MediaWidget(WidgetInstance i) : base(i)
    {
        if (Listening)
        {
            _play = new Button();
            _source = BuildListening();
            return;
        }
        if (Caption)
        {
            _play = Ui.IconButton(Glyph.Play, "Play or pause", () => Hub.Media.PlayPause(), 34, "Button.IconAccent");
            _source = BuildCaption();
            return;
        }
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _art.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
        _art.Child = _artGlyph;
        _art.SetBinding(WidthProperty, new System.Windows.Data.Binding("ActualHeight") { Source = _art });
        Children.Add(_art);
        _title.TextTrimming = TextTrimming.CharacterEllipsis; _title.TextWrapping = TextWrapping.NoWrap;
        _artist.TextTrimming = TextTrimming.CharacterEllipsis; _artist.TextWrapping = TextWrapping.NoWrap;
        var sp = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(WidgetLook.Head("Now playing", out _source).With(h => h.Margin = new Thickness(0, 0, 0, 7)));
        sp.Children.Add(_title); sp.Children.Add(_artist);
        _controls.Children.Add(Ui.IconButton(Glyph.Previous, "Previous track", () => Hub.Media.Previous()));
        _play = Ui.IconButton(Glyph.Play, "Play or pause", () => Hub.Media.PlayPause(), 36, "Button.IconAccent");
        _play.Margin = new Thickness(4, 0, 4, 0);
        _controls.Children.Add(_play);
        _controls.Children.Add(Ui.IconButton(Glyph.Next, "Next track", () => Hub.Media.Next()));
        sp.Children.Add(_controls);
        Children.Add(sp.At(0, 1));
    }

    /// <summary>
    /// The caption look, for desktop skins: no artwork and no card, just the playing app in spaced capitals between
    /// two hairlines, the title and the artist, centred. The controls appear while the pointer is over it.
    /// </summary>
    private TextBlock BuildCaption()
    {
        Background = Brushes.Transparent;   // the pointer counts anywhere on it, not only over the letters
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 9) };
        Shapes.Rectangle Rule() => new Shapes.Rectangle { Width = 22, Height = 1, VerticalAlignment = VerticalAlignment.Center }.With(r => r.SetResourceReference(Shapes.Shape.FillProperty, "T.Text3"));
        var source = WidgetLook.Caps("Now playing", 10.5, "T.Text2");
        source.Margin = new Thickness(10, 0, 10, 0);
        head.Children.Add(Rule()); head.Children.Add(source); head.Children.Add(Rule());
        foreach (var t in new[] { _title, _artist }) { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }
        _title.FontSize = 17; _title.FontWeight = FontWeights.SemiBold;
        _artist.Margin = new Thickness(0, 2, 0, 0);
        _controls.Children.Add(Ui.IconButton(Glyph.Previous, "Previous track", () => Hub.Media.Previous(), 30));
        _play.Margin = new Thickness(4, 0, 4, 0);
        _controls.Children.Add(_play);
        _controls.Children.Add(Ui.IconButton(Glyph.Next, "Next track", () => Hub.Media.Next(), 30));
        _controls.HorizontalAlignment = HorizontalAlignment.Center;
        _controls.Margin = new Thickness(0, 6, 0, 0);
        _controls.Opacity = 0;
        sp.Children.Add(head); sp.Children.Add(_title); sp.Children.Add(_artist); sp.Children.Add(_controls);
        Children.Add(sp);
        MouseEnter += (_, _) => Motion.To(_controls, OpacityProperty, ControlsOpacity(true), 160);
        MouseLeave += (_, _) => Motion.To(_controls, OpacityProperty, 0, 220);
        return source;
    }

    /// <summary>
    /// The listening look, for desktop skins: "# Now you're listening #" in spaced capitals over a hairline, then the
    /// artist and the song on one line, the song in the accent colour. Double-click plays or pauses.
    /// </summary>
    private TextBlock BuildListening()
    {
        Background = Brushes.Transparent;
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var head = WidgetLook.Caps("", 12.5, "T.Text").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.FontWeight = FontWeights.SemiBold; });
        var rule = new Border { Height = 1.2, Margin = new Thickness(0, 7, 0, 7) };
        rule.SetResourceReference(Border.BackgroundProperty, "T.Text");
        var line = new TextBlock { FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, FontWeight = WidgetLook.Current.CapsWeight };
        if (WidgetLook.Current.Text is { } family) line.FontFamily = family;
        _first.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "T.Text");
        _second.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "T.AccentText");
        line.Inlines.Add(_first); line.Inlines.Add(_second);
        sp.Children.Add(head); sp.Children.Add(rule); sp.Children.Add(line);
        Children.Add(sp);
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Hub.Media.PlayPause(); e.Handled = true; } };
        return head;
    }

    /// <summary>
    /// The listening look's lines: the heading, then the first part (artist, or the app when there is no artist, with a
    /// dot after it) and the song. Nothing playing gives a quiet heading and a hint.
    /// </summary>
    internal static (string Head, string First, string Second) ListeningLines(bool hasTrack, string title, string artist, string source)
    {
        if (!hasTrack) return (Lang.T("Nothing playing"), "", Lang.T("Start music in any app"));
        var who = !string.IsNullOrWhiteSpace(artist) ? artist.Trim() : source?.Trim() ?? "";
        return (Lang.T("# Now you're listening #"), who.Length > 0 ? who + " • " : "", title.Trim());
    }

    private void UpdateListening()
    {
        var m = Hub.Media;
        var (head, first, second) = ListeningLines(m.HasTrack, m.DisplayTitle, m.Artist, m.Source);
        WidgetLook.SetCaps(_source, head);
        _first.Text = ClockWidget.Track(first.ToUpper(CultureInfo.CurrentCulture), WidgetLook.Current.CapsGap);
        _second.Text = ClockWidget.Track(second.ToUpper(CultureInfo.CurrentCulture), WidgetLook.Current.CapsGap);
        _second.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, m.HasTrack ? "T.AccentText" : "T.Text2");
    }

    private double ControlsOpacity(bool hover) => Caption && !hover ? 0 : Hub.Media.HasTrack ? 1 : 0.45;

    private void Update()
    {
        if (Listening) { UpdateListening(); return; }
        var m = Hub.Media;
        var has = m.HasTrack;
        _title.Text = has ? m.DisplayTitle : Lang.T("Nothing playing");
        _artist.Text = has ? (string.IsNullOrWhiteSpace(m.Artist) ? m.Source : m.Artist) : Lang.T("Start music in any app");
        WidgetLook.SetCaps(_source, has && !string.IsNullOrWhiteSpace(m.Source) ? m.Source : "Now playing");
        _play.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        _controls.Opacity = ControlsOpacity(IsMouseOver);
        if (has && m.Art is not null) { _art.Background = new ImageBrush(m.Art) { Stretch = Stretch.UniformToFill }.With(b => RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality)); _artGlyph.Visibility = Visibility.Collapsed; }
        else { _art.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft"); _artGlyph.Visibility = Visibility.Visible; }
    }

    protected override void OnStart() { Hub.Media.Changed += Update; Update(); }
    protected override void OnStop() => Hub.Media.Changed -= Update;
    internal static readonly (string Label, string Value)[] Styles =
        [(Lang.T("Artwork and controls"), ""), (Lang.Key("Record|the disc"), "record"), ("Caption", "caption"), (Lang.T("Now you're listening"), "listening")];

    public override void BuildMenu(ItemCollection items) => StyleMenu(items, Choice("Style", "variant", Styles));

    internal static void StyleMenu(ItemCollection items, MenuItem styles)
    {
        items.Add(styles);
        items.Add(Item("Open sound output settings", () => Island.IslandWindow.OpenUri("ms-settings:sound")));
    }
}
