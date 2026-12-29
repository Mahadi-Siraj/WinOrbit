using System.Windows.Controls;
using System.Windows.Input;
using WinOrbit.Design;

namespace WinOrbit.Shell.Pages;

/// <summary>Base for every page in the main window. Enter/Leave bracket any live work so hidden pages cost nothing.</summary>
public abstract class PageBase : StackPanel
{
    public abstract string Title { get; }
    public virtual string Subtitle => "";
    public MainWindow? Owner { get; set; }
    /// <summary>Stays in view above the page while it scrolls (a live preview). Empty on most pages.</summary>
    internal ContentControl Pinned { get; } = new() { Focusable = false };
    private readonly List<Action> _unsubscribe = new();
    private bool _built, _entered;

    protected PageBase() { }

    // The search index needs labels, never timers, preview subscriptions or filesystem watchers.
    internal void EnsureBuilt()
    {
        if (_built) return;
        BuildAll();
        _built = true;
    }

    public void Enter()
    {
        if (_entered) return;
        EnsureBuilt();
        _entered = true;
        try { OnEnter(); }
        catch { Leave(); throw; }
    }

    private void BuildAll()
    {
        Build();
        // Simple settings: say what's hidden on this page and offer to show it, instead of leaving people to wonder.
        var hidden = Kit.HiddenAdvanced(this);
        if (hidden > 0 && Hub.Ready && !Hub.Settings.General.Advanced)
            Children.Add(Kit.Notice(Glyph.Settings, "Simple settings", (hidden == 1 ? Lang.F($"{hidden} more advanced setting is hidden on this page. Search still finds every setting.") : Lang.F($"{hidden} more advanced settings are hidden on this page. Search still finds every setting.")), "T.Accent",
                Kit.Btn("Show advanced settings", () => Kit.SetAdvanced(true, Owner))));
    }

    public void Leave()
    {
        if (!_entered) return;
        _entered = false;
        // One failed subscription must not leave the rest of the page running in the background.
        foreach (var release in _unsubscribe)
            try { release(); }
            catch (Exception ex) { Core.Log.WarnOnce($"Releasing {GetType().Name} subscription", ex); }
        _unsubscribe.Clear();
        try { OnLeave(); }
        catch (Exception ex) { Core.Log.WarnOnce($"Leaving {GetType().Name}", ex); }
    }

    protected abstract void Build();
    protected virtual void OnEnter() { }
    protected virtual void OnLeave() { }
    public virtual void OnKey(KeyEventArgs e) { }

    /// <summary>Keep a subscription only while the page is visible.</summary>
    protected void Live(IDisposable d) => _unsubscribe.Add(d.Dispose);
    protected void Live(Action subscribe, Action unsubscribe) { subscribe(); _unsubscribe.Add(unsubscribe); }

    protected void Rebuild() => Kit.KeepFocus(this, () => { Children.Clear(); BuildAll(); });
}
