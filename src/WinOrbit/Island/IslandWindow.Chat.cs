using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WinOrbit.Design;
using WinOrbit.Services;
using WinOrbit.Shell.Pages;

namespace WinOrbit.Island;

/// <summary>
/// The AI chat tab (only while AI chat is on): your messages on the right in your accent colour, the model's answers on
/// the left as selectable plain text that grows while it streams, a Stop button while it writes, and New chat. The
/// conversation lives in <see cref="AiChat"/> (memory only), so it survives the island closing and is shared by every
/// display's island.
/// </summary>
public partial class IslandWindow
{
    internal const string GlyphAi = "", GlyphSend = "", GlyphStop = "";
    private TextBox? _chatInput;
    private StackPanel? _chatList;
    private ScrollViewer? _chatScroll;
    private Button? _chatSend;
    private TextBlock? _chatHead;
    private readonly List<(AiTurn Turn, TextBox Text, TextBlock Note, FrameworkElement Dots)> _chatRows = new();
    private bool _chatHooked;

    private void RenderChat()
    {
        if (!_chatHooked)
        {
            _chatHooked = true;
            Action changed = () =>
            {
                if (Hub.AiChat.Turns.Count == 0) _chatInput?.Clear();
                if (_expanded && _tab == "ai") UpdateChat();
                else if (Hub.AiChat.Turns.Count == 0) { _chatList?.Children.Clear(); TabAi.Children.Clear(); _chatRows.Clear(); }
            };
            Hub.AiChat.Changed += changed;
            Closed += (_, _) => Hub.AiChat.Changed -= changed;
        }
        var draft = _chatInput?.Text;   // half a message survives closing the island or a look at another tab
        TabAi.Children.Clear();
        _chatRows.Clear();
        var root = Ui.Grid("*", "auto,*,auto");
        root.PreviewMouseDown += (_, e) => { if (e.OriginalSource is not System.Windows.Controls.Primitives.ScrollBar) SetInteractive(true); };

        // Header: what you're talking to, and New chat.
        var head = new Grid { Margin = new Thickness(2, 0, 0, 8) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(Ui.Icon(GlyphAi, 13, "T.Own.ai").With(t => { t.Margin = new Thickness(0, 0, 8, 0); t.VerticalAlignment = VerticalAlignment.Center; }));
        _chatHead = Ui.Text("", "Text.Caption", 12).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; t.MaxWidth = 300; });
        title.Children.Add(_chatHead);
        head.Children.Add(title);
        head.Children.Add(Ui.IconButton(Glyph.Add, "New chat", () => { Hub.AiChat.Clear(); _chatInput?.Focus(); }, 26).With(b => b.HorizontalAlignment = HorizontalAlignment.Right));
        root.Children.Add(head);

        _chatList = new StackPanel { Margin = new Thickness(0, 0, 6, 4) };
        _chatScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _chatList };
        root.Children.Add(_chatScroll.At(1, 0));

        // The message box: Enter sends, Shift+Enter starts a new line.
        var box = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 4, 4, 4), Margin = new Thickness(0, 6, 0, 0) };
        box.SetResourceReference(StyleProperty, "Card.Inset");
        var row = Ui.Grid("*,auto", "auto");
        var hint = Ui.Text(Lang.T("Message…"), "Text.Caption", 13).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.IsHitTestVisible = false; t.Margin = new Thickness(2, 0, 0, 0); });
        _chatInput = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 84, MinHeight = 26, VerticalContentAlignment = VerticalAlignment.Center, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _chatInput.SetResourceReference(StyleProperty, "TextBox.Bare");
        System.Windows.Automation.AutomationProperties.SetName(_chatInput, Lang.T("Message to the AI"));
        _chatInput.TextChanged += (_, _) => { hint.Visibility = _chatInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; UpdateChatButton(); };
        _chatInput.PreviewMouseDown += (_, _) => { SetInteractive(true); Dispatcher.BeginInvoke(() => _chatInput.Focus()); };
        _chatInput.PreviewKeyDown += OnChatKey;
        row.Children.Add(hint);
        row.Children.Add(_chatInput);
        _chatSend = new Button { Width = 30, Height = 30, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.Hand };
        _chatSend.SetResourceReference(StyleProperty, "Button.Accent");
        _chatSend.Template = RoundTemplate();
        _chatSend.Click += (_, _) => { if (Hub.AiChat.Busy) Hub.AiChat.Stop(); else SendChat(); };
        row.Children.Add(_chatSend.At(0, 1));
        box.Child = row;
        root.Children.Add(box.At(2, 0));
        TabAi.Children.Add(root);
        UpdateChat();
        if (!string.IsNullOrEmpty(draft)) { _chatInput.Text = draft; _chatInput.CaretIndex = draft.Length; }
        if (_interactive) Dispatcher.BeginInvoke(() => _chatInput?.Focus());
    }

    private static ControlTemplate RoundTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var b = new FrameworkElementFactory(typeof(Border));
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        b.SetResourceReference(Border.BackgroundProperty, "T.Accent");
        var c = new FrameworkElementFactory(typeof(ContentPresenter));
        c.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        c.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        b.AppendChild(c);
        t.VisualTree = b;
        return t;
    }

    private void OnChatKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; SendChat(); }
    }

    private void SendChat()
    {
        if (_chatInput is null || Hub.AiChat.Busy) return;
        var text = _chatInput.Text;
        if (text.Trim().Length == 0) return;
        _chatInput.Clear();
        _ = Hub.AiChat.SendAsync(text);
    }

    private void UpdateChatButton()
    {
        if (_chatSend is null || _chatInput is null) return;
        var busy = Hub.AiChat.Busy;
        _chatSend.Content = Ui.Icon(busy ? GlyphStop : GlyphSend, busy ? 11 : 13, "T.OnAccent");
        _chatSend.ToolTip = busy ? Lang.T("Stop") : Lang.T("Send (Enter)");
        System.Windows.Automation.AutomationProperties.SetName(_chatSend, busy ? Lang.T("Stop the answer") : Lang.T("Send"));
        _chatSend.Opacity = busy || _chatInput.Text.Trim().Length > 0 ? 1 : 0.45;
    }

    /// <summary>Brings the tab up to date: new turns get bubbles, the answer being written gets its new text.</summary>
    private void UpdateChat()
    {
        if (_chatList is null || _chatHead is null) return;
        var chat = Hub.AiChat;
        var p = AiChat.Current;
        var where = Uri.TryCreate(AiChat.BaseUrl, UriKind.Absolute, out var u) ? (NetworkGate.IsLoopback(u) ? Lang.T("on this PC") : u.Host) : "";
        _chatHead.Text = AiChat.Model.Length > 0 ? $"{AiChat.Model} · {where}" : p.Name;
        UpdateChatButton();

        var turns = chat.Turns;
        var same = _chatList.Children.Count > 0 && _chatRows.Count == turns.Count && _chatRows.Select(r => r.Turn).SequenceEqual(turns);
        var nearEnd = _chatScroll is null || _chatScroll.VerticalOffset >= _chatScroll.ScrollableHeight - 24;
        if (!same)
        {
            _chatList.Children.Clear();
            _chatRows.Clear();
            if (turns.Count == 0) _chatList.Children.Add(ChatEmpty());
            foreach (var t in turns) _chatList.Children.Add(ChatBubble(t));
        }
        foreach (var (turn, text, note, dots) in _chatRows)
        {
            if (text.Text != turn.Text) text.Text = turn.Text;
            text.Visibility = turn.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var writing = !turn.FromUser && chat.Busy && turn == turns[^1];
            dots.Visibility = writing && turn.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            note.Text = turn.Note;
            note.Visibility = turn.Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (turn.Failed) note.SetResourceReference(TextBlock.ForegroundProperty, "T.Danger");
        }
        if (nearEnd || !same) _chatScroll?.ScrollToEnd();
    }

    private FrameworkElement ChatEmpty()
    {
        var panel = new StackPanel { Margin = new Thickness(6, 18, 6, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var glow = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        glow.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
        glow.Child = Ui.Icon(GlyphAi, 20, "T.Own.ai").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; });
        panel.Children.Add(glow);
        if (AiChat.NotReady() is { } why)
        {
            panel.Children.Add(Ui.Text(why, "Text.Sub", 12.5).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.MaxWidth = 340; }));
            panel.Children.Add(Kit.Btn("Set up", () => { Collapse(); App.Current.ShowMain("island"); }, Glyph.Settings, true).With(b => { b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 12, 0, 0); }));
            return panel;
        }
        panel.Children.Add(Ui.Text(Lang.T("Ask anything"), "Text.Body", 15).With(t => { t.FontWeight = FontWeights.SemiBold; t.HorizontalAlignment = HorizontalAlignment.Center; }));
        var local = Uri.TryCreate(AiChat.BaseUrl, UriKind.Absolute, out var u) && NetworkGate.IsLoopback(u);
        var note = local ? Lang.T("Answers come from the model on this PC. Nothing leaves your computer.")
            : Lang.F($"Your messages go to {u?.Host} when you press Enter, with your own key. The chat is kept only until WinOrbit closes.");
        panel.Children.Add(Ui.Text(note, "Text.Caption", 11.5).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.MaxWidth = 340; t.Margin = new Thickness(0, 4, 0, 0); }));
        return panel;
    }

    private FrameworkElement ChatBubble(AiTurn turn)
    {
        var bubble = new Border
        {
            CornerRadius = turn.FromUser ? new CornerRadius(16, 16, 4, 16) : new CornerRadius(16, 16, 16, 4),
            Padding = new Thickness(12, 7, 12, 8), Margin = turn.FromUser ? new Thickness(60, 4, 0, 4) : new Thickness(0, 4, 40, 4),
            HorizontalAlignment = turn.FromUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        };
        bubble.SetResourceReference(Border.BackgroundProperty, turn.FromUser ? "T.Accent" : "T.Input");
        var stack = new StackPanel();
        // A read-only text box, so any part of an answer can be selected and copied.
        var text = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, IsTabStop = false, Text = turn.Text, Padding = new Thickness(0) };
        text.SetResourceReference(StyleProperty, "TextBox.Bare");
        if (turn.FromUser) text.SetResourceReference(ForegroundProperty, "T.OnAccent");
        text.FontSize = 13;
        stack.Children.Add(text);
        var dots = Ui.Text("•••", "Text.Caption", 14).With(t => t.Visibility = Visibility.Collapsed);
        // The dots breathe only while they're on screen (and not with Reduce motion).
        dots.IsVisibleChanged += (_, _) =>
        {
            if (!dots.IsVisible || Motion.Still) { dots.BeginAnimation(OpacityProperty, null); return; }
            var breath = new System.Windows.Media.Animation.DoubleAnimation(1, 0.3, TimeSpan.FromSeconds(0.7 * Motion.TimeScale)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, EasingFunction = Motion.EaseInOut };
            System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(breath, 30);
            dots.BeginAnimation(OpacityProperty, breath);
        };
        stack.Children.Add(dots);
        var note = Ui.Text("", "Text.Caption", 11).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 4, 0, 0); });
        stack.Children.Add(note);
        bubble.Child = stack;
        _chatRows.Add((turn, text, note, dots));
        return bubble;
    }
}
