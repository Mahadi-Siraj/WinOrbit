using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Day;

/// <summary>The song that plays: its cover, its name and three buttons.</summary>
internal sealed class DashboardSong : Grid
{
    private readonly Border _cover = new() { Width = 92, Height = 92, CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock _title = Ui.Text("", "Text.Body", 15, FontWeights.SemiBold), _artist = Ui.Text("", "Text.Caption", 13, null, "T.Text2");
    private readonly Button _play;
    private Action? _came;

    internal bool HasSong { get; private set; }

    internal DashboardSong()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition());
        _cover.SetResourceReference(Border.BackgroundProperty, "T.Input");
        foreach (var t in new[] { _title, _artist }) { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; }
        _play = Ui.IconButton(Glyph.Play, "Play or pause", () => Hub.Media.PlayPause(), 38);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-9, 6, 0, 0) };
        buttons.Children.Add(Ui.IconButton(Glyph.Previous, "Previous", () => Hub.Media.Previous(), 38));
        buttons.Children.Add(_play);
        buttons.Children.Add(Ui.IconButton(Glyph.Next, "Next", () => Hub.Media.Next(), 38));
        Children.Add(_cover);
        Children.Add(new StackPanel { Margin = new Thickness(16, 2, 0, 0), Children = { _title, _artist, buttons } }.At(0, 1));
    }

    internal void Start(Action came)
    {
        if (_came is not null) return;
        _came = came;
        Hub.Media.Changed += Show;
        Show();
    }

    internal void Stop()
    {
        if (_came is null) return;
        _came = null;
        Hub.Media.Changed -= Show;
    }

    private void Show()
    {
        var m = Hub.Media;
        HasSong = m.HasTrack;
        _title.Text = m.DisplayTitle;
        _title.ToolTip = m.DisplayTitle;
        _artist.Text = m.Artist;
        _artist.Visibility = m.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _play.Content = m.IsPlaying ? Glyph.Pause : Glyph.Play;
        _cover.Child = m.Art is null ? Ui.Icon(Glyph.Music, 26, "T.Text2").With(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; }) : null;
        if (m.Art is { } art) _cover.Background = new ImageBrush(art) { Stretch = System.Windows.Media.Stretch.UniformToFill };
        else _cover.SetResourceReference(Border.BackgroundProperty, "T.Input");
        _came?.Invoke();
    }
}
