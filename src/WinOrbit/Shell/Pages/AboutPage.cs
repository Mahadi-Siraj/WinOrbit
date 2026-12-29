using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Shell.Pages;

public sealed class AboutPage : PageBase
{
    public override string Title => Lang.T("About & Diagnostics");
    public override string Subtitle => Lang.T("What WinOrbit is doing, what it stores and what it costs — measured live.");
    private TextBlock? _ram, _cpu, _threads, _rm, _uptime;
    private System.Windows.Threading.DispatcherTimer? _timer;
    /// <summary>Low memory mode is in effect now (the setting itself applies from the next start).</summary>
    private static bool Layered => Hub.Settings.General.LayeredWindowOn == App.DrawnOn;
    private static bool LowMemoryRunning => RenderOptions.ProcessRenderMode == System.Windows.Interop.RenderMode.SoftwareOnly;
    private TimeSpan _lastCpu;
    private DateTime _lastAt;

    protected override void Build()
    {
        var v = typeof(App).Assembly.GetName().Version;
        var head = Ui.Grid("auto,*", "auto");
        head.Children.Add(new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/winorbit.ico")), Width = 64, Height = 64 });
        var t = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        t.Children.Add(Ui.Text("WinOrbit", "Text.Title", 24));
        t.Children.Add(Ui.Text(Lang.F($"Version {v?.ToString(3)} · .NET {Environment.Version} · Windows build {Environment.OSVersion.Version.Build}{(Paths.Portable ? Lang.T(" · portable") : "")}"), "Text.Caption", 12.5));
        t.Children.Add(Ui.Text(Lang.T("A Liquid Glass desktop for Windows. Local-first, no telemetry. Not code-signed, so Windows SmartScreen may warn on first install."), "Text.Caption", 12.5).With(x => x.Margin = new Thickness(0, 4, 0, 0)));
        if (AppInfo.Author.Length > 0 || AppInfo.InstagramUrl is not null || AppInfo.GitHubUrl is not null)
        {
            var made = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            if (AppInfo.Author.Length > 0) made.Children.Add(Ui.Text(Lang.F($"Made by {AppInfo.Author}"), "Text.Body", 13, FontWeights.SemiBold).With(x => { x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(0, 0, 12, 0); }));
            if (AppInfo.InstagramUrl is { } ig) made.Children.Add(Kit.Btn(Lang.F($"Instagram  @{AppInfo.Instagram.TrimStart('@')}"), () => Island.IslandWindow.OpenUri(ig), null, false, ig).With(b => b.Margin = new Thickness(0, 0, 8, 0)));
            if (AppInfo.GitHubUrl is { } gh) made.Children.Add(Kit.Btn(Lang.F($"GitHub  {AppInfo.GitHubName}"), () => Island.IslandWindow.OpenUri(gh), null, false, gh));
            t.Children.Add(made);
        }
        head.Children.Add(t.At(0, 1));
        Children.Add(Kit.Card(head, new Thickness(22, 18, 22, 18)).With(c => c.Margin = new Thickness(0, 0, 0, 16)));

        // No GitHub account needed: email and Instagram come first, GitHub is there for people who use it.
        var ways = new List<UIElement> { Kit.Btn("Email", EmailFeedback, Glyph.Mail, true, AppInfo.Email) };
        if (AppInfo.InstagramMessageUrl is { } dm) ways.Add(Kit.Btn(Lang.F($"Instagram  @{AppInfo.Instagram.TrimStart('@')}"), () => Island.IslandWindow.OpenUri(dm), null, false, "Send a direct message on Instagram"));
        ways.Add(Kit.Btn("GitHub", () => Island.IslandWindow.OpenUri(AppInfo.IssuesUrl), null, false, "Open an issue on GitHub (needs a GitHub account)"));
        Children.Add(Kit.Section("Report a bug or share an idea", "No GitHub account needed. Email starts a message with your setup summary already in it (versions, displays and settings; nothing personal), so you only have to say what happened. You can read and change it before sending.",
            Kit.Row("Get in touch", Lang.F($"{AppInfo.Email} · Instagram @{AppInfo.Instagram.TrimStart('@')} · or GitHub if you use it."), Kit.Buttons(ways.ToArray()), false)));

        _ram =Ui.Text("—", "Text.Body", 14, FontWeights.SemiBold); _cpu = Ui.Text("—", "Text.Body", 14, FontWeights.SemiBold);
        _threads = Ui.Text("—", "Text.Body", 14, FontWeights.SemiBold); _rm = Ui.Text("—", "Text.Body", 14, FontWeights.SemiBold);
        _uptime = Ui.Text("—", "Text.Body", 14, FontWeights.SemiBold);
        Children.Add(Kit.Open(Kit.Fold(Glyph.Chip, "Resource use (live)", "Memory and processor use right now.", "Measured from Windows' own process counters every 2 seconds while this page is open.", Kit.FoldState.None,
            Kit.Row("WinOrbit memory", "Private bytes (memory committed by this process) and working set (physical RAM in use right now). Closing this window frees most of the UI.", _ram, false),
            Kit.Row("WinOrbit CPU", "Average over the last interval, as a share of all cores.", _cpu),
            Kit.Row("Windows", "Island, widgets and this window.", _threads),
            Kit.Row("Rainmeter (separate process)", "Rainmeter's own usage; it is not part of WinOrbit.", _rm),
            Kit.Row("Start-up", "Time from launch until the island and widgets were on screen.", Ui.Text($"{App.StartupTime.TotalMilliseconds:0} ms", "Text.Body", 14, FontWeights.SemiBold)),
            Kit.Row("Running for", null, _uptime),
            Kit.Row("Rendering", LowMemoryRunning ? "Low memory mode: every WinOrbit window is drawn on the CPU (Settings › General)."
                    : Hub.Settings.General.ForceSoftwareRendering ? "Software rendering is forced in Settings."
                    : Layered ? "Drawn on the graphics card. The graphics driver did not show this window when it was drawn straight to the screen, so it is drawn as a layer." : "Drawn on the graphics card (DirectX).",
                Kit.Chip(LowMemoryRunning ? "Low memory" : Hub.Settings.General.ForceSoftwareRendering ? "Software" : "Hardware", "T.Good")),
            Kit.Row("Sensors", Lang.F($"GPU: {(Hub.Monitor.GpuAvailable ? Hub.Monitor.GpuSource : Lang.T("not available until a monitor is shown"))}{(Hub.Monitor.GpuTempAvailable ? Lang.T(" (with temperature)") : "")}. CPU temperature is not shown: Windows has no reliable, admin-free source for it."), Kit.Btn("Trim memory", App.TrimMemory)))));

        var stores = new[]
        {
            ("settings.json", Lang.T("Theme choice, island, widget layout, preferences, automation rules.")),
            ("data.json", Lang.T("Your notes, tasks, calendar and reminders, focus and tracked time, water and other trackers, pinned clipboard text, the shelf's list and what you open from the launcher.")),
            (Lang.T("themes\\, profiles\\, sets\\"), Lang.T("Themes, profiles and desktop sets you created or imported.")),
            ("lyrics\\, shelf\\, wallpapers\\", Lang.T("Lyrics you added, pictures and copies kept on the shelf, wallpapers made from a theme.")),
            ("*.bak", Lang.T("The save before the last one of settings.json and data.json, in case a save is ever damaged.")),
            ("backups\\", Lang.T("Original Windows settings before WinOrbit changed them, and a copy of your data from before each restore.")),
            ("logs\\winorbit.log", Lang.T("Local diagnostic log (max ~1 MB). Never uploaded.")),
        };
        var storeRows = stores.Select((s, i) => (UIElement)Kit.Row(s.Item1, s.Item2, new Border(), i > 0)).ToArray();
        Children.Add(Kit.Fold(Glyph.Folder, "What WinOrbit stores", "Every file it keeps, all on this PC.", Lang.F($"All in {Paths.Root}. Kept elsewhere: AI keys in Windows Credential Manager, the per-user Windows settings you change, and the Send to and Start with Windows entries if you turn them on."), Kit.FoldState.None, storeRows));

        var ledger = Hub.Net.Ledger;
        var net = new StackPanel();
        net.Children.Add(Kit.Row("Network access", Hub.Settings.Privacy.NetworkAllowed ? "Allowed for the optional features you enabled." : "Off — only local AI connections are possible.",
            Kit.Chip(Hub.Settings.Privacy.NetworkAllowed ? "On" : "Off", Hub.Settings.Privacy.NetworkAllowed ? "T.Warn" : "T.Good"), false));
        net.Children.Add(Kit.Row("Requests this session", ledger.Count == 0 ? "None." : "Each request WinOrbit made, newest first.", Ui.Text(ledger.Count.ToString(), "Text.Body", 14, FontWeights.SemiBold)));
        foreach (var e in ledger.Reverse().Take(12))
            net.Children.Add(Kit.Row($"{e.When:HH:mm:ss}  {e.Host}", e.Purpose, Kit.Chip(e.Result, e.Result == "OK" ? "T.Good" : "T.Warn")));
        net.Children.Add(Kit.Row("Where online data comes from", "Weather data by Open-Meteo.com (CC BY 4.0). Synced lyrics by LRCLIB.",
            Kit.Btn("Open-Meteo.com", () => Island.IslandWindow.OpenUri("https://open-meteo.com/"), Glyph.Globe)));
        Children.Add(Kit.Fold(Glyph.Globe, "Network ledger", "Every time it went online, and why.", "There is no telemetry, analytics or crash reporting in WinOrbit. Opening a link sends you to your own browser.", Kit.FoldState.None, net));

        var log = new TextBox { Text = Log.Tail(), IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11.5, Height = 220, TextWrapping = TextWrapping.NoWrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top };
        System.Windows.Automation.AutomationProperties.SetName(log, Lang.T("Diagnostics log"));
        Children.Add(Kit.Fold(Glyph.Diagnostic, "Diagnostics log", "For a bug report.", null, Kit.FoldState.None, log,
            Kit.Buttons(Kit.Btn("Refresh", () => log.Text = Log.Tail(), Glyph.Refresh), Kit.Btn("Open log folder", () => Process.Start("explorer.exe", $"\"{Paths.Logs}\""), Glyph.Folder),
                Kit.CopyButton(Lang.T("Copy for a bug report"), Summary, Lang.T("Copied — paste it into your bug report"))).With(b => b.Margin = new Thickness(0, 12, 0, 8))));
        Children.Add(Ui.Text(Lang.T("“Copy for a bug report” copies versions, displays and how the island is set up — no names of networks, devices, files or places, and no log lines. Read it before you post it anywhere."), "Text.Caption", 12, brush: "T.Text3").With(x => { x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(4, -4, 4, 12); }));
    }

    /// <summary>A new email in the user's own mail app, with the setup summary in it. Without a mail app, the address is copied.</summary>
    private static void EmailFeedback()
    {
        var version = Updates.Norm(Updates.Current).ToString(3);
        var body = $"What happened, or your idea:\n\n\n\nSteps to make it happen again (for a bug):\n\n\n\n-- Setup summary (no personal details; delete anything you'd rather not share) --\n{Summary()}";
        try { Process.Start(new ProcessStartInfo(AppInfo.MailTo(AppInfo.Email, $"WinOrbit {version}: bug or idea", body)) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            Log.Info("No mail app for mailto: " + ex.Message);
            var copied = true;
            try { Clipboard.SetText(AppInfo.Email); } catch (Exception busy) { copied = false; Log.Warn("Copying the address: " + busy.Message); }
            Dialogs.Message("No email app set up", copied
                    ? Lang.F($"Windows has no email app for this. The address {AppInfo.Email} is copied: paste it into Gmail, Outlook or any email in your browser.")
                    : Lang.F($"Windows has no email app for this. Write to {AppInfo.Email} from Gmail, Outlook or any email in your browser."),
                "“Copy for a bug report” on this page copies your setup summary to paste in too.");
        }
    }

    /// <summary>
    /// What helps someone fix a bug, and nothing personal: versions, displays, rendering and the island's
    /// configuration. No names of networks, devices, files, apps or places, and no log lines.
    /// </summary>
    internal static string Summary()
    {
        var m = Monitors.All();
        var i = Hub.Settings.Island;
        var on = new (string Name, bool On)[]
        {
            ("volume", i.VolumeHud), ("battery", i.BatteryAlerts), ("lock keys", i.LockKeyAlerts), ("keyboard language", i.LanguageAlerts),
            ("network", i.NetworkAlerts), ("upkeep", i.UpkeepAlerts), ("bluetooth", i.BluetoothAlerts), ("usb", i.UsbAlerts), ("modes", i.SystemAlerts),
            ("screenshots", i.ScreenshotCards), ("downloads", i.WatchDownloads), ("rain", i.RainAlerts), ("reminders", i.EventReminders),
            ("album colours", i.AlbumTint), ("reactive bars", i.AudioReactive), ("privacy dots", i.PrivacyDot), ("clipboard", i.ClipboardHistory),
        }.Where(x => x.On).Select(x => x.Name);
        var lines = new[]
        {
            $"WinOrbit {typeof(App).Assembly.GetName().Version?.ToString(3)} ({AppPackage.Kind})",
            $"Windows {Environment.OSVersion.Version} · .NET {Environment.Version} · {Environment.ProcessorCount} logical CPUs",
            $"Displays: {string.Join("; ", m.Select(x => $"{x.Bounds.Width}x{x.Bounds.Height} @{x.Scale * 100:0}%{(x.Device == Monitors.Primary.Device ? " (primary)" : "")}"))}",
            $"Rendering: {(LowMemoryRunning ? "software (low memory mode)" : Hub.Settings.General.ForceSoftwareRendering ? "software (forced)" : Layered ? "hardware, settings window layered" : "hardware")} · GPU source: {Hub.Monitor.GpuSource}",
            $"Island: {(i.Enabled ? "on" : "off")} · edge {i.Edge} · {i.Shape} {i.Thickness} · size {i.Scale * 100:0}% · {i.Material} · monitor {i.Monitor} · auto-hide {(i.AutoHide ? "on" : "off")} · hide in fullscreen {(i.HideInFullscreen ? "on" : "off")} · reduced motion {(Motion.Still ? "on" : "off")}",
            $"Live activities on: {string.Join(", ", on)}",
            $"Tabs: {string.Join(", ", i.Modules)}",
            $"Widgets: {Hub.Settings.Widgets.Count} · theme: {Hub.Theme.Current.Name} · Rainmeter: {(Hub.Rainmeter.Installed ? Hub.Rainmeter.Version : "not installed")}",
            $"Look: liquid glass {(Hub.Settings.General.LiquidGlass ? "on" : "off")} · curved edges {(Hub.Settings.General.CurvedGlass ? "on" : "off")} · live glass {(Hub.Settings.General.LiveGlass ? "on" : "off")} · clock {Widgets.WidgetLook.LeadClock(Hub.Settings.Widgets) switch { null => "none", "" => "minimal", var c => c }} · set {(DesktopSets.Find(Hub.Settings.ActiveSetId)?.BuiltIn == true ? Hub.Settings.ActiveSetId : Hub.Settings.ActiveSetId.Length > 0 ? "own" : "none")} · settings {(Hub.Settings.General.Advanced ? "advanced" : "simple")}",
            $"Network: {(Hub.Settings.Privacy.NetworkAllowed ? "allowed" : "off")} · weather {(Hub.Settings.Privacy.WeatherEnabled ? "on" : "off")} · lyrics {(Hub.Settings.Privacy.LyricsEnabled ? "on" : "off")}",
            $"Start-up: {App.StartupTime.TotalMilliseconds:0} ms",
        };
        return string.Join(Environment.NewLine, lines);
    }

    protected override void OnEnter()
    {
        _lastCpu = Process.GetCurrentProcess().TotalProcessorTime;
        _lastAt = DateTime.UtcNow;
        _timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Sample();
        _timer.Start();
        Sample();
    }

    protected override void OnLeave() => _timer?.Stop();

    private void Sample()
    {
        using var p = Process.GetCurrentProcess();
        p.Refresh();
        var now = DateTime.UtcNow;
        var cpu = (p.TotalProcessorTime - _lastCpu).TotalMilliseconds / Math.Max(1, (now - _lastAt).TotalMilliseconds) / Environment.ProcessorCount * 100;
        _lastCpu = p.TotalProcessorTime; _lastAt = now;
        if (_ram is null) return;
        _ram.Text = Lang.F($"{p.PrivateMemorySize64 / 1048576.0:0} MB private · {p.WorkingSet64 / 1048576.0:0} MB working set");
        _cpu!.Text = $"{cpu:0.0}%";
        _threads!.Text = Lang.F($"{Application.Current.Windows.Count} windows · {p.Threads.Count} threads · {p.HandleCount} handles");
        _uptime!.Text = Fmt.Uptime(now - p.StartTime.ToUniversalTime());
        var rm = Process.GetProcessesByName("Rainmeter");
        _rm!.Text = rm.Length == 0 ? Lang.T("Not running") : $"{rm.Sum(x => { try { return x.PrivateMemorySize64; } catch { return 0; } }) / 1048576.0:0} MB";
        foreach (var x in rm) x.Dispose();
    }
}
