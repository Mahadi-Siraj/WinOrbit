using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shapes = System.Windows.Shapes;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Interop;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

internal sealed class LauncherWidget : WidgetView
{
    private readonly WrapPanel _panel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _empty = new() { Margin = new Thickness(6) };
    private List<string> Paths => Instance.Opt("items").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();

    public LauncherWidget(WidgetInstance i) : base(i)
    {
        Margin = new Thickness(Inset - 6);   // the buttons' own padding brings the icons to the common inset
        Background = Brushes.Transparent;
        Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _panel, Focusable = false });
        // Empty: a dashed drop zone that says what to do.
        var zone = new Shapes.Rectangle { RadiusX = 12, RadiusY = 12, StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 4, 3 }, SnapsToDevicePixels = true };
        zone.SetResourceReference(Shapes.Shape.StrokeProperty, "T.Text3");
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(10) };
        label.Children.Add(Ui.Icon(Glyph.Add, 16, "T.Accent").With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        label.Children.Add(WidgetLook.Caps("Drop apps here").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 3); }));
        label.Children.Add(Ui.Text(Lang.T("files and folders too, or right-click › Add shortcut…"), "Text.Caption", 11.5, null, "T.Text3").With(t => { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; }));
        _empty.Children.Add(zone); _empty.Children.Add(label);
        _empty.IsHitTestVisible = false;
        Children.Add(_empty);
        AllowDrop = true;
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) { var p = Paths; p.AddRange(files.Where(f => !p.Contains(f, StringComparer.OrdinalIgnoreCase))); Store(p); }
        };
    }

    private void Store(List<string> paths) { Instance.Options["items"] = string.Join('|', paths.Take(24)); Save(); Render(); }

    private bool IconRow => Instance.Variant == "icons";

    private void Render()
    {
        _panel.Children.Clear();
        _panel.HorizontalAlignment = IconRow ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        var paths = Paths;
        foreach (var path in paths)
        {
            var name = ShownName(path);
            var b = new Button { Margin = new Thickness(2), ToolTip = IconRow ? name : path };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.SetResourceReference(StyleProperty, "Button.Ghost");
            if (IconRow)
            {
                // The icon row, for desktop skins: each app drawn as a glyph in the text colour, no names, like the white
                // icon rows of the skins people share. A 64 px icon drawn at 26 stays sharp, also on scaled screens.
                b.Width = 46; b.Height = 46; b.Padding = new Thickness(10);
                b.Content = InkIcon(path) is { } mask ? InkGlyph(mask, 26) : Ui.Icon(Glyph.Page, 22);
            }
            else
            {
                var icon = ShellIcon(path);
                b.Width = 76; b.Padding = new Thickness(4, 8, 4, 6);
                var sp = new StackPanel();
                sp.Children.Add(icon is not null ? new Image { Source = icon, Width = 32, Height = 32 } : Ui.Icon(Glyph.Page, 26));
                sp.Children.Add(Ui.Text(name, "Text.Caption", 11).With(t => { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 5, 0, 0); }));
                b.Content = sp;
            }
            b.Click += (_, _) =>
            {
                try { Process.Start(StartOf(path)); }
                catch (Exception ex) { Dialogs.Message("Could not open item", ex.Message, path); }
            };
            var menu = new ContextMenu();
            menu.Items.Add(Item("Remove from launcher", () => { var p = Paths; p.Remove(path); Store(p); }));
            b.ContextMenu = menu;
            _panel.Children.Add(b);
        }
        _empty.Visibility = paths.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>What a pinned path is called: a file without its extension, a folder by its whole name.</summary>
    internal static string ShownName(string path)
    {
        var name = Directory.Exists(path) ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        return string.IsNullOrEmpty(name) ? path : name;
    }

    /// <summary>Started in its own folder, as Explorer does, so a script finds the files beside it.</summary>
    internal static ProcessStartInfo StartOf(string path) => new(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? "" };

    /// <summary>The icon row's glyph: the theme's text colour seen through the icon's ink mask, so it follows light and dark themes and bare text.</summary>
    private static FrameworkElement InkGlyph(ImageSource mask, double size)
    {
        var glyph = new Shapes.Rectangle { Width = size, Height = size, OpacityMask = new ImageBrush(mask) { Stretch = Stretch.Uniform } };
        glyph.SetResourceReference(Shapes.Shape.FillProperty, "T.Text");
        RenderOptions.SetBitmapScalingMode(glyph, BitmapScalingMode.HighQuality);
        return glyph;
    }

    /// <summary>A file's icon (64 px from the shell, or the 32 px one) turned into an ink mask by <see cref="Ink"/>, or null.</summary>
    private static ImageSource? InkIcon(string path)
    {
        if ((Launcher.AppIcons.ForFile(path, 64) ?? ShellIcon(path)) is not BitmapSource src) return null;
        try
        {
            var premultiplied = src.Format == PixelFormats.Pbgra32;
            var bgra = premultiplied || src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var stride = bgra.PixelWidth * 4;
            var px = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(px, stride, 0);
            Ink(px, premultiplied);
            var mask = BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, px, stride);
            mask.Freeze();
            return mask;
        }
        catch { return null; }
    }

    /// <summary>How much ink the darkest part of an icon keeps, so a dark tile still shows its outline.</summary>
    internal const double InkFloor = 0.28;

    /// <summary>
    /// Turns icon pixels (BGRA) into an ink mask in place: white, premultiplied, with the alpha saying how much ink each
    /// pixel gets. The icon's lightest colour gets full ink and its darkest <see cref="InkFloor"/>, stretched over the
    /// icon's own range, so a logo stays visible inside its tile the way a glyph would, and an icon in one flat colour
    /// becomes a solid silhouette. Transparency is kept. <paramref name="premultiplied"/> pixels are un-premultiplied first.
    /// </summary>
    internal static void Ink(byte[] bgra, bool premultiplied)
    {
        var count = bgra.Length / 4;
        var light = new double[count];
        double lo = 255, hi = 0;
        for (var i = 0; i < count; i++)
        {
            var k = i * 4;
            var a = bgra[k + 3];
            if (a == 0) continue;
            double b = bgra[k], g = bgra[k + 1], r = bgra[k + 2];
            if (premultiplied) { var s = 255.0 / a; b *= s; g *= s; r *= s; }
            light[i] = Math.Min(255, 0.114 * b + 0.587 * g + 0.299 * r);
            if (a >= 128) { lo = Math.Min(lo, light[i]); hi = Math.Max(hi, light[i]); }   // soft edges don't set the range
        }
        var range = hi - lo;
        for (var i = 0; i < count; i++)
        {
            var k = i * 4;
            var t = range < 24 ? 1 : Math.Clamp((light[i] - lo) / range, 0, 1);
            var ink = (byte)Math.Round(bgra[k + 3] * (InkFloor + (1 - InkFloor) * t));
            bgra[k] = bgra[k + 1] = bgra[k + 2] = bgra[k + 3] = ink;
        }
    }

    /// <param name="folder">Set for something that shouldn't be touched (a network drive): its icon comes from its name and from whether it is a folder.</param>
    internal static ImageSource? ShellIcon(string path, bool? folder = null)
    {
        try
        {
            var info = new Native.SHFILEINFO();
            var res = Native.SHGetFileInfo(path, folder is true ? 0x10u : folder is false ? 0x80u : 0, ref info, (uint)Marshal.SizeOf<Native.SHFILEINFO>(), Native.SHGFI_ICON | Native.SHGFI_LARGEICON | (folder is null ? 0 : Native.SHGFI_USEFILEATTRIBUTES));
            if (res == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally { Native.DestroyIcon(info.hIcon); }
        }
        catch { return null; }
    }

    protected override void OnStart() => Render();
    protected override void OnStop() { }

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Choice("Style", "variant", (Lang.T("Icons and names"), ""), (Lang.T("Icon row"), "icons")));
        items.Add(Item("Add shortcut…", () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = Lang.T("Choose an app or file to pin"), Multiselect = true, DereferenceLinks = false, Filter = Lang.T("Apps and shortcuts") + "|*.exe;*.lnk;*.url|" + Lang.T("All files") + "|*.*" };
            if (dlg.ShowDialog() == true) { var p = Paths; p.AddRange(dlg.FileNames.Where(f => !p.Contains(f, StringComparer.OrdinalIgnoreCase))); Store(p); }
        }));
        items.Add(Item("Add folder…", () =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Choose a folder to pin") };
            if (dlg.ShowDialog() == true) { var p = Paths; if (!p.Contains(dlg.FolderName)) p.Add(dlg.FolderName); Store(p); }
        }));
    }
}

// =====================================================================================
internal sealed class RecycleBinWidget : WidgetView
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(90) };
    private readonly TextBlock _value = WidgetLook.Big(46), _detail = WidgetLook.Data("");
    private readonly Button _empty;
    private readonly TextBlock? _files, _size;

    public RecycleBinWidget(WidgetInstance i) : base(i)
    {
        _empty = Ui.IconButton(Glyph.Delete, "Empty the Recycle Bin…", Empty, 30);
        _timer.Tick += (_, _) => Refresh();
        MouseEnter += (_, _) => Refresh();
        if (Instance.Variant == "label")
        {
            // The label look, for desktop skins: right-aligned spaced capitals beside the bin. Double-click opens it.
            Background = Brushes.Transparent;
            var g = Ui.Grid("*,auto");
            var lines = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(WidgetLook.Caps("Recycle bin", 13, "T.Text").With(t => t.HorizontalAlignment = HorizontalAlignment.Right));
            _files = WidgetLook.Caps("", 10, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Right; t.Margin = new Thickness(0, 4, 0, 0); });
            _size = WidgetLook.Caps("", 10, "T.Text2").With(t => { t.HorizontalAlignment = HorizontalAlignment.Right; t.Margin = new Thickness(0, 2, 0, 0); });
            lines.Children.Add(_files); lines.Children.Add(_size);
            g.Children.Add(lines);
            g.Children.Add(Ui.Icon(Glyph.Delete, 30, "T.Accent").With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(12, 0, 0, 0); }).At(0, 1));
            Children.Add(g);
            MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Island.IslandWindow.OpenUri("shell:RecycleBinFolder"); e.Handled = true; } };
            return;
        }
        // Header, a big count with its size underneath, and two small actions: the same layout at every size.
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(WidgetLook.Head("Recycle bin"));
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _value.Text = "—";
        _detail.Margin = new Thickness(1, 2, 0, 0);
        sp.Children.Add(_value); sp.Children.Add(_detail);
        Children.Add(sp.At(1, 0));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-7, 0, 0, -6) };
        actions.Children.Add(Ui.IconButton(Glyph.Folder, "Open the Recycle Bin", () => Island.IslandWindow.OpenUri("shell:RecycleBinFolder"), 30));
        actions.Children.Add(_empty);
        Children.Add(actions.At(2, 0));
    }

    private void Refresh()
    {
        var info = new Native.SHQUERYRBINFO { cbSize = Marshal.SizeOf<Native.SHQUERYRBINFO>() };
        if (Native.SHQueryRecycleBin(null, ref info) != 0)
        {
            _value.Text = "—"; _detail.Text = Lang.T("Unavailable");
            if (_files is not null && _size is not null) { WidgetLook.SetCaps(_files, "Unavailable"); WidgetLook.SetCaps(_size, ""); }
            return;
        }
        var (count, detail) = Describe(info.i64NumItems, info.i64Size);
        _value.Text = count; _detail.Text = detail;
        if (_files is not null && _size is not null)
        {
            var (files, size) = LabelLines(info.i64NumItems, info.i64Size);
            WidgetLook.SetCaps(_files, files); WidgetLook.SetCaps(_size, size);
        }
        _empty.IsEnabled = info.i64NumItems > 0;
        _empty.Opacity = info.i64NumItems > 0 ? 1 : 0.4;
    }

    /// <summary>The big figure and the line under it: "11" and "items · 674.5 MB", or "0" and "all clear".</summary>
    internal static (string Count, string Detail) Describe(long items, long bytes) =>
        items <= 0 ? ("0", Lang.T("all clear")) : (items.ToString("N0", CultureInfo.CurrentCulture), $"{(items == 1 ? Lang.T("item") : Lang.T("items"))} · {Fmt.Size(bytes)}");

    /// <summary>The label look's two lines: "Files 11" and "Size 674.5 MB" ("Size 0 B" when empty).</summary>
    internal static (string Files, string Size) LabelLines(long items, long bytes) =>
        (Lang.F($"Files {Math.Max(0, items).ToString("N0", CultureInfo.CurrentCulture)}"), Lang.F($"Size {(items <= 0 ? "0 B" : Fmt.Size(bytes))}"));

    public override void BuildMenu(ItemCollection items)
    {
        items.Add(Choice("Style", "variant", (Lang.T("Count and actions"), ""), (Lang.T("Label"), "label")));
        items.Add(Item("Open the Recycle Bin", () => Island.IslandWindow.OpenUri("shell:RecycleBinFolder")));
        items.Add(Item("Empty the Recycle Bin…", Empty));
    }

    private void Empty()
    {
        if (!Dialogs.Confirm("Empty the Recycle Bin?", "Everything in the Recycle Bin will be permanently deleted. This cannot be undone.", "Empty")) return;
        Native.SHEmptyRecycleBin(IntPtr.Zero, null, Native.SHERB_NOCONFIRMATION);
        Refresh();
    }

    protected override void OnStart() { Refresh(); _timer.Start(); }
    protected override void OnStop() => _timer.Stop();
}
