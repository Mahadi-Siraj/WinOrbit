using System.IO;
using System.Windows;
using System.Windows.Controls;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Services;

namespace WinOrbit.Shell.Pages;

public sealed class IslandPage : PageBase
{
    public override string Title => Lang.T("Dynamic Island");
    public override string Subtitle => Lang.F($"Click it to open, scroll on it for volume, drag it to move. {Hub.Settings.General.HotkeyIsland} opens it from the keyboard.");
    private static IslandSettings S => Hub.Settings.Island;
    /// <summary>How long copies can be kept; 0 is until WinOrbit quits.</summary>
    private static readonly int[] ClipHours = [0, 1, 8, 24];
    /// <summary>What a tab is for, shown under its name in Island layout.</summary>
    private static string TabBlurb(string id) => id switch
    {
        "media" => Lang.T("Artwork, progress, transport, volume and lyrics."),
        "system" => Lang.T("CPU, memory, GPU (with temperature on NVIDIA), network, disk."),
        "controls" => Lang.T("Volume, brightness (DDC/CI), Wi-Fi, Bluetooth and quick toggles."),
        "focus" => Lang.T("Pomodoro, countdown and stopwatch."),
        "calendar" => Lang.T("The month, your events (kept on this PC) and reminders."),
        "day" => Lang.T("Study, work and business time, water, what is next and to do, on one line. Names and goals below."),
        "weather" => Lang.T("Now, the next hours and days. Needs weather turned on in Settings › Privacy."),
        "notes" => Lang.T("A scratchpad saved on this PC."),
        "clipboard" => Lang.T("Recent copies: text, links, images, files. Needs Clipboard history."),
        "shelf" => Lang.T("Drag files onto the island to park them; drag them out into any app later."),
        "agents" => Lang.T("AI coding sessions and when one needs you (Coding agents, below)."),
        "usage" => Lang.T("Claude Code usage: the 5-hour window, 7 days, today (AI usage, below)."),
        "notifications" => Lang.T("Your Windows notifications (Notifications, below)."),
        "wallpaper" => Lang.T("Change the desktop picture from a folder: previous, shuffle, next, undo. Off until you turn it on."),
        "ai" => Lang.T("Ask an AI model. Turn it on in AI chat below: it has its own setup."),
        _ => "",
    };

    /// <summary>
    /// Island layout: how big the island opens (presets or exact sliders, previewed live on the island) and which
    /// tabs it has, in which order. Every tab can be switched off; the island always keeps at least one.
    /// </summary>
    private UIElement IslandLayout()
    {
        var presets = new (string Name, double W, double H)[] { ("Compact", 420, 260), ("Standard", 460, 290), ("Large", 540, 340), ("Spacious", 620, 400) };
        var current = Array.FindIndex(presets, p => Math.Abs(p.W - S.PanelWidth) < 1 && Math.Abs(p.H - S.PanelHeight) < 1);
        var sizeNote = new TextBlock { FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
        sizeNote.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        void Note() => sizeNote.Text = Lang.F($"Opens at {S.PanelWidth:0} × {S.PanelHeight:0} (Control Centre {S.PanelHeight + 76:0} tall), times the island's Scale.");
        Note();
        void Resize(double w, double h)
        {
            (S.PanelWidth, S.PanelHeight) = Island.IslandWindow.PanelSize(w, h);
            Note();
            Save();
            Hub.Island.PreviewSize();
        }
        var size = new StackPanel();
        var sizes = Kit.Segmented(presets.Select(p => p.Name).ToList(), current, i => { Resize(presets[i].W, presets[i].H); Rebuild(); }, "Island size");
        // A slider leaves the preset: none stays marked, so a click on it brings its size back.
        void Unmark()
        {
            var track = (SelectionTrack)sizes.Child;
            foreach (var choice in track.Children.OfType<StackPanel>().SelectMany(p => p.Children.OfType<RadioButton>())) choice.IsChecked = false;
            track.Select(null);
        }
        size.Children.Add(Kit.Row("Open size", "How big the island is when it opens. It opens while you change this so you can see it.", sizes));
        size.Children.Add(Kit.SliderRow("Width", null, Island.IslandWindow.MinPanelWidth, Island.IslandWindow.MaxPanelWidth, S.PanelWidth, v => { Unmark(); Resize(v, S.PanelHeight); }, v => $"{v:0}", step: 10));
        size.Children.Add(Kit.SliderRow("Height", null, Island.IslandWindow.MinPanelHeight, Island.IslandWindow.MaxPanelHeight, S.PanelHeight, v => { Unmark(); Resize(S.PanelWidth, v); }, v => $"{v:0}", step: 10));
        size.Children.Add(sizeNote);

        // Tabs: one-click sets, a live preview of the tab bar, then every tab as a chip (click to show or hide, drag to move).
        var preview = new Island.TabBarPreview { Margin = new Thickness(0, 4, 0, 10) };
        var picker = new Island.TabPicker(false, TabBlurb);
        picker.Changed += () => { Save(); preview.Refresh(); FollowDayTab(); };
        picker.NeedsSetup += _ => Hub.Island.Peek(Glyph.Info, Lang.T("Turn on AI chat below: it has its own setup"));
        var sets = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (pname, hint, ids) in Island.TabChoice.Presets)
        {
            var b = Kit.Btn(pname, () =>
            {
                var had = S.Notifications;
                Island.TabChoice.Apply(ids); Save(); picker.Build(); preview.Refresh(); FollowDayTab();
                if (!had && S.Notifications) _ = Island.TabChoice.AskForNotifications();
            }, tooltip: hint);
            b.Margin = new Thickness(0, 0, 8, 6);
            sets.Children.Add(b);
        }
        var tabs = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        tabs.Children.Add(Kit.Row("Tabs", "Pick a set, or click tabs below to show or hide them. Drag a tab onto another to move it (or Ctrl + arrow keys). You can also right-click the tab bar on the island.", sets, false));
        tabs.Children.Add(preview);
        tabs.Children.Add(picker);
        var folder = new TextBlock { FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 300 };
        folder.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        void FolderNote() => folder.Text = string.IsNullOrEmpty(S.WallpaperFolder) ? Lang.T("Automatic") : System.IO.Path.GetFileName(S.WallpaperFolder.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : S.WallpaperFolder;
        FolderNote();
        var wallpaperRow = Kit.Row("Wallpaper tab folder", "Where the Wallpaper tab finds pictures. Automatic uses the folder of your current wallpaper.",
            Kit.Buttons(folder,
                Kit.Btn("Choose…", () =>
                {
                    var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Choose a folder of wallpapers") };
                    if (dlg.ShowDialog() != true) return;
                    S.WallpaperFolder = dlg.FolderName;
                    FolderNote();
                    Save();
                }, tooltip: "Choose the Wallpaper tab folder"),
                Kit.Btn("Automatic", () => { S.WallpaperFolder = ""; FolderNote(); Save(); }, tooltip: "Let the Wallpaper tab pick the folder")));
        System.Windows.Automation.AutomationProperties.SetName(folder, Lang.T("Wallpaper tab folder"));
        return Kit.Fold(Glyph.Tiles, "Island layout", "Which tabs it has, in which order, and how big it opens.", "Keep only what you use, in the order you like, at the size you like. On the island, ←/→ or the number keys switch between tabs.", Kit.FoldState.None,
            size, tabs, wallpaperRow, ControlTilesRow(),
            Kit.Row("Reset", "Standard size, every tab back in its usual order.", Kit.Btn("Reset layout", () => { S.TabOrder.Clear(); Resize(460, 290); Rebuild(); }), false));
    }

    private static void Save() { Hub.Store.Save(); Hub.Island.Apply(); }

    /// <summary>Which switches the Control Centre has. Eight fit; while all places are taken the others wait.</summary>
    private static UIElement ControlTilesRow()
    {
        var boxes = new WrapPanel { Margin = new Thickness(0, 2, 0, 10) };
        var note = Ui.Text("", "Text.Caption");
        var filling = false;
        void Refresh()
        {
            filling = true;
            var shown = Island.ControlTiles.Shown(S.ControlTiles);
            var full = shown.Count >= Island.ControlTiles.Most;
            foreach (var box in boxes.Children.OfType<CheckBox>())
            {
                var on = shown.Contains((string)box.Tag);
                box.IsChecked = on;
                box.IsEnabled = on ? shown.Count > 1 : !full;
            }
            filling = false;
            note.Text = full ? Lang.T("All eight places are taken. Switch one off to swap it for another.") : Lang.F($"{shown.Count} of eight places used. A new one goes to the end.");
        }
        foreach (var (id, name) in Island.ControlTiles.All)
        {
            var box = new CheckBox { Content = name, Tag = id, Width = 140, Margin = new Thickness(0, 5, 8, 5) };
            void Switched(object s, RoutedEventArgs e)
            {
                if (filling) return;
                if (Island.ControlTiles.With(S.ControlTiles, id, box.IsChecked == true) is { } now) { S.ControlTiles = now; Save(); }
                Refresh();
            }
            box.Checked += Switched;
            box.Unchecked += Switched;
            boxes.Children.Add(box);
        }
        Refresh();
        var all = new StackPanel();
        all.Children.Add(Kit.Row("Control Centre switches", "The eight under the sliders. Wi-Fi, Bluetooth, Airplane and Don't disturb always stay.",
            Kit.Btn("The usual eight", () => { S.ControlTiles = new(); Save(); Refresh(); }), false));
        all.Children.Add(note);
        all.Children.Add(boxes);
        return all;
    }

    private System.Windows.Controls.Primitives.ToggleButton? _dayTab;

    /// <summary>The tabs above and the "Day tab" switch are the same choice.</summary>
    private void FollowDayTab() { if (_dayTab is { } t) t.IsChecked = S.Modules.Contains("day"); }

    /// <summary>Your day: the Day tab, the dashboard, and what you keep track of.</summary>
    private UIElement DaySection()
    {
        var d = Hub.Settings.Day;
        void Keep() { Hub.Store.Save(); Hub.Day.Refresh(); }
        var rows = new List<UIElement>
        {
            Kit.ToggleRow("Day tab", "Adds a Day tab to the island. Press play when you study or work and the line lifts; tick off the gym, press the glass when you drink. Focus blocks, your calendar and your tasks are on it too. There is a Day widget as well, and both show the same. All of it stays on this PC.",
                S.Modules.Contains("day"), v => { if (v == S.Modules.Contains("day")) return; Island.TabChoice.Set("day", v); Save(); }, false, Island.IslandWindow.GlyphDay)
                .With(r => _dayTab = Kit.SwitchOf(r))
        };
        rows.Add(Kit.Row("Dashboard", "The same day over the whole screen: all your trackers, the sun going over the hills of your day, your calendar hanging from the line, tasks, the week and your song.",
            Kit.Btn("Open", WinOrbit.Day.Dashboard.Open, tooltip: "Open the dashboard")));
        // Your trackers, as they are now.
        var list = new StackPanel();
        var every = new[] { 0, 60, 90, 120 };
        var drink = Kit.Row("Remind me to drink", "A card on the island when that long has passed without a glass, between 7 in the morning and 10 at night. Not after you had enough for the day.",
            Kit.Segmented(new[] { "Off", "1 h", "1½ h", "2 h" }, Math.Max(0, Array.IndexOf(every, d.WaterEvery)), i => { d.WaterEvery = every[i]; Keep(); }, "Remind me to drink"));
        string? listed = null;
        var buttons = new Dictionary<(string, string), Button>();
        void Fill()
        {
            var shown = Hub.Day.Shown;
            var sign = WinOrbit.Day.Trackers.Sign(shown);
            if (sign == listed) return;
            listed = sign;
            list.Children.Clear();
            buttons.Clear();
            drink.Visibility = shown.Any(k => k.Id == WinOrbit.Day.Trackers.Water) ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kind in shown)
            {
                var name = Hub.Day.Name(kind.Id);
                Button Act(string glyph, string tip, Action act, bool on = true)
                {
                    var b = Ui.IconButton(glyph, tip, () => { act(); Fill(); if (buttons.GetValueOrDefault((kind.Id, glyph)) is { IsEnabled: true } same) same.Focus(); }, 32);
                    b.IsEnabled = on;
                    buttons[(kind.Id, glyph)] = b;
                    System.Windows.Automation.AutomationProperties.SetName(b, $"{name}: {tip}");
                    return b;
                }
                var at = shown.IndexOf(kind);
                var water = kind.Id == WinOrbit.Day.Trackers.Water;
                var what = WinOrbit.Day.TrackerDesk.Words(kind.Measure).Name;
                var goal = WinOrbit.Day.TrackerDesk.Goal(kind);
                list.Children.Add(Kit.Row(name, goal.Length > 0 ? $"{what} · {goal}" : what, Kit.Buttons(
                    Act(Glyph.Up, Lang.T("Move up"), () => Hub.Day.Arrange(s => WinOrbit.Day.Trackers.Move(s, kind.Id, -1)), !water && at > 0),
                    Act(Glyph.Down, Lang.T("Move down"), () => Hub.Day.Arrange(s => WinOrbit.Day.Trackers.Move(s, kind.Id, 1)), !water && at + 1 < shown.Count(k => k.Id != WinOrbit.Day.Trackers.Water)),
                    Act(Glyph.Edit, Lang.T("Change…"), () => WinOrbit.Day.TrackerDesk.Edit(kind)),
                    Act(Glyph.Cancel, Lang.T("Put away"), () => Hub.Day.Arrange(s => WinOrbit.Day.Trackers.PutAway(s, kind.Id))))));
            }
        }
        Fill();
        // The dashboard and the Day tab change the list too.
        list.Loaded += (_, _) => { Hub.Day.Changed -= Fill; Hub.Day.Changed += Fill; Fill(); };
        list.Unloaded += (_, _) => Hub.Day.Changed -= Fill;
        rows.Add(Kit.Row("What you keep track of", "Time, pages, the gym, money, your weight: whatever you like, in your order. The island shows the first three, the dashboard all of them.",
            Kit.Btn("Choose…", () => { WinOrbit.Day.TrackerDesk.Choose(); Fill(); }, tooltip: "Choose what to keep track of")));
        rows.Add(list);
        rows.Add(drink);
        rows.Add(Try((Lang.T("Water card"), "water"), (Lang.T("Ended while asleep"), "day-ended")));
        return Kit.Fold(Island.IslandWindow.GlyphDay, "Your day", "Study, the gym, pages, money, water: what you keep track of.", null, Kit.FoldState.First, [.. rows]);
    }

    /// <summary>After how long with nobody at the PC something opens by itself.</summary>
    private static ComboBox StepAwayCombo(int minutes, Action<int> set) =>
        Kit.Combo(StepAway.Choices.Select(m => m == 0 ? Lang.T("Off") : m == 1 ? Lang.T("After 1 minute") : Lang.F($"After {m} minutes")), Math.Max(0, Array.IndexOf(StepAway.Choices, minutes)),
            i => { set(StepAway.Choices[i]); Hub.StepAway.Renew(); }, 150);

    private static Border SkylightSection() => Kit.Fold(Glyph.Moon, "Skylight", "The real sky over your town, full screen, with a big clock.", null, Kit.FoldState.None,
        Kit.Row("Open the Skylight", "The sky over your town as it is right now fills the screen, with the time standing behind the hills. Drag to move through the day, point at a light for its name. Worked out on this PC, with nothing sent anywhere.",
            Kit.Btn("Open", WinOrbit.Skylight.Skylight.Open, tooltip: "Open the Skylight"), false),
        Kit.Row("When I step away", "With nobody at the PC, the Skylight opens by itself, and goes at the first touch. It stays away from videos, calls, games and presentations. The screen still turns off when Windows is set to.",
            StepAwayCombo(Hub.Settings.General.SkylightAway, m => { Hub.Settings.General.SkylightAway = m; Hub.Store.Save(); })));

    private static Border MusicModeSection()
    {
        var o = Hub.Settings.MusicMode;
        void Keep() { Hub.Store.Save(); WinOrbit.Island.MusicMode.SettingsChanged(); }
        var looks = WinOrbit.Island.MusicLook.All;
        var grounds = new[] { "aura", "cover", "spill", "picture", "black" };
        var file = new TextBlock { FontSize = 12, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240 };
        file.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        FrameworkElement? own = null;
        void Say(string text) { file.Text = text; System.Windows.Automation.AutomationProperties.SetName(file, Lang.F($"Music Mode picture: {text}")); }
        async void Own()
        {
            string path = o.Picture, name = System.IO.Path.GetFileName(path);
            own!.Visibility = o.Background == "picture" ? Visibility.Visible : Visibility.Collapsed;
            Say(path.Length == 0 ? Lang.T("None chosen") : name);
            // A drive that is gone can take seconds to say so.
            if (o.Background == "picture" && path.Length > 0 && !await Task.Run(() => System.IO.File.Exists(path)) && path == o.Picture) Say(Lang.F($"Not found: {name}"));
        }
        own = Kit.Row("Your picture", "It is darkened so that the words stay easy to read. You can also drop a picture on Music Mode.", Kit.Buttons(file, Kit.Btn("Choose…", () =>
        {
            if (WinOrbit.Island.MusicBackdrop.Choose(Window.GetWindow(file)) is not { } chosen) return;
            o.Picture = chosen;
            Own();
            Keep();
        }, tooltip: "Choose the picture for Music Mode")));
        Own();
        return Kit.Group(
            Kit.ToggleRow("Music Mode", "The song fills the screen: its words as they are sung, over the cover's own colours. Open it from the island's media tab or the launcher.",
                o.Enabled, v =>
                {
                    o.Enabled = v;
                    Keep();
                    if (!v) WinOrbit.Island.MusicMode.Shut();
                    Hub.Island.Apply();
                    App.Current.RegisterHotkeys();
                    if (v) SettingsPage.WarnIfTaken(Hub.Settings.General.HotkeyMusic);
                }, false, Glyph.Music),
            Kit.Row("Look", "See them all with your song before you choose.", Kit.Buttons(
                Kit.Combo(looks.Select(l => l.Name), Math.Max(0, Array.FindIndex(looks, l => l.Id == o.Style)), i => { o.Style = looks[i].Id; Keep(); }, 150),
                Kit.Btn("Compare", () => WinOrbit.Island.MusicMode.Preview(looks: true)))),
            Kit.Row("Background", "Aura drifts in the cover's colours. Cover is the cover itself, blurred. Spill lets its colours run out to the sides. Picture is one of your own.",
                Kit.Segmented(new[] { "Aura", "Cover", "Spill", "Picture", "Black" }, Math.Max(0, Array.IndexOf(grounds, o.Background)), i => { o.Background = grounds[i]; Own(); Keep(); }, "Music Mode background")),
            own,
            Kit.Row("Edge", "Glow is a light in the cover's colours that goes round the edge. Visualizer is the island's moving shape, all the way round: bass at the bottom, treble at the top.",
                Kit.Segmented(new[] { "Glow", "Visualizer", "Both", "Off" }, o.EdgeLight ? o.EdgeSound ? 2 : 0 : o.EdgeSound ? 1 : 3, i => { (o.EdgeLight, o.EdgeSound) = (i is 0 or 2, i is 1 or 2); Keep(); }, "Music Mode edge")),
            Kit.Row("When I step away", "With music on and nobody at the PC, Music Mode opens by itself, and goes at the first touch. It stays away from videos, calls, games and presentations. The screen still turns off when Windows is set to.",
                StepAwayCombo(o.WhenAway, m => { o.WhenAway = m; Keep(); })),
            Kit.Adv(Kit.ToggleRow("Lite mode", "No drifting, no glow, no opening animation. WinOrbit does this by itself on battery and on PCs with weak graphics.", o.Lite, v => { o.Lite = v; Keep(); })),
            Kit.Adv(SettingsPage.HotkeyRow("Shortcut to open or close it", Hub.Settings.General.HotkeyMusic, v => Hub.Settings.General.HotkeyMusic = v, about: "None until you choose one: click the box, then press the keys together.")),
            Kit.Adv(Kit.SliderRow("Words for every song", "Some Bluetooth headphones play a moment late. Move the words later to match. One song that is off can be set in Music Mode's own options.",
                -MusicModeSettings.MostOffset, MusicModeSettings.MostOffset, o.ShiftFor(""), v => { o.Offset = Math.Round(v, 1); Keep(); }, WinOrbit.Island.MusicMode.NudgeText, step: 0.1)));
    }

    /// <summary>
    /// AI chat: off by default; a model on this PC (no key, nothing leaves the PC) or a service with your own key, kept in
    /// Windows Credential Manager. The status line always says what's still missing.
    /// </summary>
    private static UIElement AiChatSection()
    {
        var a = Hub.Settings.Ai;
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), MaxWidth = 420 };
        status.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        void Status() => status.Text = AiChat.NotReady() ?? Lang.T("Ready. Open the island and pick the AI tab.");
        var details = new StackPanel();

        void Build()
        {
            details.Children.Clear();
            var p = AiChat.Current;
            if (p.Id is "local" or "custom")
            {
                var url = new TextBox { Text = AiChat.BaseUrl, Width = 260 };
                System.Windows.Automation.AutomationProperties.SetName(url, Lang.T("Address"));
                url.LostFocus += (_, _) =>
                {
                    if (AiChat.Current != p || !url.IsLoaded) return;
                    var v = url.Text.Trim().TrimEnd('/');
                    if (v.Length == 0) v = p.DefaultBase;
                    if (v == AiChat.BaseUrl) return;
                    if (v.Length > 0 && AiEndpoint.Problem(p.Id, v) is { } problem)
                    {
                        url.Text = AiChat.BaseUrl;
                        status.Text = Lang.F($"{problem} Address unchanged.");
                        return;
                    }
                    a.BaseUrl = v == p.DefaultBase ? "" : v;
                    a.Model = "";
                    Hub.AiChat.Clear();
                    Hub.Store.Save();
                    Build();
                    Status();
                };
                details.Children.Add(Kit.Row("Address", p.Id == "local"
                    ? "Ollama: http://127.0.0.1:11434/v1 (the default) · LM Studio: http://127.0.0.1:1234/v1. Start the app and download a model there first."
                    : "Use HTTPS outside this PC. Changing the address clears the chat and model. Keys are separate for each address.", url));
            }
            if (p.NeedsKey || p.Id == "custom")
            {
                var has = AiChat.HasKey(p.Id);
                var box = new PasswordBox { Width = 190 };
                System.Windows.Automation.AutomationProperties.SetName(box, Lang.T("Key"));
                var buttons = new List<UIElement> { box, Kit.Btn(has ? "Replace" : "Save key", () =>
                {
                    if (box.Password.Trim().Length == 0) return;
                    try { AiChat.SaveKey(p.Id, box.Password); Hub.AiChat.Clear(); } catch (Exception ex) { status.Text = ex.Message; return; }
                    box.Clear();
                    Build();
                    Status();
                }, accent: !has) };
                if (has) buttons.Add(Kit.Btn("Remove", () => { AiChat.ForgetKey(p.Id); Hub.AiChat.Clear(); Build(); Status(); }));
                details.Children.Add(Kit.Row("Your key", Lang.F($"{(has ? Lang.T("A key is saved. ") : "")}{p.KeyHint} It's kept in Windows Credential Manager (encrypted for your Windows account), never in WinOrbit's settings, and sent only to this service."), Kit.Buttons(buttons.ToArray())));
            }
            var model = new TextBox { Text = AiChat.Model, Width = 200 };
            System.Windows.Automation.AutomationProperties.SetName(model, Lang.T("Model"));
            void SetModel(string v) { v = v.Trim(); model.Text = v.Length > 0 ? v : p.DefaultModel; a.Model = v == p.DefaultModel ? "" : v; Hub.Store.Save(); Status(); }
            model.LostFocus += (_, _) => SetModel(model.Text);
            Button? pick = null;
            pick = Kit.Btn("Choose…", async () =>
            {
                SetModel(model.Text);
                var names = p.Anthropic ? new List<string> { "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5" } : new List<string>();
                if (!p.Anthropic)
                {
                    status.Text = Lang.T("Asking the service for its models…");
                    var token = Hub.AiChat.ModelListToken;
                    try
                    {
                        names = await AiChat.ModelsAsync(token);
                        if (token.IsCancellationRequested || pick?.IsLoaded != true) return;
                        Status();
                    }
                    catch (Exception) when (token.IsCancellationRequested || pick?.IsLoaded != true) { return; }
                    catch (Exception ex) { status.Text = ex is InvalidOperationException or AiException ? ex.Message : Lang.F($"Couldn't get the list: {ex.Message}"); return; }
                    if (names.Count == 0) { status.Text = AiChat.IsLocal ? Lang.T("The service lists no models. For Ollama, download one first (ollama pull llama3.2).") : Lang.T("The service lists no models. Type the model's name instead."); return; }
                }
                var menu = new ContextMenu { PlacementTarget = pick, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                foreach (var n in names) menu.Items.Add(new MenuItem { Header = n, IsChecked = n == AiChat.Model }.With(m => m.Click += (_, _) => SetModel(n)));
                menu.IsOpen = true;
            });
            details.Children.Add(Kit.Row("Model", p.Anthropic
                ? "Claude Opus 5.5 is the default. Sonnet 5.5 and Haiku 5.5 answer faster and cost less."
                : p.Id == "local" ? "Choose… lists the models you've downloaded." : "Type its name, or Choose… to ask the service for its list.", Kit.Buttons(model, pick)));
        }
        Build();
        Status();

        var index = Math.Max(0, Array.FindIndex(AiChat.Providers, x => x.Id == a.Provider));
        return Kit.Fold(GlyphChatRow, "AI chat", "Ask an AI from the island.", "Chat with an AI from the island: a model running on this PC (free; nothing leaves your computer) or a service like Claude or OpenAI with your own key (you pay that service). Off by default. Answers are plain text; nothing in them is opened or run, and the chat is forgotten when WinOrbit closes.", Kit.FoldState.First,
            Kit.ToggleRow("AI chat", "Adds an AI tab to the island. Messages are sent only when you press Enter, and only to the service below. A model on this PC needs only this switch; an online service also needs network access (Settings › Privacy & network) and its address must use https. Each request shows in the network ledger (the service's name, never what you wrote).",
                a.Enabled, v => { a.Enabled = v; if (!v) Hub.AiChat.Clear(); Save(); Status(); }, true, ""),
            Kit.Row("Model service", null, Kit.Combo(AiChat.Providers.Select(x => x.Name), index, i =>
            {
                if (a.Provider == AiChat.Providers[i].Id) return;
                a.Provider = AiChat.Providers[i].Id;
                a.BaseUrl = "";
                a.Model = "";
                Hub.Store.Save();
                Hub.AiChat.Clear();
                Build();
                Status();
            }, 280)),
            details,
            Kit.Row("Status", null, status),
            Kit.Row("Open", "Opens the AI tab on the island.", Kit.Btn("Open AI chat", () => Hub.Island.Demo("open:ai")), false));
    }
    private const string GlyphAgentsRow = "";

    private const string GlyphChatRow = "\uE99A", GlyphBellRow = "\uEA8F";
    private const string GlyphMicRow = "";

    private void ImportCalendar()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = Lang.T("Import calendar events"), Filter = Lang.T("Calendar file") + "|*.ics;*.ical;*.ifb" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var info = new FileInfo(dlg.FileName);
            if (info.Length > 20 * 1024 * 1024) { Dialogs.Message("File too large", "That calendar file is over 20 MB. Export a shorter date range and try again."); return; }
            var result = IcsImport.Parse(File.ReadAllText(dlg.FileName), DateTime.Now, info.Name);
            var events = Hub.Store.Data.Events;
            var before = events.Count;
            var added = IcsImport.Merge(events, result.Events, result.Replaces);
            var removed = before + added - events.Count;
            if (added + removed > 0)
            {
                Hub.Store.SaveData();
                Hub.Island.RefreshCalendar();
            }
            var (title, text) = IcsImport.Report(result, added, removed, info.Name);
            Dialogs.Message(title, text);
            if (added + removed > 0) Rebuild();
        }
        catch (Exception ex) { Dialogs.Message("Import failed", ex.Message); }
    }
    private static bool Side => S.Edge is "Left" or "Right";
    /// <summary>Brings the plain controls up to date after undo or a ready look; the pictures follow on their own.</summary>
    private Action? _follow;

    protected override void OnEnter() => Live(() => { LookDesk.Changed += Follow; Follow(); }, () => LookDesk.Changed -= Follow);
    private void Follow() => _follow?.Invoke();

    /// <summary>A list of apps (process names) as removable chips, plus "Add app…" which lists the apps open right now.</summary>
    private static WrapPanel AppPicker(List<string> list)
    {
        var panel = new WrapPanel();
        void Fill()
        {
            panel.Children.Clear();
            foreach (var app in list.ToList())
                panel.Children.Add(Kit.Btn(app, () => { list.Remove(app); Save(); Fill(); }, Glyph.Cancel, tooltip: Lang.F($"Remove {app}")).With(b => b.Margin = new Thickness(0, 0, 8, 8)));
            panel.Children.Add(Kit.Btn("Add app…", () =>
            {
                var apps = RunningApps.List().Where(a => !list.Contains(a.Process, StringComparer.OrdinalIgnoreCase)).ToList();
                var options = apps.Select(a => a.Name.Equals(a.Process, StringComparison.OrdinalIgnoreCase) ? a.Name : $"{a.Name}  ({a.Process})").ToList();
                options.Add(Lang.T("Type a program name…"));
                var i = Dialogs.Choose("Add app", "Apps open right now. Open the one you want first if it isn't here.", options);
                if (i < 0) return;
                var pick = i < apps.Count ? apps[i].Process : Dialogs.Prompt("Add app", "Program name, as in Task Manager's Details tab (e.g. obs64 or vlc.exe)", "", "Add")?.Trim();
                if (string.IsNullOrEmpty(pick)) return;
                if (pick.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) pick = pick[..^4];
                if (!list.Contains(pick, StringComparer.OrdinalIgnoreCase)) { list.Add(pick); Save(); }
                Fill();
            }, Glyph.Add).With(b => b.Margin = new Thickness(0, 0, 8, 8)));
        }
        Fill();
        return panel;
    }

    /// <summary>Shows each of these on the island, with pretend news.</summary>
    private static UIElement Try(params (string Name, string Demo)[] demos) => Kit.WideRow("Preview", null,
        Kit.WrapButtons([.. demos.Select(d => Kit.Btn(d.Name, () => Hub.Island.Demo(d.Demo)))]));

    protected override void Build()
    {
        Pinned.Content = LookDesk.Stage(out var stage);
        var off = Kit.Notice(Glyph.More, "The island is off", "Turn it on to get time, media, timers and quick controls at the edge of your screen.", "T.Warn",
            Kit.Btn("Turn on", () => { S.Enabled = true; Save(); Rebuild(); }, null, true));
        off.Visibility = S.Enabled ? Visibility.Collapsed : Visibility.Visible;
        Children.Add(off);

        var monitors = Monitors.All();
        var monitorOptions = new List<string> { Lang.T("Primary display"), Lang.T("Every display") };
        monitorOptions.AddRange(monitors.Select(m => m.Label));
        var selected = S.Monitor == "primary" ? 0 : S.Monitor == "all" ? 1 : monitors.FindIndex(m => m.Device == S.Monitor) is var at and >= 0 ? 2 + at : monitorOptions.Count;
        if (selected == monitorOptions.Count) monitorOptions.Add(Lang.T("A display that isn't connected"));   // its choice is kept for when it is back
        var size = Kit.Slider(0.8, 1.4, S.Scale, v => { if (Math.Abs(v - S.Scale) > 0.004) LookDesk.Change("direct:Size", () => S.Scale = Math.Round(v, 2)); }, v => $"{v * 100:0}%");
        _follow = () => { if (size.Tag is Slider { IsMouseCaptureWithin: false } s && Math.Abs(s.Value - S.Scale) > 0.004) s.Value = S.Scale; };
        Children.Add(Kit.Heading("Look and place"));
        Children.Add(Kit.Open(Kit.Fold(Glyph.Drop, "Appearance", "Pick a picture. The preview and your island change at once.", null, Kit.FoldState.None,
            LookPictures.Row("Shape", null, LookPictures.Shapes, false, () => stage.Show(IslandStage.Pose.Closed)),
            LookPictures.Row("Material", null, LookPictures.Materials),
            LookPictures.Row("Motion", "Point at one to see it move. Reduce motion in Appearance switches both off.", LookPictures.Motions, chosen: stage.Play),
            Kit.Adv(LookPictures.Row("Thickness", null, LookPictures.Thicknesses, chosen: () => stage.Show(IslandStage.Pose.Closed))),
            Kit.Row("Size", null, size),
            Kit.Adv(Kit.Row("Every detail by hand", "Opacity, rim, glow, springs, timing and colours.", Kit.Buttons(
                Kit.Btn("Master mode", () => Owner?.Navigate("master"), Glyph.Color), Kit.Btn("Edit glass", () => Owner?.Navigate("studio"), Glyph.Drop)))))));

        // Which rows there are, and what they are called, depends on the edge.
        var place = new StackPanel();
        // With an island on every display each has its own place.
        List<(double X, double Y)> Spots() => [.. (S.Monitor == "all" ? Monitors.All().Select(m => m.Device) : [""]).Select(d => WinOrbit.Island.IslandWindow.OffsetOn(S, d))];
        var centre = new StackPanel();   // on its own, so the offset slider can reword it without rebuilding itself
        void Centre()
        {
            centre.Children.Clear();
            var far = Spots().MaxBy(o => Math.Abs(o.X)).X;
            centre.Children.Add(Kit.Row("Centre the island", far == 0 ? "It's exactly centred now." : Lang.F($"It's {Math.Abs(far):0} px {(far < 0 ? (Side ? Lang.T("above") : Lang.T("left")) : (Side ? Lang.T("below") : Lang.T("right")))} of centre."),
                Kit.Btn("Centre now", () => { Hub.Island.Centre(); Place(); }, Glyph.Check, true)));
        }
        void Place()
        {
            place.Children.Clear();
            // The sliders start at the first display's place and move them all.
            var first = Spots()[0];
            place.Children.Add(Kit.Adv(Kit.SliderRow(Side ? "Vertical offset" : "Horizontal offset", "Distance from the middle of the edge. You can also drag the island.", -900, 900, first.X, v => { WinOrbit.Island.IslandWindow.OffsetAll(S, x: Math.Round(v)); Save(); Centre(); }, v => $"{v:0}")));
            place.Children.Add(Kit.Adv(Kit.SliderRow(Lang.F($"Distance from {(S.Edge == "Top" ? Lang.T("top") : S.Edge == "Bottom" ? Lang.T("the taskbar") : Lang.T("the edge"))}"), null, 0, 120, first.Y, v => { WinOrbit.Island.IslandWindow.OffsetAll(S, y: Math.Round(v)); Save(); }, v => $"{v:0} px")));
            Centre();
            place.Children.Add(centre);
        }
        Place();
        Children.Add(Kit.Fold(Glyph.Monitor, "Placement", "On or off, which display and which edge.", null, Kit.FoldState.First,
            Kit.ToggleRow("Show the Dynamic Island", null, S.Enabled, v => { S.Enabled = v; Save(); off.Visibility = v ? Visibility.Collapsed : Visibility.Visible; }, false),
            LookPictures.EdgeRow(Place),
            Kit.Row("Display", monitors.Count > 1 ? "With several displays each island can be dragged to its own position." : "Only one display is connected.",
                Kit.Combo(monitorOptions, selected, i => { if (i - 2 < monitors.Count) { S.Monitor = i == 0 ? "primary" : i == 1 ? "all" : monitors[i - 2].Device; Save(); Place(); } })),
            place,
            Kit.Adv(Kit.ToggleRow("Snap to centre while dragging", "An outline marks the exact centre and draws the island in when you drag it close.", S.SnapToCentre, v => { S.SnapToCentre = v; Save(); })),
            Kit.Adv(Kit.ToggleRow("Keep centred", "Dragging only changes the distance from the edge.", S.KeepCentred, v => { S.KeepCentred = v; if (v) Hub.Island.Centre(); Save(); Place(); })),
            Kit.Row("Reset position", "Back to the top centre on every display.", Kit.Btn("Reset", () => { S.MoveTo("Top"); S.OffsetY = 10; LookDesk.Moved(); Place(); }, Glyph.Refresh))));
        Children.Add(IslandLayout());

        var glances = Array.FindAll(WinOrbit.Island.IslandWindow.Glances, g => AddOns.ShowsGlance(g.Id));
        Children.Add(Kit.Fold(Glyph.Clock, "Collapsed capsule", "What the small island shows when it is closed.", "Live activity (a timer, a download, or media) takes the left side.", Kit.FoldState.None,
            Kit.WideRow("When nothing is happening", "Clock shows the time and date (switch them below). Rather have a clock widget on the desktop? Pick System for CPU and memory, Status for Wi-Fi, Bluetooth and battery, Eyes for a pair of eyes that follow your pointer and blink (they nod off when the pointer rests for a minute), or Quiet for just the glass.",
                Kit.Segmented(glances.Select(g => g.Name).ToArray(), Math.Max(0, Array.FindIndex(glances, g => g.Id == WinOrbit.Island.IslandWindow.GlanceOf(S.Glance))), i => { S.Glance = glances[i].Id; Save(); Rebuild(); })),
            Kit.ToggleRow("Time", "With Clock.", S.ShowTime, v => { S.ShowTime = v; Save(); }, true, Glyph.Clock),
            Kit.ToggleRow("Date", "With Clock.", S.ShowDate, v => { S.ShowDate = v; Save(); }, true, Glyph.Calendar),
            Kit.ToggleRow("Now playing", null, S.ShowMedia, v => { S.ShowMedia = v; Save(); }, true, Glyph.Music),
            Kit.ToggleRow("Active timer", null, S.ShowTimer, v => { S.ShowTimer = v; Save(); }, true, Glyph.Stopwatch),
            Kit.Adv(Kit.ToggleRow("CPU and memory", "Beside the clock. Samples system load only while visible.", S.ShowSystem, v => { S.ShowSystem = v; Save(); }, true, Glyph.Chip))));

        Children.Add(Kit.Heading("Effects"));
        Children.Add(FeedbackSection.Charging(out var refresh));
        Children.Add(FeedbackSection.Light(refresh));
        Children.Add(FeedbackSection.Greetings());
        string[] skies = ["Off", "Weather", "Snow", "Rain"];
        Children.Add(Kit.Fold(Glyph.Cloud, "Weather in the glass", "The small island as a snow globe, or a window in the rain.", null, Kit.FoldState.None,
            Kit.WideRow("What falls", Lang.F($"Snow settles in the closed island and whirls up when you point at it, carry it or close it. Rain gathers in drops that run down now and then. {(Hub.Weather.Enabled
                    ? Lang.T("With the weather shows whatever falls at your place, and nothing when it is dry. It checks the forecast about every half hour.")
                    : Lang.T("With the weather needs Weather (with your place) in Settings › Privacy & network."))}"),
                Kit.Segmented(["Off", Lang.T("With the weather"), "Snow", "Rain"], Math.Max(0, Array.IndexOf(skies, S.WeatherInGlass)), i => { S.WeatherInGlass = skies[i]; Save(); })),
            Try(("Snow", "snow"), ("Rain", "drops"))));
        Children.Add(MusicModeSection());
        Children.Add(SkylightSection());

        Children.Add(Kit.Heading("Live activities"));
        // What the island shows on its own, the moment it happens. Windows pushes these events; the lock keys and the keyboard
        // language are the exceptions, and their rows say so.
        Children.Add(Kit.Fold(Glyph.Volume, "Sound and keys", "The volume meter, lock keys and keyboard language.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Volume and brightness meter", "Changing the volume — keyboard keys, the taskbar, scrolling on the island — or a laptop's brightness shows a glass meter in the capsule. With several outputs its picture says which one is playing.", S.VolumeHud, v => { S.VolumeHud = v; Save(); }, false, Glyph.Volume),
            Kit.ToggleRow("Caps Lock, Num Lock and Scroll Lock", "A key cap with its light when you switch one. WinOrbit asks Windows whether the three lock lights are on about eight times a second; it never sees what you type.", S.LockKeyAlerts, v => { S.LockKeyAlerts = v; Save(); }, true, Glyph.Keyboard),
            Kit.Adv(Kit.ToggleRow("Keyboard language", "A key cap with the language (EN, BN, FR…) when you switch keyboards with Win+Space, Alt+Shift or the taskbar. Only runs when you have more than one keyboard: WinOrbit then asks Windows which keyboard the app in front uses, four times a second. It never sees what you type.", S.LanguageAlerts, v => { S.LanguageAlerts = v; Save(); }, true, Glyph.Globe)),
            Try(("Volume", "volume"), ("Microphone", "mic"), (Lang.T("Caps Lock"), "caps"), (Lang.T("Keyboard language"), "language"))));
        Children.Add(Kit.Fold(Glyph.Bluetooth, "Devices and connections", "Wi-Fi, headphones, drives and Windows switching modes.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Wi-Fi and Ethernet", "Connected (with the network's name), disconnected, and when the internet behind it is gone or back. Read locally from Windows; nothing is sent anywhere.", S.NetworkAlerts, v => { S.NetworkAlerts = v; Save(); }, true, Glyph.Wifi),
            Kit.ToggleRow("Full drive or restart due", "Says once when a drive is almost full, or when Windows is waiting for a restart to finish an update.", S.UpkeepAlerts, v => { S.UpkeepAlerts = v; Save(); }, true, Glyph.Diagnostic),
            Kit.ToggleRow("Bluetooth devices", "Your paired headphones, keyboards, mice and phones connecting and disconnecting.", S.BluetoothAlerts, v => { S.BluetoothAlerts = v; Save(); }, true, Glyph.Bluetooth),
            Kit.Adv(Kit.ToggleRow("USB devices", "Drives, mice, controllers and other USB devices plugged in or removed, by name.", S.UsbAlerts, v => { S.UsbAlerts = v; Save(); }, true, Glyph.Usb)),
            Kit.Adv(Kit.ToggleRow("Display and system modes", "Dark or light mode, night light and airplane mode switching on or off. Windows signals each change; nothing is checked on a timer.", S.SystemAlerts, v => { S.SystemAlerts = v; Save(); }, true, Glyph.Moon)),
            Try(("Wi-Fi", "wifi"), (Lang.T("No internet"), "no-internet"), (Lang.T("Back online"), "back-online"), ("Bluetooth", "bluetooth"), ("USB", "usb"), (Lang.T("Wi-Fi off"), "wifi-radio"), (Lang.T("Bluetooth on"), "bt-radio"), (Lang.T("Dark mode"), "dark"), (Lang.T("Night light"), "night"), (Lang.T("Airplane mode"), "airplane"))));
        Children.Add(Kit.Fold(Glyph.Photo, "Files and copies", "Screenshots, downloads and what you copied.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Screenshots", "A card with a thumbnail when a screenshot lands in your Screenshots folder (Win+PrtScn, Snipping Tool). Click it to open the picture, drag it straight into a chat or email, or show it in its folder.", S.ScreenshotCards, v => { S.ScreenshotCards = v; Save(); }, true, Glyph.Photo),
            Kit.ToggleRow("Download activity","Watches your Downloads folder for files that browsers are still downloading, and shows a card when one finishes — click it to open the file, or drag it into any app. Only file names are read, locally.", S.WatchDownloads, v => { S.WatchDownloads = v; Save(); }, true, Glyph.Download),
            Kit.ToggleRow("Clipboard history", "Keeps the last 40 copied items in memory for the Clipboard tab. Pinned text is saved; everything else is forgotten when WinOrbit quits. Private copies (password managers) are skipped.", S.ClipboardHistory, v => { S.ClipboardHistory = v; Save(); Hub.Clipboard.Apply(); }, true, Glyph.Copy),
            Kit.Adv(Kit.Row("Forget copies after", "How long a copy stays in the history. Pinned text stays, and Windows keeps the very last copy for pasting.",
                Kit.Segmented([.. ClipHours.Select(h => h == 0 ? Lang.T("Until it quits") : h == 1 ? Lang.T("1 hour") : Lang.F($"{h} hours"))], Math.Max(0, Array.IndexOf(ClipHours, S.ClipboardHours)), i => { S.ClipboardHours = ClipHours[i]; Save(); Hub.Clipboard.Expire(); }), true, Glyph.Clock)),
            Kit.Adv(Kit.ToggleRow("Forget copies when I lock the PC", "Clears the history each time the lock screen shows. Pinned text stays.", S.ClipboardForgetOnLock, v => { S.ClipboardForgetOnLock = v; Save(); }, true, Glyph.Lock)),
            Try(("Screenshot", "screenshot"), ("Recording", "record"), ("Download", "download"), (Lang.T("Timer done"), "timer-done"), (Lang.T("Drop a file"), "shelf-drop"), (Lang.T("Drop tiles"), "shelf-tiles"), (Lang.T("Take it out"), "shelf-out"))));
        string[] sounds = ["Off", .. Ambience.Kinds];
        Children.Add(Kit.Fold(Glyph.Calendar, "Reminders and focus", "Events that are about to start, rain, and your focus time.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Event reminders", "A card ten minutes before, and when, an event you added in the island's calendar starts. With travel time on the event, the island counts down the last half hour and shows one card when it is time to leave.", S.EventReminders, v => { S.EventReminders = v; Save(); }, true, Glyph.Calendar),
            Kit.ToggleRow("Keep reminders until I answer", "An unanswered one stays on the island as a small sign, with a number when there are several. Click it to answer. For water, events, time to leave, prayers and timers that ended.", S.KeepReminders, v => { S.KeepReminders = v; Save(); Hub.Island.Reminders.Apply(); }, true, Glyph.Clock),
            Kit.ToggleRow("One Lap", "While you focus, one small dot leaves the island and goes once round the edge of the screen. It is home when the block ends. A notch marks an event that comes before then. The switch is on the island's Focus tab too.", S.OneLap, v => { S.OneLap = v; Save(); Hub.Island.Lap.Apply(); }, true, Glyph.Stopwatch),
            Kit.Row("Focus sound", "Rain, sea, fire or a deep hum while a focus block runs. It is made as it plays, so it never repeats. It steps aside when a call starts, and when it goes quiet the block is over. Pick one to hear it.",
                Kit.Segmented([.. sounds.Select(k => k == "Off" ? Lang.T("Quiet") : k)], Math.Max(0, Array.IndexOf(sounds, S.FocusSound)), i => { S.FocusSound = sounds[i]; Save(); Hub.FocusSound.Preview(sounds[i]); })),
            Kit.Adv(Kit.SliderRow("Focus sound level", "On top of the PC's volume.", 0.1, 1, S.FocusSoundLevel, v => { S.FocusSoundLevel = v; Save(); if (S.FocusSound != "Off") Hub.FocusSound.Preview(S.FocusSound); }, v => $"{v * 100:0}%")),
            Kit.Adv(Kit.ToggleRow("Rain soon", Hub.Weather.Enabled
                    ? "A card when rain or snow is likely within two hours while it's dry now, once per spell. Checks the forecast for your place about every half hour, even when no weather is on screen; each check shows in the network ledger."
                    : "Turn on Weather (with your place) in Settings › Privacy & network first. Then it checks the forecast about every half hour and shows a card when rain is likely within two hours.",
                S.RainAlerts, v => { S.RainAlerts = v; Save(); }, true, Glyph.Cloud)),
            Try((Lang.T("Event reminder"), "event"), (Lang.T("Time to leave"), "leave"), (Lang.T("Two at once"), "waiting"), (Lang.T("One Lap"), "lap"), (Lang.T("Focus done"), "focus-done"), (Lang.T("Rain soon"), "rain"))));
        Children.Add(Kit.Fold(Glyph.Shield, "Calls and privacy", "Which app is using your microphone, camera or location.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Privacy dots", "Orange while any app uses your microphone, green for the camera, blue for your location — hover to see which app. Read locally from Windows' own privacy records.", S.PrivacyDot, v => { S.PrivacyDot = v; Save(); }, true, Glyph.Shield),
            Kit.Adv(Kit.ToggleRow("Microphone pill", "During a call (or whenever an app uses your microphone) the capsule shows the app, bars that follow your voice and a mute button. Mute is Windows' own microphone mute, so it works in every app. The level is read from Windows' meter; WinOrbit never records or opens the microphone itself.", S.CallPill, v => { S.CallPill = v; Save(); }, true, GlyphMicRow)),
            Kit.Adv(Kit.ToggleRow("Quiet during calls", "While an app uses your microphone, notifications, downloads and other cards wait. One line afterwards says what there was. Also under Keep quiet in the island's right-click menu.", S.QuietInCalls, v => { S.QuietInCalls = v; Save(); }, true, Glyph.Moon)),
            Try((Lang.T("Microphone pill"), "call"))));
        var hiddenPlayers = new StackPanel();
        void ShowHiddenPlayers()
        {
            hiddenPlayers.Children.Clear();
            if (S.HiddenPlayers.Count == 0) hiddenPlayers.Children.Add(Kit.Row("Hidden apps", "To hide one, click the app's name above the song on the island's music tab.", Ui.Text(Lang.T("None"), "Text.Sub")));
            foreach (var app in S.HiddenPlayers.ToList())
                hiddenPlayers.Children.Add(Kit.Row(app, "Hidden: its music and videos don't show in WinOrbit.", Kit.Btn("Show again", () => { Hub.Media.Hide(app, false); ShowHiddenPlayers(); })));
        }
        ShowHiddenPlayers();
        Children.Add(Kit.Fold(Glyph.Music, "Music on the island", "Album colours, lyrics, moving bars and new songs.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Announce track changes", "Briefly shows the new song in the capsule.", S.PeekOnMediaChange, v => { S.PeekOnMediaChange = v; Save(); }),
            Kit.ToggleRow("Album colours", "While a song plays, the glass glows with the colours of its artwork and cross-fades when the track changes. The Album rim uses them too. Worked out on this PC from the artwork Windows already has.", S.AlbumTint, v => { S.AlbumTint = v; Save(); }, true, Glyph.Color),
            Kit.ToggleRow("The line remembers the song", "The line under a song shows how loud it was where you have heard it: thin in the verse, full in the chorus. Play it again and you see the chorus coming. Kept in memory for the last 40 songs, never saved.", S.SongRelief, v => { S.SongRelief = v; Save(); Hub.SongReliefs?.Update(); }, true, Glyph.Music),
            Kit.WideRow("Shape beside the song", "Moves with the bass, the voice and the treble, in the cover's colours. Music Mode can have it all round the edge.",
                Kit.MusicShapes(S.SoundLook, v => { S.SoundLook = v; Save(); })),
            Kit.ToggleRow("Move with the music", "The shape follows what is really playing. For that WinOrbit listens to what your speakers play, never to a microphone, and only while the shape is on screen. Nothing is recorded or kept. Off: it moves by itself.", S.AudioReactive, v => { S.AudioReactive = v; Save(); }, true, Glyph.Music),
            Kit.ToggleRow("Lyrics in the capsule", Hub.Settings.Privacy.LyricsEnabled ? "Shows the line being sung instead of the song title." : "Turn on Synced lyrics in Settings › Privacy & network first.", S.LyricsInCapsule, v => { S.LyricsInCapsule = v; Save(); }, true, Glyph.Note),
            Kit.ToggleRow("Swipe to skip tracks", "Swipe sideways on the island with two fingers on a touchpad, or tilt the mouse wheel, to go to the next or previous track.", S.SwipeToSkip, v => { S.SwipeToSkip = v; Save(); }, true, Glyph.Music),
            hiddenPlayers,
            Try((Lang.T("New song"), "song"), (Lang.T("Music Mode"), "music"))));
        Children.Add(Kit.Fold(Glyph.Tiles, "Two things at once", "What happens when a second activity or alert arrives.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Two live activities", "When two things run at once (a timer and music, a download and a call), the capsule shows the more important one and the other waits in a round bubble beside it: the album art, or a ring that empties as the timer runs. Click the bubble to open its tab. Off: the capsule shows one at a time.", S.TwoActivities, v => { S.TwoActivities = v; Save(); }, true, ""),
            Kit.Adv(Kit.ToggleRow("Side bubble for short alerts", "While the capsule shows music, a call, a timer or a download, short alerts (Caps Lock, keyboard language, \"copied\", microphone muted…) split off into a small bubble beside it instead of replacing it, then flow back in.", S.SplitAlerts, v => { S.SplitAlerts = v; Save(); }, true, Glyph.Info)),
            Try((Lang.T("Two activities"), "two"), (Lang.T("Side bubble"), "split"))));
        Children.Add(Kit.Adv(Kit.Fold(Glyph.Launch, "From your scripts and apps", "Let programs on this PC show cards and activities.", null, Kit.FoldState.Count,
            Kit.ToggleRow("Cards from your scripts and apps", @"Lets programs you run on this PC show a short card on the island — ""Build finished"", ""Backup done"" — by writing one line of JSON to the local pipe \\.\pipe\WinOrbit.Island. Only programs running as you can connect; it is never reachable from the network. Each card names the program that sent it, shows plain text only (no links or buttons), and each program gets a few cards at a time. The user guide has a one-line example. Off by default.",
                S.AppCards, v => { S.AppCards = v; Save(); }, true, Glyph.Info),
            Kit.ToggleRow("Live activities from your scripts and apps", @"Lets programs you run on this PC keep a live activity in the capsule, like the island's own timer: a backup's progress ring, a build's step, a game server's player count or a countdown. They write lines of JSON to the same local pipe (\\.\pipe\WinOrbit.Island); only programs running as you can connect, and never over the network. Looks, icons and colours come from a fixed set, everything shows the program's name, and nothing can open, run or link to anything. At most two per program and four in all; one that stops updating for ten minutes ends by itself. Nothing is saved. The user guide has examples. Off by default.",
                S.AppActivities, v => { S.AppActivities = v; Save(); }, true, ""),
            Try((Lang.T("App activity"), "activity")))));

        Children.Add(Kit.Heading("Tabs with their own setup"));
        Children.Add(DaySection());
        var exe = AgentSetup.ExePath();
        Children.Add(Kit.Adv(Kit.Fold(GlyphAgentsRow, "Coding agents", "See what your AI coding tools are doing.", "See what AI coding tools on this PC are doing — Claude Code, Codex or your own scripts — in an Agents tab on the island, with a card when one needs your OK and a short note when it's done. Off by default. WinOrbit doesn't change those tools' settings: copy the setup for each tool you use.", Kit.FoldState.First,
            Kit.ToggleRow("Coding agents", @"Adds the Agents tab and listens for the tools' updates on the local pipe \\.\pipe\WinOrbit.Island (programs running as you only; never reachable from the network). Each session shows a short title (its first request), its folder's name and a few words like ""Editing app.cs"". Nothing is saved: the list is in memory, sessions drop off after three hours of silence or when their window is closed, and turning this off clears it.",
                S.CodingAgents, v => { S.CodingAgents = v; Save(); }, false, GlyphAgentsRow),
            Kit.Row("Claude Code", Lang.T(@"Copy, then paste into %USERPROFILE%\.claude\settings.json (merge it with any hooks you already have) — or paste it into Claude Code and ask it to add these hooks. Claude never waits for WinOrbit: every hook runs in the background."),
                Kit.CopyButton(Lang.T("Copy setup"), () => AgentSetup.ClaudeCode(exe))),
            Kit.Row("Codex", @"Add this line to %USERPROFILE%\.codex\config.toml (near the top, before any [section]). Codex reports when it finishes a turn.",
                Kit.CopyButton(Lang.T("Copy line"), () => AgentSetup.Codex(exe))),
            Kit.Row("Your own tool", @"Send one line of JSON — session, state (working, needs-you, done or ended), title, text, folder — to ""WinOrbit.exe --agent <name>"". The button copies a PowerShell example.",
                Kit.CopyButton(Lang.T("Copy example"), () => AgentSetup.Own(exe))),
            Kit.Row("Preview", "The card a session shows when it needs you.", Kit.Btn("Needs you", () => Hub.Island.Demo("agent"))))));

        Children.Add(Kit.Fold("\uEC4A", "AI usage", "How much Claude Code has used, and when it resets.", "How much Claude Code has used: the current 5-hour window and when it resets, the last seven days, and today by model and project. Read from the files Claude Code already keeps on this PC, so nothing goes online and no account is needed. Off by default.", Kit.FoldState.First,
            Kit.ToggleRow("Usage tab", @"Adds a Usage tab to the island. It reads only times, model names, token counts and project folder names from %USERPROFILE%\.claude\projects (never the conversations), keeps them in memory, and follows new writes only while the tab is open.",
                S.AiUsage, v => { S.AiUsage = v; Save(); }, false, "\uEC4A"),
            Kit.Row("Preview", "Opens the Usage tab on the island.", Kit.Btn("Open Usage", () => Hub.Island.Demo("usage")))));

        Children.Add(AiChatSection());

        var access = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) };
        access.SetResourceReference(TextBlock.ForegroundProperty, "T.Text2");
        void ShowAccess()
        {
            var a = Services.WinNotifications.Access;
            access.Text = a == Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed ? Lang.T("Windows lets WinOrbit read notifications.")
                : Lang.T("Windows doesn't let apps read notifications right now. Turn on \"Notification access\" (Settings › Privacy & security › Notifications) for WinOrbit to show them.");
        }
        ShowAccess();
        var muted = new StackPanel();
        void ShowMuted()
        {
            muted.Children.Clear();
            foreach (var app in S.NotificationMuted.ToList())
                muted.Children.Add(Kit.Row(app, "Doesn't pop up on the island (still listed in the tab).", Kit.Btn("Pop up again", () => { S.NotificationMuted.Remove(app); Hub.Store.Save(); ShowMuted(); })));
        }
        ShowMuted();
        Children.Add(Kit.Fold(GlyphBellRow, "Notifications", "Your Windows notifications, on the island.", "Your Windows notifications on the island: a card with the app's logo when one arrives (click it to open the app), and a Notifications tab with everything in Windows' notification centre to open, dismiss or clear. Read on this PC through Windows' own notification access; nothing is saved or sent. Off by default.", Kit.FoldState.First,
            Kit.ToggleRow("Notifications on the island", "Pops up new notifications and adds the Notifications tab. Nothing pops up while Windows is in Do not disturb, a fullscreen game or a presentation. Right-click a notification in the tab to stop one app popping up.",
                S.Notifications, async v =>
                {
                    S.Notifications = v; Save();
                    if (v) await Island.TabChoice.AskForNotifications();
                    ShowAccess();
                }, true, ""),
            Kit.ToggleRow("Show message text", "Off: the island shows only the app's name and \"New notification\", so a message isn't on screen while you share it.",
                S.NotificationText, v => { S.NotificationText = v; Save(); }),
            access,
            muted,
            Kit.Row("Windows' own pop-ups", "Windows still shows its own banner in the corner. To see notifications only on the island, turn off \"Show notification banners\" for an app in Windows' notification settings (they stay in the notification centre, and on the island).",
                Kit.Btn("Notification settings", () => Island.IslandWindow.OpenUri("ms-settings:notifications"))),
            Kit.Row("Preview", "A sample notification card.", Kit.Btn("Notification", () => Hub.Island.Demo("notification")), false)));


        Children.Add(Kit.Fold(Glyph.Folder, "File shelf", "Park files on the island and drag them out later.", "Drop files, folders, text or links on the island to park them, then drag them out into any app. The shelf keeps paths, never copies, and remembers them after a restart. Pasted pictures and zips you make are kept in WinOrbit's own folder and deleted once they leave the shelf.", Kit.FoldState.None,
            Kit.ToggleRow("Use once", "An item leaves the shelf as soon as you drag it out somewhere. Off: items stay until you remove them.", S.ShelfUseOnce, v => { S.ShelfUseOnce = v; Save(); }, false, ""),
            Kit.ToggleRow("Send to › WinOrbit shelf", "Adds \"WinOrbit shelf\" to File Explorer's Send to menu (right-click › Show more options › Send to), so you can shelve files without dragging. It's one shortcut in your own SendTo folder; turning this off removes it.",
                S.ShelfSendTo, v => { S.ShelfSendTo = v; Save(); if (!ShelfSendTo.Apply(v) && v) Dialogs.Message("Couldn't add it", "Windows didn't let WinOrbit create the shortcut. The log has the details."); }, true, Glyph.Share)));

        var imported = Hub.Store.Data.Events.Count(e => e.Source is not null);
        Children.Add(Kit.Adv(Kit.Fold(Glyph.Calendar, "Calendar events", "Bring in events from another calendar.", "Bring in events from Outlook, Google Calendar or Apple Calendar: export the calendar as an .ics file, then import it here. It is a one-time copy onto this PC — nothing syncs and nothing goes online.", Kit.FoldState.None,
            Kit.Row("Import an .ics file", "Repeating events are filled in from 30 days ago to a year ahead. Importing the same calendar again updates its events instead of doubling them.", Kit.Btn("Import…", ImportCalendar, Glyph.Import), false),
            Kit.Row("Remove imported events", imported == 0 ? "No imported events." : (imported == 1 ? Lang.F($"{imported} imported event. Events you typed in the island stay.") : Lang.F($"{imported} imported events. Events you typed in the island stay.")),
                Kit.Btn("Remove", () =>
                {
                    if (!Dialogs.Confirm("Remove imported events?", "Every event that came from an .ics file is removed from WinOrbit. Events you typed yourself are kept, and your other calendars are not touched.", "Remove")) return;
                    Hub.Store.Data.Events.RemoveAll(e => e.Source is not null);
                    Hub.Store.SaveData();
                    Hub.Island.RefreshCalendar();
                    Rebuild();
                }, Glyph.Delete).With(b => b.IsEnabled = imported > 0)))));

        Children.Add(Kit.Heading("How it behaves"));
        Children.Add(Kit.Fold(Glyph.View, "Behaviour", "When it hides, opens and closes.", null, Kit.FoldState.None,
            Kit.ToggleRow("Hide during fullscreen apps and games", "Gets out of the way the moment a game, video or presentation goes fullscreen on the island's screen, and drops back in when it ends.", S.HideInFullscreen, v => { S.HideInFullscreen = v; Save(); }, false),
            Kit.Adv(Kit.WideRow("Keep showing over", "Fullscreen apps the island stays visible over — say, slides you time with the focus timer.", AppPicker(S.ShowOverFullscreenApps))),
            Kit.Adv(Kit.WideRow("Always hide for", "Apps the island hides for whenever they're in front on its screen, fullscreen or not — a game in a window, a video editor, a screen recorder.", AppPicker(S.HideForApps))),
            Kit.ToggleRow("Auto-hide", "Slides out of view; touch that edge of the screen to bring it back.", S.AutoHide, v => { S.AutoHide = v; Save(); }),
            Kit.ToggleRow("Make way for windows", "Stays in view on the desktop and slides away only while a window covers its place. Touch that edge of the screen to call it back for a moment.", S.MakeWay, v => { S.MakeWay = v; Save(); }),
            Kit.ToggleRow("Expand on hover", "Opens after resting the pointer on it briefly.", S.ExpandOnHover, v => { S.ExpandOnHover = v; Save(); }),
            Kit.Adv(Kit.SliderRow("Hover delay", "How long the pointer must rest before it opens, so sweeping past it doesn't open it.", 0, 1200, S.HoverDelayMs, v => { S.HoverDelayMs = (int)Math.Round(v / 20) * 20; Save(); }, v => $"{v:0} ms", true, 20)),
            Kit.Adv(Kit.SliderRow("Shrink after", "Seconds without any interaction before the open island shrinks back (2.5 s after the pointer leaves). 0 keeps it open until you click away.", 0, 30, S.AutoCollapseSeconds, v => { S.AutoCollapseSeconds = (int)v; Save(); }, v => v < 1 ? Lang.T("Never") : $"{v:0} s", true, 1))));

        Children.Add(Kit.Fold(Glyph.Keyboard, "Accessibility", "Using it with the keyboard, and less motion.", null, Kit.FoldState.None,
            Kit.Row("Keyboard", Lang.F($"{Hub.Settings.General.HotkeyIsland} opens the island and gives it keyboard focus. Tab moves between controls, Esc closes. The island never steals focus when clicked with the mouse."), Kit.Btn("Change shortcut", () => Owner?.Navigate("settings")), false),
            Kit.Row("Motion", "Reduce motion in Appearance turns off all island animation.", Kit.Btn("Appearance", () => Owner?.Navigate("appearance")))));
    }
}
