using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Services;
using WinOrbit.Design;
using WinOrbit.Island;

namespace WinOrbit.Shell.Pages;

/// <summary>
/// One charging animation to choose: a small screen that really draws it, still until the pointer or the keyboard is on
/// it, then once through. It holds its shader only while it can be seen.
/// </summary>
internal sealed class ChargeTile : RadioButton
{
    private const double PictureWidth = 144, PictureHeight = 81, Still = SceneWave.Settled + 0.25;
    private readonly ChargeStyle _style;
    private readonly Border _screen = new() { Width = PictureWidth, Height = PictureHeight, ClipToBounds = true };
    private readonly FrameLoop _frames;
    private GlowCentre? _scene;
    private double _at;

    /// <param name="choose">Called however it is chosen: a screen reader selects without a click.</param>
    /// <param name="preview">Called on a click, also on the one that is already chosen.</param>
    internal ChargeTile(ChargeStyle style, string name, string about, bool chosen, Action choose, Action preview)
    {
        _style = style;
        _frames = new FrameLoop(dt =>
        {
            _at += dt / Motion.TimeScale;
            if (_at >= ChargeWave.Seconds) Rest();
            else _scene?.Draw(_at);
        });
        SetResourceReference(StyleProperty, "PictureChoice");
        GroupName = "charging animation";
        IsChecked = chosen;
        Margin = new Thickness(0, 0, 6, 6);
        AutomationProperties.SetName(this, name);
        AutomationProperties.SetHelpText(this, about);

        _screen.SetResourceReference(Border.BackgroundProperty, "T.Input");
        _screen.Clip = new RectangleGeometry(new Rect(0, 0, PictureWidth, PictureHeight), 8, 8);
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 7, 0, 0) };
        title.Children.Add(Ui.Text(name, "Text.Body", 13, FontWeights.SemiBold));
        var mark = Ui.Icon(Glyph.Check, 11, "T.Accent").With(t => { t.Margin = new Thickness(7, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; });
        title.Children.Add(mark);
        var stack = new StackPanel { Width = PictureWidth };
        stack.Children.Add(_screen);
        stack.Children.Add(title);
        stack.Children.Add(Ui.Text(about, "Text.Caption", 11.5).With(t => t.Margin = new Thickness(2, 1, 0, 0)));
        Content = stack;

        void Mark() => mark.Visibility = IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Mark();
        Checked += (_, _) => { Mark(); choose(); };
        Unchecked += (_, _) => Mark();
        Click += (_, _) => preview();
        MouseEnter += (_, _) => Move();
        MouseLeave += (_, _) => Rest();
        GotKeyboardFocus += (_, _) => Move();
        LostKeyboardFocus += (_, _) => Rest();
        IsVisibleChanged += (_, _) => Show(IsVisible);
        Unloaded += (_, _) => Show(false);
    }

    private void Show(bool on)
    {
        if (on == (_scene is not null)) return;
        if (on)
        {
            _scene = new GlowCentre(PictureWidth, PictureHeight, GlowCue.Charging, 100, null, ripple: false, new ChargeScene(64, _style));
            _screen.Child = _scene;
            Rest();
            if (Hub.Ready && Hub.Wallpaper.Preview(Monitors.Primary.Device) is { } wallpaper)
                _screen.Background = new ImageBrush(wallpaper) { Stretch = Stretch.UniformToFill };
            return;
        }
        _frames.Run(false);
        _screen.Child = null;
        _scene?.Release();
        _scene = null;
    }

    private void Move()
    {
        if (_scene is null || Motion.Intensity <= 0.01 || !SystemParameters.ClientAreaAnimation) return;
        _at = 0;
        _frames.Run(true);
    }

    private void Rest()
    {
        _frames.Run(false);
        _scene?.Draw(Still);
    }
}
