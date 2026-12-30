using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>Small themed modal dialogs: confirm, prompt, message. Used wherever the user must decide something.</summary>
public static class Dialogs
{
    internal sealed class DialogWindow : Window
    {
        public readonly StackPanel Body = new();
        public readonly StackPanel Buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };

        public DialogWindow(string title, double width)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = width + 60;
            title = Lang.T(title);
            Title = title;
            SetResourceReference(FontFamilyProperty, "F.Family");
            SetResourceReference(ForegroundProperty, "T.Text");
            Resources.MergedDictionaries.Add(Hub.Theme.SettingsAccent);
            var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible && w is not DialogWindow && w.ShowInTaskbar);
            if (owner is not null) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else { WindowStartupLocation = WindowStartupLocation.CenterScreen; Topmost = true; }

            // Frosted glass with the theme's lens over what is behind (the wallpaper: like the settings window, a
            // dialog must still show up in screenshots, so it never uses live glass).
            var card = new GlassSurface { Margin = new Thickness(30), CornerRadius = new CornerRadius(18), SampleWallpaper = true, AllowLive = false, ShadowSize = 34 };
            var frost = new Border { CornerRadius = new CornerRadius(18), IsHitTestVisible = false };
            frost.SetResourceReference(Border.BackgroundProperty, "T.PopupFrost");
            var stack = new StackPanel { Margin = new Thickness(26, 24, 26, 22) };
            stack.Children.Add(Ui.Text(title, "Text.Sub", 18).With(t => t.Margin = new Thickness(0, 0, 0, 10)));
            stack.Children.Add(Body);
            stack.Children.Add(Buttons);
            card.Content = new Grid { Children = { frost, stack } };
            Content = card;
            card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch (InvalidOperationException) { } } };
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { DialogResult = false; } };
            Loaded += (_, _) =>
            {
                Motion.Enter(card, 12, 250);
                if (Motion.Still) return;
                var scale = new ScaleTransform(0.964, 0.964);
                stack.RenderTransformOrigin = new Point(0.5, 0.5);
                stack.RenderTransform = scale;
                SurfaceTokens.Lift.Move(scale, ScaleTransform.ScaleXProperty, 1);
                SurfaceTokens.Lift.Move(scale, ScaleTransform.ScaleYProperty, 1);
            };
        }

        public Button AddButton(string text, bool? result, string? style = null, bool isDefault = false)
        {
            var b = new Button { Content = Lang.T(text), MinWidth = 92, Margin = new Thickness(8, 0, 0, 0), IsDefault = isDefault, IsCancel = result == false };
            if (style is not null) b.SetResourceReference(StyleProperty, style);
            b.Click += (_, _) => DialogResult = result;
            Buttons.Children.Add(b);
            return b;
        }
    }

    public static bool Confirm(string title, string message, string ok = "Continue", string cancel = "Cancel", string? detail = null, bool defaultCancel = false)
    {
        var d = Start(title, message, string.IsNullOrEmpty(detail) ? null : Ui.Text(Lang.T(detail), "Text.Caption"));
        d.AddButton(cancel, false, isDefault: defaultCancel);
        d.AddButton(ok, true, "Button.Accent", !defaultCancel);
        return d.ShowDialog() == true;
    }

    public static void Message(string title, string message, string? detail = null)
    {
        TextBox? tb = null;
        if (!string.IsNullOrEmpty(detail))
        {
            tb = new TextBox { Text = Lang.T(detail), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 12 };
            tb.SetResourceReference(FrameworkElement.StyleProperty, "TextBox.Bare");
        }
        var d = Start(title, message, tb);
        d.AddButton(Lang.T("OK"), true, "Button.Accent", true);
        d.ShowDialog();
    }

    private static DialogWindow Start(string title, string message, UIElement? detail)
    {
        var d = new DialogWindow(title, 440);
        d.Body.Children.Add(Ui.Text(Lang.T(message), "Text.Muted"));
        if (detail is not null)
        {
            var box = new Border { Margin = new Thickness(0, 14, 0, 0) };
            box.SetResourceReference(FrameworkElement.StyleProperty, "Card.Inset");
            box.Child = detail;
            d.Body.Children.Add(box);
        }
        return d;
    }

    /// <summary>A small question: what is asked, the control that answers it, Cancel and the accented button.</summary>
    private static DialogWindow Ask(string title, string label, FrameworkElement answer, string ok)
    {
        var d = new DialogWindow(title, 400);
        d.Body.Children.Add(Ui.Text(Lang.T(label), "Text.Muted").With(t => t.Margin = new Thickness(0, 0, 0, 10)));
        d.Body.Children.Add(answer);
        d.AddButton(Lang.T("Cancel"), false);
        d.AddButton(ok, true, "Button.Accent", true);
        return d;
    }

    /// <summary>Ask for one line of text. Returns null when cancelled.</summary>
    public static string? Prompt(string title, string label, string initial = "", string ok = "Save")
    {
        var box = new TextBox { Text = initial };
        var d = Ask(title, label, box, ok);
        d.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return d.ShowDialog() == true ? box.Text.Trim() : null;
    }

    /// <summary>Pick one of several options. Returns the index or -1.</summary>
    public static int Choose(string title, string label, IList<string> options, int selected = 0)
    {
        var list = new ListBox { MaxHeight = 280 };
        foreach (var o in options) list.Items.Add(Lang.T(o));
        list.SelectedIndex = Math.Clamp(selected, 0, Math.Max(0, options.Count - 1));
        var d = Ask(title, label, list, Lang.T("Select"));
        // Only on a row: two quick clicks on the scroll bar raise this too.
        list.MouseDoubleClick += (_, e) => { if (e.OriginalSource is DependencyObject at && ItemsControl.ContainerFromElement(list, at) is ListBoxItem) d.DialogResult = true; };
        return d.ShowDialog() == true ? list.SelectedIndex : -1;
    }
}
