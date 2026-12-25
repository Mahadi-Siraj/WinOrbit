using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinOrbit.Design;

/// <summary>
/// A surface that does something when it is clicked: a list row, a swatch, a line of text. Unlike a plain Border with a mouse
/// handler it can also be reached with Tab, pressed with Enter or Space, and found by a screen reader. Buttons inside it keep their own clicks.
/// </summary>
public class Press : Border
{
    public event Action? Pressed;

    public Press()
    {
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Focusable = true;
        SetResourceReference(FocusVisualStyleProperty, "Focus");
    }

    /// <summary>It answers the press itself, not the release: for a button on the capsule, which gives way under the pointer.</summary>
    public bool OnDown { get; set; }

    private bool _down;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _down = !OnDown;
        if (!OnDown || e.Handled) return;
        e.Handled = true;
        Pressed?.Invoke();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _down = false;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (OnDown) { e.Handled = true; return; }
        var here = _down;   // letting go of something that was dragged across is no press
        _down = false;
        if (!here || e.Handled || OnButton(e.OriginalSource)) return;
        e.Handled = true;
        Pressed?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.IsRepeat || !IsKeyboardFocused || e.Key is not (Key.Enter or Key.Space)) return;
        e.Handled = true;
        Pressed?.Invoke();
    }

    private bool OnButton(object source)
    {
        for (var at = source as DependencyObject; at is not null && at != this; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Press owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(Press);
        protected override bool IsControlElementCore() => true;
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);

        public void Invoke()
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            Owner.Dispatcher.BeginInvoke(() => owner.Pressed?.Invoke());     // it may open a menu or a dialog, and the caller waits
        }
    }
}
