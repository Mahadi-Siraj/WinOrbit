using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Rainmeter;
using WinOrbit.Wallpaper;
using WinOrbit.WindowsIntegration;
using Microsoft.Win32;

namespace WinOrbit.Shell.Pages;

// =================================================================================================
public sealed class RainmeterPage : PageBase
{
    public override string Title => "Rainmeter";
    public override string Subtitle => Lang.T("Manage the Rainmeter skins you already have. Rainmeter keeps running them exactly as before — WinOrbit only sends it documented commands and never edits skin files.");

    private RainmeterService R => Hub.Rainmeter;
    private static readonly string[] Filters = ["all", "active", "fav", "recent"];
    private string _filter = "all", _search = "";
    private WrapPanel? _library;
    private TextBlock? _count;
    private FileSystemWatcher? _iniWatcher;

    protected override void Build()
    {
        R.Detect();
        if (!R.Installed) { BuildNotInstalled(); return; }
        R.Scan();

        var running = RainmeterService.IsRunning;
        var status = Ui.Grid("auto,*,auto");
        var badge = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(14), Child = Ui.Icon(Glyph.Diagnostic, 20, "T.Accent") };
        badge.SetResourceReference(Border.BackgroundProperty, "T.AccentSoft");
        status.Children.Add(badge);
        var info = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(Ui.Text(Lang.F($"Rainmeter {R.Version}"), "Text.Sub", 16));
        line.Children.Add(Kit.Chip(running ? "Running" : "Not running", running ? "T.Good" : "T.Warn").With(c => c.Margin = new Thickness(10, 0, 0, 0)));
        if (R.Portable) line.Children.Add(Kit.Chip("Portable", "T.Accent").With(c => c.Margin = new Thickness(6, 0, 0, 0)));
        info.Children.Add(line);
        info.Children.Add(Ui.Text(R.SkinsPath, "Text.Caption", 12).With(t => { t.Margin = new Thickness(0, 3, 0, 0); t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        status.Children.Add(info.At(0, 1));
        var actions = Kit.Buttons(
            running ? Kit.Btn("Refresh all", () => { R.RefreshAll(); Ui.After(900, Rebuild); }, Glyph.Refresh, tooltip: "!RefreshApp — reloads every skin and Rainmeter.ini without restarting WinOrbit")
                    : Kit.Btn("Start Rainmeter", () => { R.Start(); Ui.After(2500, () => { Rebuild(); Watch(); }); }, Glyph.Play, true),
            Kit.Btn("Import .rmskin", ImportPackage, Glyph.Import),
            Kit.Btn("Skins folder", R.OpenSkinsFolder, Glyph.Folder),
            Kit.Btn("Manage", () => R.Manage(null), Glyph.Settings, tooltip: "Open Rainmeter's own Manage window"));
        status.Children.Add(actions.At(0, 2));
        Children.Add(Kit.Card(status, new Thickness(20, 16, 20, 16)).With(c => c.Margin = new Thickness(0, 0, 0, 16)));

        if (!running) Children.Add(Kit.Notice(Glyph.Info, "Rainmeter is not running", "Skins can only be shown while Rainmeter runs. Start it here; activating a skin will also start it.", "T.Warn"));

        // ---- toolbar ----
        var bar = Ui.Grid("*,auto", "auto");
        bar.Margin = new Thickness(0, 0, 0, 12);
        var search = new TextBox { Width = 280, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Lang.T("Search skins by name, author or folder"), Text = _search };
        System.Windows.Automation.AutomationProperties.SetName(search, Lang.T("Search skins"));
        var hint = Ui.Text(Lang.T("Search skins…"), "Text.Caption", 13, null, "T.Text3").With(t => { t.Visibility = _search.Length == 0 ? Visibility.Visible : Visibility.Collapsed; t.IsHitTestVisible = false; t.Margin = new Thickness(12, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; });
        search.TextChanged += (_, _) => { _search = search.Text.Trim(); hint.Visibility = _search.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RenderLibrary(); };
        var searchHost = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        searchHost.Children.Add(search); searchHost.Children.Add(hint);
        var left = Kit.Buttons(searchHost, Kit.Segmented(new[] { "All", "Active", "Favourites", "Recent" }, Array.IndexOf(Filters, _filter), i => { _filter = Filters[i]; RenderLibrary(); }, "Filter"));
        bar.Children.Add(left);
        _count = Ui.Text("", "Text.Caption", 12).With(t => t.VerticalAlignment = VerticalAlignment.Center).At(0, 1);
        bar.Children.Add(_count);
        Children.Add(bar);

        _library = new WrapPanel { Margin = new Thickness(-6, 0, -6, 0) };
        Children.Add(_library);
        RenderLibrary();

        Children.Add(Kit.Section("How the integration works", null,
            Kit.Row("Engine", "Skins are rendered by Rainmeter itself, so every skin keeps working exactly as its author intended. WinOrbit cannot draw Rainmeter skins inside its own windows, and doesn't pretend to.", Kit.Chip("Rainmeter.exe", "T.Accent"), false),
            Kit.Row("Commands", "Activate, deactivate, refresh, move, layering and transparency use Rainmeter's documented bangs (!ActivateConfig, !Move, !ZPos …).", Kit.Chip("Documented", "T.Good")),
            Kit.Row("Your files", "Rainmeter.ini and skin files are only read. Packages are installed by Rainmeter's own Skin Installer, which backs up any skin it replaces.", Kit.Chip("Read-only", "T.Good")),
            Kit.Row("Resources", "Rainmeter runs as its own process; its CPU and memory are shown separately under About & Diagnostics.", Kit.Btn("View", () => Owner?.Navigate("about")))));
    }

    private void BuildNotInstalled()
    {
        Children.Add(Kit.Notice(Glyph.Info, "Rainmeter isn't installed", "Rainmeter is a free, open-source desktop customisation tool with thousands of community skins. When it is installed, this page becomes a full library for your skins.", "T.Accent"));
        var steps = new StackPanel();
        steps.Children.Add(Kit.Row("1. Download from the official site", "rainmeter.net is the only official source. WinOrbit never downloads or installs it for you.", Kit.Btn("Open rainmeter.net", () => ThirdParty.Open("https://www.rainmeter.net"), Glyph.Globe), false));
        steps.Children.Add(Kit.Row("2. Install it normally", "The standard installer needs no extra configuration. A portable install also works.", Kit.Chip("Free · open source", "T.Accent")));
        steps.Children.Add(Kit.Row("3. Come back here", "WinOrbit detects Rainmeter automatically.", Kit.Btn("Check again", () => { Rebuild(); Watch(); }, Glyph.Refresh, true)));
        steps.Children.Add(Kit.Row("Already installed somewhere else?", "Point WinOrbit at Rainmeter.exe (for example a portable copy).", Kit.Btn("Locate Rainmeter.exe…", Locate, Glyph.Folder)));
        Children.Add(Kit.Section("Get started", null, steps));
        var what = new StackPanel();
        what.Children.Add(Kit.Row("Visual skin library", "Search, filter, favourites, recently used and previews of every installed skin.", Kit.Chip("Ready", "T.Good"), false));
        what.Children.Add(Kit.Row("One-click control", "Activate, deactivate, refresh, position, layer and fade skins.", Kit.Chip("Ready", "T.Good")));
        what.Children.Add(Kit.Row("Safe .rmskin import", "See what a package contains — skins, layouts and any plugin DLLs — before Rainmeter's installer runs.", Kit.Chip("Ready", "T.Good")));
        Children.Add(Kit.Section("What you'll get", null, what));
    }

    private void Locate()
    {
        var dlg = new OpenFileDialog { Title = Lang.T("Locate Rainmeter.exe"), Filter = "Rainmeter|Rainmeter.exe" };
        if (dlg.ShowDialog() != true) return;
        Hub.Settings.Rainmeter.CustomExePath = dlg.FileName;
        Hub.Store.Save();
        Rebuild();
        Watch();
    }

    private void RenderLibrary()
    {
        if (_library is null) return;
        _library.Children.Clear();
        var prefs = Hub.Settings.Rainmeter;
        IEnumerable<RmSkin> skins = R.Skins;
        if (_filter == "active") skins = skins.Where(s => s.Active);
        else if (_filter == "fav") skins = skins.Where(s => prefs.Favourites.Contains(s.Config));
        else if (_filter == "recent") skins = prefs.Recent.Select(c => R.Skins.FirstOrDefault(s => s.Config == c)).OfType<RmSkin>();
        if (_search.Length > 0)
            skins = skins.Where(s => s.Config.Contains(_search, StringComparison.OrdinalIgnoreCase) || s.Name.Contains(_search, StringComparison.OrdinalIgnoreCase) || s.Author.Contains(_search, StringComparison.OrdinalIgnoreCase));
        var list = skins.ToList();
        if (_count is not null) _count.Text = Lang.F($"{list.Count} of {R.Skins.Count} skins · {R.Skins.Count(s => s.Active)} active");

        if (list.Count == 0)
        {
            var empty = R.Skins.Count == 0
                ? Kit.Notice(Glyph.Folder, "No skins found", Lang.F($"There are no skins in {R.SkinsPath}. Import a .rmskin package to add one."), "T.Accent", Kit.Btn("Import .rmskin", ImportPackage))
                : Kit.Notice(Glyph.Search, "Nothing matches", _filter == "fav" ? "Star skins to add them to your favourites." : _filter == "recent" ? "Skins you activate from WinOrbit will appear here." : "Try a different search.", "T.Accent");
            empty.Margin = new Thickness(6, 0, 6, 16);
            empty.Width = double.NaN;
            _library.Children.Add(empty);
            return;
        }

        string? lastCategory = null;
        foreach (var s in list.OrderBy(s => _filter == "recent" ? 0 : 1).ThenBy(s => _filter == "recent" ? "" : s.Category, StringComparer.OrdinalIgnoreCase))
        {
            if (_filter != "recent" && s.Category != lastCategory)
            {
                lastCategory = s.Category;
                _library.Children.Add(Ui.Text(s.Category.ToUpperInvariant(), "Text.Label").With(t => { t.Width = 2000; t.Margin = new Thickness(8, _library.Children.Count == 0 ? 0 : 14, 0, 6); }));
            }
            _library.Children.Add(SkinCard(s));
        }
        // Group headers use a fixed huge width so the wrap panel breaks a line before each one.
        _library.SizeChanged -= OnLibrarySize;
        _library.SizeChanged += OnLibrarySize;
        OnLibrarySize(null, null);
    }

    private void OnLibrarySize(object? sender, SizeChangedEventArgs? e)
    {
        if (_library is null) return;
        var width = _library.ActualWidth;
        foreach (var t in _library.Children.OfType<TextBlock>()) t.Width = Math.Max(100, width - 16);
        if (width <= 0) return;
        // Cards share the row evenly (min 260 px each) instead of leaving a gap on the right.
        const double minCard = 260, gap = 12;
        var cols = Math.Max(1, (int)Math.Floor(width / (minCard + gap)));
        var cardWidth = Math.Floor(width / cols - gap);
        foreach (var c in _library.Children.OfType<Border>().Where(b => b.Tag as string == "skin-card")) c.Width = cardWidth;
    }

    private Border SkinCard(RmSkin s)
    {
        var prefs = Hub.Settings.Rainmeter;
        var fav = prefs.Favourites.Contains(s.Config);
        var card = new Border { Tag = "skin-card", Width = 300, Margin = new Thickness(6), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(s.Active ? 1.5 : 1), Padding = new Thickness(0) };
        card.SetResourceReference(Border.BackgroundProperty, "T.CardGlass");
        card.SetResourceReference(Border.BorderBrushProperty, s.Active ? "T.Accent" : "T.Rim");
        var sp = new StackPanel();

        // preview
        var prev = new Grid { Height = 110 };
        prev.SetResourceReference(Panel.BackgroundProperty, "T.Input");
        var hasPreview = false;
        if (s.Preview is not null)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.DecodePixelWidth = 480; bmp.UriSource = new Uri(s.Preview); bmp.EndInit(); bmp.Freeze();
                prev.Children.Add(new Image { Source = bmp, Stretch = Stretch.UniformToFill });
                hasPreview = true;
            }
            catch { /* a broken picture: drawn as one without */ }
        }
        if (!hasPreview)
        {
            var ph = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            ph.Children.Add(Ui.Icon(Glyph.Diagnostic, 24, "T.Text3"));
            ph.Children.Add(Ui.Text(s.Variants.Count == 1 ? s.Variants[0] : Lang.F($"{s.Variants.Count} variants"), "Text.Caption", 11, null, "T.Text3").With(t => { t.Margin = new Thickness(0, 6, 0, 0); t.HorizontalAlignment = HorizontalAlignment.Center; }));
            prev.Children.Add(ph);
        }
        prev.Clip = new RectangleGeometry(new Rect(0, 0, 300, 110), 15, 15);
        prev.SizeChanged += (_, e) => prev.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, 110), 15, 15);
        var star = Ui.IconButton(fav ? Glyph.StarFill : Glyph.Star, fav ? "Remove from favourites" : "Add to favourites", () =>
        {
            if (!prefs.Favourites.Remove(s.Config)) prefs.Favourites.Add(s.Config);
            Hub.Store.Save();
            RenderLibrary();
        }, 30).With(b => { b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(0, 8, 8, 0); if (fav) b.SetResourceReference(Control.ForegroundProperty, "T.Accent"); });
        prev.Children.Add(star);
        sp.Children.Add(prev);

        // text
        var body = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
        var head = Ui.Grid("*,auto");
        var titles = new StackPanel();
        titles.Children.Add(Ui.Text(s.DisplayName, "Text.Body", 14, FontWeights.SemiBold).With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        titles.Children.Add(Ui.Text(string.Join(" · ", new[] { s.Author.Length > 0 ? Lang.F($"by {s.Author}") : "", s.Version.Length > 0 ? "v" + s.Version : "", s.Config }.Where(x => x.Length > 0)), "Text.Caption", 11)
            .With(t => { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; }));
        head.Children.Add(titles);
        head.Children.Add(Kit.Switch(s.Active, v => Toggle(s, v), (s.Active ? Lang.T("Deactivate ") : Lang.T("Activate ")) + s.DisplayName).At(0, 1).With(x => x.Margin = new Thickness(10, 0, 0, 0)));
        body.Children.Add(head);
        if (s.Information.Length > 0)
            body.Children.Add(Ui.Text(s.Information, "Text.Caption", 11.5).With(t => { t.Margin = new Thickness(0, 8, 0, 0); t.MaxHeight = 32; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
        var chips = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (s.Active) chips.Children.Add(Kit.Chip(s.Variants.Count > 1 ? s.ActiveVariant : "Active", "T.Good").With(c => c.Margin = new Thickness(0, 0, 6, 4)));
        if (s.UsesPlugins) chips.Children.Add(Kit.Chip("Third-party plugin", "T.Warn", Glyph.Warning).With(c => { c.Margin = new Thickness(0, 0, 6, 4); c.ToolTip = Lang.F($"Loads {string.Join(", ", s.ThirdPartyPlugins)}, which did not come with Rainmeter. Plugins are native code that run inside Rainmeter — only use skins from authors you trust."); }));
        if (s.RunsCommands) chips.Children.Add(Kit.Chip("Runs programs", "T.Warn", Glyph.Warning).With(c => { c.Margin = new Thickness(0, 0, 6, 4); c.ToolTip = Lang.F($"This skin can launch: {string.Join(", ", s.Launches.Take(4))}{(s.Launches.Count > 4 ? Lang.F($" and {s.Launches.Count - 4} more") : "")}"); }));
        if (s.LoadError is not null) chips.Children.Add(Kit.Chip("Read error", "T.Danger", Glyph.Error).With(c => { c.Margin = new Thickness(0, 0, 6, 4); c.ToolTip = s.LoadError; }));
        if (chips.Children.Count > 0) body.Children.Add(chips);

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-8, 4, 0, -6) };
        tools.Children.Add(Ui.IconButton(Glyph.Refresh, "Refresh skin", () => R.Refresh(s), 30).With(b => b.IsEnabled = s.Active));
        tools.Children.Add(Ui.IconButton(Glyph.Monitor, "Position and layering", () => PositionDialog(s), 30).With(b => b.IsEnabled = s.Active));
        tools.Children.Add(Ui.IconButton(Glyph.Folder, "Open skin folder", () => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{s.Folder}\"") { UseShellExecute = true }), 30));
        tools.Children.Add(Ui.IconButton(Glyph.Settings, "Open in Rainmeter Manage", () => R.Manage(s), 30));
        if (s.Variants.Count > 1)
        {
            var variants = Ui.IconButton(Glyph.List, "Choose variant", () => { }, 30);
            variants.Click += (_, _) =>
            {
                var menu = new ContextMenu();
                foreach (var v in s.Variants)
                {
                    var mi = new MenuItem { Header = v, IsChecked = s.Active && v == s.ActiveVariant };
                    mi.Click += (_, _) => Toggle(s, true, v);
                    menu.Items.Add(mi);
                }
                menu.PlacementTarget = variants; menu.IsOpen = true;
            };
            tools.Children.Add(variants);
        }
        body.Children.Add(tools);
        sp.Children.Add(body);
        card.Child = sp;
        return card;
    }

    private void Remember(RmSkin s)
    {
        var recent = Hub.Settings.Rainmeter.Recent;
        recent.Remove(s.Config);
        recent.Insert(0, s.Config);
        if (recent.Count > 12) recent.RemoveRange(12, recent.Count - 12);
        Hub.Store.Save();
    }

    /// <summary>A skin that brings its own code or starts programs asks first, unless it runs already or you have used or starred it before.</summary>
    /// <param name="file">What the variant about to load contains; the skin's own details are about another variant.</param>
    internal static bool AsksFirst(RmSkin skin, RmSkin file, RainmeterPrefs prefs) =>
        !skin.Active && (file.UsesPlugins || file.RunsCommands) && !prefs.Favourites.Contains(skin.Config) && !prefs.Recent.Contains(skin.Config);

    private void Toggle(RmSkin s, bool on, string? variant = null)
    {
        var file = on && variant is not null ? RainmeterService.ReadVariant(s, variant) : s;
        if (on && AsksFirst(s, file, Hub.Settings.Rainmeter))
        {
            var plugins = Lang.F($"loads third-party plugin code ({string.Join(", ", file.ThirdPartyPlugins)})");
            var launches = (file.Launches.Count > 3 ? Lang.F($"can launch {string.Join(", ", file.Launches.Take(3))} and more") : Lang.F($"can launch {string.Join(", ", file.Launches.Take(3))}"));
            var what = file.UsesPlugins && file.RunsCommands ? Lang.F($"{plugins} and {launches}") : file.UsesPlugins ? plugins : launches;
            if (!Dialogs.Confirm("Activate this skin?", Lang.F($"“{s.DisplayName}” {what}. That is common for advanced skins, but only activate skins from sources you trust."), "Activate"))
            { Ui.After(10, RenderLibrary); return; }
        }
        if (on) Remember(s);
        // Its process is there at once, but it only takes commands when it has loaded: a cold start gets the same time as the Start button.
        var cold = !RainmeterService.IsRunning;
        if (cold) { R.Start(); Ui.After(2500, Send); } else Send();

        void Send()
        {
            if (on) R.Activate(s, variant); else R.Deactivate(s);
            Ui.After(1200, () =>
            {
                R.Scan();
                var now = R.Skins.FirstOrDefault(x => x.Config == s.Config);
                if (on && now is { Active: false } && RainmeterService.IsRunning)
                    Dialogs.Message("The skin did not load", Lang.F($"Rainmeter did not activate “{s.DisplayName}”. The skin may have an error or need a plugin that isn't installed. Open it in Rainmeter's Manage window or check Rainmeter's log (Manage › About › Log) for details."));
                if (cold) { Rebuild(); Watch(); } else RenderLibrary();   // the page still says that Rainmeter is not running
            });
        }
    }

    private void PositionDialog(RmSkin s)
    {
        // Start from where the skin really is; Rainmeter.ini may hold formulas rather than numbers.
        var live = R.LiveBounds(s);
        var curX = live?.Left ?? s.X;
        var curY = live?.Top ?? s.Y;
        var current = curX is not null && curY is not null ? $"{curX},{curY}" : "";
        var x = Dialogs.Prompt("Move skin", Lang.F($"Position for “{s.DisplayName}” as X,Y in pixels from the top-left of the main screen. Leave it unchanged to keep the skin where it is."), current, "Next");
        if (x is null) return;
        var parts = x.Split(',', ' ', ';').Where(p => p.Length > 0).ToArray();
        if (x.Trim() != current && parts.Length == 2 && int.TryParse(parts[0], out var px) && int.TryParse(parts[1], out var py)) R.Move(s, px, py);
        var layer = Dialogs.Choose("Layering", "Where should the skin sit?", new[] { Lang.T("On desktop"), "Bottom", "Normal", Lang.T("On top"), Lang.T("Always on top") }, s.AlwaysOnTop + 2);
        if (layer >= 0) R.ZPos(s, layer - 2);
        var alpha = Dialogs.Choose("Transparency", "Skin opacity. Rainmeter applies this until the skin is refreshed or Rainmeter restarts; to keep it permanently, set Transparency in Rainmeter's Manage window.",new[] { "100%", "85%", "70%", "55%", "40%" }, (int)Math.Round((255 - s.Alpha) / 255.0 / 0.15));
        if (alpha >= 0) R.SetAlpha(s, (int)Math.Round(255 * (1 - alpha * 0.15)));
        Ui.After(900, () => { R.Scan(); RenderLibrary(); });
    }

    private void ImportPackage()
    {
        var dlg = new OpenFileDialog { Title = Lang.T("Import a Rainmeter skin package"), Filter = Lang.T("Rainmeter skin package") + "|*.rmskin" };
        if (dlg.ShowDialog() != true) return;
        var pkg = RainmeterService.Inspect(dlg.FileName);
        if (!pkg.Valid) { Dialogs.Message("Can't import this file", pkg.Error ?? "Unknown problem."); return; }
        var detail = Lang.F($"Package: {(pkg.Name.Length > 0 ? pkg.Name : Path.GetFileName(pkg.Path))} {pkg.Version}\nAuthor: {(pkg.Author.Length > 0 ? pkg.Author : Lang.T("not stated"))}\nSkins: {(pkg.Skins.Count > 0 ? string.Join(", ", pkg.Skins) : Lang.T("none"))}\n{(pkg.Layouts.Count > 0 ? Lang.F($"Layouts: {string.Join(", ", pkg.Layouts)}\n") : "")}{(pkg.Plugins.Count > 0 ? Lang.F($"Plugins (native DLLs): {string.Join(", ", pkg.Plugins)}\n") : "")}{(pkg.MinimumRainmeter.Length > 0 ? Lang.F($"Needs Rainmeter {pkg.MinimumRainmeter} or newer\n") : "")}{(pkg.HasFooter ? "" : Lang.T("\nNote: the package has no Rainmeter packager signature footer; Rainmeter's installer may refuse it."))}");
        var warning = pkg.Plugins.Count > 0
            ? Lang.T("This package includes plugins — compiled code that runs inside Rainmeter with your permissions. Install it only if you trust where it came from.")
            : Lang.T("Rainmeter's own Skin Installer will open next. It shows the same details and backs up any skin it replaces.");
        if (!Dialogs.Confirm("Install this package?", warning, pkg.Plugins.Count > 0 ? "I trust it — continue" : "Continue", "Cancel", detail)) return;
        if (!R.Install(pkg.Path)) Dialogs.Message("Skin Installer not found", "SkinInstaller.exe was not found beside Rainmeter.exe. Double-click the .rmskin file in Explorer instead.");
        else Ui.After(6000, () => { R.Scan(); RenderLibrary(); });
    }

    private bool _open;

    protected override void OnEnter()
    {
        _open = true;
        Watch();
    }

    /// <summary>
    /// Reflect changes made in Rainmeter itself (its own Manage window, tray menu) while this page is open. Asked again
    /// when Rainmeter may only now have been found; a page that has been left starts nothing.
    /// </summary>
    private void Watch()
    {
        if (!_open || _iniWatcher is not null || !R.Installed || !File.Exists(R.SettingsPath)) return;
        try
        {
            _iniWatcher = new FileSystemWatcher(Path.GetDirectoryName(R.SettingsPath)!, "Rainmeter.ini") { NotifyFilter = NotifyFilters.LastWrite, EnableRaisingEvents = true };
            var debounce = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            debounce.Tick += (_, _) => { debounce.Stop(); R.Scan(); RenderLibrary(); };
            _iniWatcher.Changed += (_, _) => Dispatcher.BeginInvoke(() => { debounce.Stop(); debounce.Start(); });
        }
        catch (Exception ex) { Log.Warn("Watching Rainmeter.ini: " + ex.Message); }
    }

    protected override void OnLeave() { _open = false; _iniWatcher?.Dispose(); _iniWatcher = null; }
}

// =================================================================================================
public sealed class TweaksPage : PageBase
{
    public override string Title => Lang.T("Windows Tweaks");
    public override string Subtitle => Lang.T("Bring Windows itself closer to your WinOrbit look — using only per-user settings Windows supports. Every change is backed up and can be reverted.");

    protected override void Build()
    {
        Children.Add(Kit.Notice(Glyph.Shield, "What is and isn't possible",
            "Windows has no supported way to reskin every part of the system. WinOrbit changes only documented, per-user appearance settings: no administrator rights, no patched system files, no code injected into Explorer.", "T.Accent"));
        var writable = AppPackage.CanChangeWindowsSettings;
        if (!writable)
            Children.Add(Kit.Notice(Glyph.Info, "Change these in Windows Settings", Lang.F($"{AppPackage.WindowsSettingsNote} Animation effects and taskbar auto-hide still work here."), "T.Warn"));
        else if (AppPackage.Packaged)
            Children.Add(Kit.Notice(Glyph.Info, "Before you uninstall", "Uninstalling the Microsoft Store version doesn't put these settings back by itself. Use “Revert all” below first if you want Windows the way it was.", "T.Accent"));

        // ---- one-click coordination ----
        var accent = Hub.Theme.Accent;
        var sw = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(accent), Margin = new Thickness(0, 0, 10, 0) };
        if (writable) Children.Add(Kit.Open(Kit.Fold(Glyph.Color, "Match Windows to WinOrbit", "Accent colour and wallpaper.", null, Kit.FoldState.None,
            Kit.Row("Apply the WinOrbit look", (Hub.Theme.IsDark ? Lang.T("Sets Windows to dark mode, turns on transparency, and uses your WinOrbit accent for Windows. You'll be asked to confirm.") : Lang.T("Sets Windows to light mode, turns on transparency, and uses your WinOrbit accent for Windows. You'll be asked to confirm.")),
                Kit.Btn("Apply", ApplyLook, Glyph.Personalize, true), false),
            Kit.Row("Use WinOrbit accent for Windows", "Title bars, Start, taskbar highlights and Settings use this colour.",
                Kit.Buttons(sw, Kit.Btn("Set accent", () =>
                {
                    try
                    {
                        // Reading the current accent can fail too, so it belongs inside the try.
                        if (!Dialogs.Confirm("Change the Windows accent colour?", Lang.F($"Windows will use {ColorMath.Hex(accent)} as its accent. Your current accent ({ColorMath.Hex(Tweaks.CurrentSystemAccent())}) is backed up."), "Change")) return;
                        Tweaks.SetSystemAccent(ColorMath.ForMode(accent, false));
                    }
                    catch (Exception ex) { Dialogs.Message("Couldn’t change accent", ex.Message); }
                    Rebuild();
                }))))));

        foreach (var tier in new[] { TweakTier.Supported, TweakTier.Tweak })
        {
            var rows = new List<UIElement>();
            foreach (var t in Tweaks.All.Where(t => t.Tier == tier))
            {
                int current = 0;
                var known = true;
                try { current = t.Read(); } catch (Exception ex) { known = false; Log.WarnOnce("Reading " + t.Name, ex); }
                UIElement control = t.Options.Length == 2 && t.Options[0] == "Off"
                    ? Kit.Switch(current == 1, v => Change(t, v ? 1 : 0), t.Name)
                    : Kit.Segmented(t.Options, Math.Clamp(current, 0, t.Options.Length - 1), i => Change(t, i), t.Name);
                if (!known || !writable && Tweaks.WritesRegistry(t)) control.IsEnabled = false;   // what can't be read must not look like "off"
                rows.Add(Kit.Row(t.Name, Lang.T(t.Description) + (t.SideEffects.Length > 0 ? Lang.F($"  Effect: {Lang.T(t.SideEffects)}") : ""), control, rows.Count > 0));
            }
            Children.Add(Kit.Fold(tier == TweakTier.Supported ? Glyph.Settings : Glyph.List, tier == TweakTier.Supported ? "Supported settings" : "Taskbar tweaks",
                tier == TweakTier.Supported ? "The same switches as the Settings app." : "Taskbar and Explorer options with no switch of their own.",
                tier == TweakTier.Supported ? "The same switches as the Settings app, gathered in one place." : "Per-user Explorer options that Windows reads on the fly. Safe and reversible, but not exposed by every Windows version.", Kit.FoldState.None, rows.ToArray()));
        }

        Tweaks.Backup? backup = null;
        try { backup = Tweaks.LoadBackup(); }
        catch (Exception ex) { Children.Add(Kit.Notice(Glyph.Warning, "Windows backup unavailable", ex.Message, "T.Warn")); }
        var changed = backup?.Count ?? 0;
        Children.Add(Kit.Open(Kit.Fold(Glyph.Undo, "Backup & revert", "Put Windows back as it was.", null, Kit.FoldState.None,
            Kit.Row("Revert all Windows changes", backup is null ? "Check the backup file below." : changed == 0 ? "No Windows changes are waiting to be restored." : Lang.F($"Restores {changed} setting(s) to how they were on {backup.Taken:d MMM yyyy, HH:mm}."),
                Kit.Btn("Revert all", () =>
                {
                    if (!Dialogs.Confirm("Revert Windows settings?", "Every Windows setting WinOrbit changed (including accent colour and wallpaper) goes back to its original value.", "Revert")) return;
                    try
                    {
                        var result = Tweaks.RevertAll();
                        Dialogs.Message(result.Title, result.Message);
                    }
                    catch (Exception ex) { Dialogs.Message("Couldn’t finish restoring settings", ex.Message); }
                    Rebuild();
                }, Glyph.Undo).With(b => b.IsEnabled = changed > 0), false),
            Kit.Row("Backup file", Tweaks.BackupFile, Kit.Btn("Show", () => { if (File.Exists(Tweaks.BackupFile)) Process.Start("explorer.exe", $"/select,\"{Tweaks.BackupFile}\""); })))));

        var shortcuts = new WrapPanel();
        foreach (var (label, uri) in new[] { ("Colours", "ms-settings:colors"), ("Background", "ms-settings:personalization-background"), ("Themes", "ms-settings:themes"), ("Taskbar", "ms-settings:taskbar"),
                     ("Start menu", "ms-settings:personalization-start"), ("Display", "ms-settings:display"), (Lang.T("Night light"), "ms-settings:nightlight"), (Lang.T("Visual effects"), "ms-settings:easeofaccess-visualeffects") })
            shortcuts.Children.Add(Kit.Btn(label, () => Island.IslandWindow.OpenUri(uri), Glyph.Launch).With(b => b.Margin = new Thickness(0, 0, 8, 8)));
        Children.Add(Kit.Fold(Glyph.Launch, "Windows Settings shortcuts", "Straight to Windows' own pages.", null, Kit.FoldState.None, shortcuts));

        var third = new List<UIElement>();
        foreach (var tool in ThirdParty.Tools)
            third.Add(Kit.Row(tool.Name, tool.What + " " + tool.Note, Kit.Btn("Website", () => ThirdParty.Open(tool.Url), Glyph.Globe), third.Count > 0));
        Children.Add(Kit.Fold(Glyph.Link, "Optional third-party tools", "For what no Windows setting can reach.", "For surfaces no supported setting can reach — taskbar blur, Mica for every app, Explorer styling. WinOrbit never installs these; links open in your browser.", Kit.FoldState.None, third.ToArray()));

        Children.Add(Kit.Fold(Glyph.Shield, "Deliberately not included", "What WinOrbit will not do to your PC.", null, Kit.FoldState.None,
            Kit.Row("Explorer / DWM code injection", "Hooking or injecting DLLs into Explorer, DWM or other processes can crash the shell, break with updates and is flagged by security software.", Kit.Chip("Excluded", "T.Danger"), false),
            Kit.Row("Patching system files", "Replacing uxtheme, msstyles signatures or system binaries weakens Windows security and is undone by updates.", Kit.Chip("Excluded", "T.Danger")),
            Kit.Row("Disabling protections", "Nothing in WinOrbit turns off Defender, UAC, SmartScreen or driver signing.", Kit.Chip("Excluded", "T.Danger"))));
    }

    private void Change(Tweak t, int value)
    {
        if (t.Disruptive && !Dialogs.Confirm(Lang.F($"Change “{Lang.T(t.Name)}”?"), Lang.T(t.Description) + "\n\n" + Lang.T(t.SideEffects), "Change")) { Rebuild(); return; }
        try { Tweaks.Apply(t, value); }
        catch (Exception ex) { Dialogs.Message("Couldn't change setting", ex.Message); }
        Rebuild();
    }

    private void ApplyLook()
    {
        var dark = Hub.Theme.IsDark;
        var accent = ColorMath.ForMode(Hub.Theme.Accent, false);
        if (!Dialogs.Confirm("Apply the WinOrbit look to Windows?", "These Windows settings will change. Every original value is backed up and “Revert all” restores them.", "Apply",
                detail: (dark ? Lang.F($"• App mode → Dark\n• Windows mode → Dark\n• Transparency effects → On\n• Accent colour → {ColorMath.Hex(accent)}\n• Accent on title bars → On") : Lang.F($"• App mode → Light\n• Windows mode → Light\n• Transparency effects → On\n• Accent colour → {ColorMath.Hex(accent)}\n• Accent on title bars → On")))) return;
        try { Tweaks.ApplyLook(dark, accent); }
        catch (Exception ex) { Dialogs.Message("Couldn’t finish applying the look", Lang.F($"{ex.Message}\nCheck Backup & revert for any changes already made.")); }
        Rebuild();
    }
}
