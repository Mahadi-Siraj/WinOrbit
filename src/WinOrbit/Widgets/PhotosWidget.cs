using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Design;
using WinOrbit.Island;
using WinOrbit.Launcher;
using WinOrbit.Services;

namespace WinOrbit.Widgets;

/// <summary>
/// Your pictures as a small pile of prints. A click sends the top one to the back, pointing at the pile fans it out, and
/// a picture you have just added develops like instant film. Only three are ever loaded, no larger than they are shown.
/// </summary>
internal sealed class PhotosWidget : WidgetView
{
    private const int Deep = 3;
    private readonly Grid _pile = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly DispatcherTimer _resized = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly List<PhotoPrint> _prints = [];      // the top one first
    private readonly HashSet<string> _bad = new(StringComparer.OrdinalIgnoreCase), _away = new(StringComparer.OrdinalIgnoreCase);   // broken; out of reach just now
    private readonly HashSet<string> _loading = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _pictures = [];
    private string? _fresh;       // just added: it goes on top and develops
    private int _at, _round;
    private bool _missing, _over;

    public PhotosWidget(WidgetInstance i) : base(i)
    {
        Background = Brushes.Transparent;
        Children.Add(_pile);
        AllowDrop = true;
        DragOver += (_, e) => { e.Effects = Usable(e.Data).Count > 0 ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        Drop += (_, e) => { e.Handled = true; Add(Usable(e.Data)); };
        MouseEnter += (_, _) => Fan(true);
        MouseLeave += (_, _) => Fan(false);
        _timer.Tick += (_, _) => Gather();
        _resized.Tick += (_, _) => { _resized.Stop(); Clear(); Deal(); };
        SizeChanged += (_, e) =>
        {
            Lay(false);
            if (e.PreviousSize.Width > 0) { _resized.Stop(); _resized.Start(); }   // sharp again at the new size
        };
        Lay(false);
    }

    private List<string> Items => [.. Instance.Opt("items").Split('|', StringSplitOptions.RemoveEmptyEntries)];
    private string Folder => Instance.Opt("folder");
    private bool Empty => _pictures.Count == 0;
    private static readonly TimeSpan Soon = TimeSpan.FromMinutes(2);
    private string? Top => Empty ? null : _pictures[_at % _pictures.Count];

    protected override void OnStart() => Gather();

    protected override void OnStop()
    {
        _timer.Stop();
        _resized.Stop();
        _round++;
        Clear();   // nobody sees them: give the memory back
    }

    // ----------------------------------------------------------------- which pictures
    /// <summary>Looks at what there is, off this thread, and lays the pile for now.</summary>
    private async void Gather()
    {
        var now = DateTime.Now;
        _timer.Stop();
        if (!Running) return;
        _timer.Interval = now.Date.AddHours(now.Hour + 1) - now + TimeSpan.FromSeconds(1);
        _timer.Start();
        var round = ++_round;
        List<string> items = Items;
        string folder = Folder, every = Instance.Opt("every"), seen = Instance.Opt("seen");
        var (list, missing) = await Task.Run(() => Look(items, folder, now, every));
        if (round != _round || !Running) return;
        (_pictures, _missing) = (list, missing);
        _bad.ExceptWith(_away);
        _away.Clear();
        _pictures.RemoveAll(_bad.Contains);
        if (Empty && missing)
        {
            // A drive that isn't there yet: look again soon, and keep the pile's place for when it is.
            _timer.Interval = Soon;
            Deal();
            return;
        }
        var stretch = PhotoPile.Stretch(now, every);
        _ = int.TryParse(Instance.Opt("at"), NumberStyles.None, CultureInfo.InvariantCulture, out var at);
        Turn(PhotoPile.Turn(seen, at, stretch, folder.Length > 0), stretch);
        if (_fresh is not null && _pictures.FindIndex(p => p.Equals(_fresh, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i) Turn(i, stretch);
        Deal();
    }

    internal static (List<string> Pictures, bool Missing) Look(List<string> items, string folder, DateTime now, string every)
    {
        var own = items.Where(File.Exists).ToList();
        if (folder.Length == 0) return (own, own.Count == 0 && items.Count > 0);
        var found = PhotoPile.In(folder);
        if (found is null) return (own, own.Count == 0);
        // A picture's file time is known for free but may only be when it was copied, so the picture itself is asked.
        var today = every == "never" ? [] : found
            .Where(f => PhotoPile.YearsAgoToday(PhotoPile.DayInName(f.Path) ?? f.Written, now) > 0).Take(60)
            .Where(f => PhotoPile.YearsAgoToday(PhotoPile.Taken(f.Path), now) > 0)
            .Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = found.Select(f => f.Path).Concat(own).Distinct(StringComparer.OrdinalIgnoreCase);
        return (PhotoPile.Order(all, today.Contains, every == "never" ? 0 : (int)(now.Date - DateTime.UnixEpoch).TotalDays), false);
    }

    private void Turn(int at, string? stretch = null)
    {
        _at = Empty ? 0 : at % _pictures.Count;
        var (was, seen) = (Instance.Opt("at"), Instance.Opt("seen"));
        Instance.Options["at"] = _at.ToString(CultureInfo.InvariantCulture);
        if (stretch is not null) Instance.Options["seen"] = stretch;
        if (was != Instance.Opt("at") || seen != Instance.Opt("seen")) Save();
    }

    private static List<string> Usable(IDataObject data) => data.GetData(DataFormats.FileDrop) is string[] files
        ? [.. files.Where(f => Directory.Exists(f) || MusicBackdrop.IsPicture(f))] : [];

    /// <summary>Pictures join the pile, on top; a folder becomes where the pile is dealt from.</summary>
    internal void Add(List<string> what)
    {
        var pictures = what.Where(MusicBackdrop.IsPicture).ToList();
        if (what.Find(Directory.Exists) is { } folder) { Instance.Options["folder"] = folder; Instance.Options.Remove("seen"); }
        if (pictures.Count > 0)
        {
            Instance.Options["items"] = string.Join('|', pictures.Concat(Items).Distinct(StringComparer.OrdinalIgnoreCase).Take(200));
            _fresh = pictures[0];
            _bad.ExceptWith(pictures);
        }
        if (what.Count == 0) return;
        Save();
        Gather();
    }

    // ----------------------------------------------------------------- the pile
    /// <summary>Brings the prints on the desktop in line with where the pile is.</summary>
    private void Deal()
    {
        if (!Running) return;
        if (Empty)
        {
            Clear();
            var blank = new PhotoPrint("", null, _missing || _away.Count > 0 ? Lang.T("Pictures not found") : Lang.T("Drop pictures here"), 0);
            _prints.Add(blank);
            _pile.Children.Add(blank);
            Lay(false);
            Describe();
            return;
        }
        var want = Enumerable.Range(0, Math.Min(Deep, _pictures.Count)).Select(k => _pictures[(_at + k) % _pictures.Count]).ToList();
        for (var k = _prints.Count - 1; k >= 0; k--)
        {
            var p = _prints[k];
            var slot = want.IndexOf(p.Path);
            if (slot >= 0 && slot <= k) continue;
            _prints.RemoveAt(k);
            if (k == 0 && p.Path.Length > 0) Flick(p); else _pile.Children.Remove(p);
        }
        foreach (var path in want.Where(w => _prints.All(p => p.Path != w))) Load(path);
        Lay(true);
        Describe();
    }

    private async void Load(string path)
    {
        if (!_loading.Add(path)) return;
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var side = (int)Math.Ceiling(Math.Max(120, Math.Max(Across, Down)) * dpi);
        var (picture, taken, away) = await Task.Run(() =>
        {
            try { return (FileShelf.Load(path, side), PhotoPile.Taken(path), false); }
            catch (Exception ex) { return ((BitmapSource?)null, (DateTime?)null, ex is IOException or UnauthorizedAccessException); }   // broken, gone or a kind Windows can't read: the pile goes on without it
        });
        _loading.Remove(path);
        if (!Running) return;
        if (picture is null)
        {
            _bad.Add(path);
            if (away) { _away.Add(path); _timer.Interval = Soon; }   // the next look tries it again
            _pictures.RemoveAll(p => p == path);
            if (!Empty) _at %= _pictures.Count;
            Deal();
            return;
        }
        var slot = _pictures.Count == 0 ? -1 : (_pictures.IndexOf(path) - _at + _pictures.Count) % _pictures.Count;
        if (slot is < 0 or >= Deep || _prints.Any(p => p.Path == path)) return;   // the pile has moved on
        foreach (var blank in _prints.Where(p => p.Path.Length == 0).ToList()) { _prints.Remove(blank); _pile.Children.Remove(blank); }
        var print = new PhotoPrint(path, picture, Instance.Opt("caption") == "none" ? "" : PhotoPile.Caption(taken, DateTime.Now), PhotoPile.Mix(path, 7) / (double)uint.MaxValue * 2 - 1);
        _prints.Insert(Math.Min(_prints.TakeWhile(p => Slot(p) < slot).Count(), _prints.Count), print);
        _pile.Children.Add(print);
        Lay(true);
        if (path.Equals(_fresh, StringComparison.OrdinalIgnoreCase)) { _fresh = null; print.Develop(); }
        else print.Arrive();
        Describe();
    }

    private int Slot(PhotoPrint p) => _pictures.IndexOf(p.Path) is >= 0 and var i ? (i - _at + _pictures.Count) % _pictures.Count : 0;

    private void Flick(PhotoPrint p)
    {
        Panel.SetZIndex(p, 10);
        p.Leave(() => _pile.Children.Remove(p));
    }

    private void Clear()
    {
        _prints.Clear();
        _pile.Children.Clear();
    }

    private void Fan(bool over)
    {
        if (_over == over) return;
        _over = over;
        Lay(true);
    }

    /// <summary>Every print to its place: the top one nearly straight, the others peeping out left and right.</summary>
    private void Lay(bool glide)
    {
        var room = new Size(ActualWidth, ActualHeight);
        if (room.Width < 20) return;
        for (var k = 0; k < _prints.Count; k++)
        {
            var p = _prints[k];
            Panel.SetZIndex(p, Deep - k);
            p.Fit(room);
            var open = _over ? 1.45 : 1;
            var x = Spread(room.Width, p.Width, _over);
            (var lean, x) = k switch { 0 => (p.Lean * 1.6, 0.0), 1 => ((4.6 + p.Lean * 1.4) * open, x), _ => ((-5.4 + p.Lean * 1.4) * open, -x) };
            p.Go(lean, x, glide);
        }
    }

    /// <summary>How far the prints underneath lie to the side: more where the widget is wide, never out of it.</summary>
    internal static double Spread(double room, double print, bool over) =>
        Math.Max(over ? 8 : 5, Math.Min(print * (over ? 0.75 : 0.5), (room - print) / 2 - print * 0.06));

    internal void Next()
    {
        if (_pictures.Count < 2) return;
        Turn(_at + 1);
        Deal();
    }

    protected internal override void Click() { if (Empty) Choose(); else Next(); }

    private void Describe() => AutomationProperties.SetName(this, Empty
        ? _missing ? Lang.T("Photos. The pictures were not found") : Lang.T("Photos. Empty. Click to choose pictures")
        : Lang.F($"Photos. {Path.GetFileNameWithoutExtension(Top)}{(_prints.Find(p => p.Path == Top) is { Caption.Length: > 0 } t ? ", " + t.Caption : "")}. {_at + 1} of {_pictures.Count}"));

    // ----------------------------------------------------------------- the menu
    private void Choose()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Lang.T("Choose pictures"), Filter = MusicBackdrop.PictureFilter, Multiselect = true };
        if (dialog.ShowDialog() == true) Add([.. dialog.FileNames]);
    }

    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Lang.T("Choose a folder of pictures") };
        if (dialog.ShowDialog() == true) Add([dialog.FolderName]);
    }

    public override void BuildMenu(ItemCollection items)
    {
        if (Top is { } top)
        {
            if (_pictures.Count > 1) items.Add(Item("Next picture", Next));
            items.Add(Item("Open this picture", () =>
            {
                try { Process.Start(new ProcessStartInfo(top) { UseShellExecute = true }); }
                catch (Exception ex) { Dialogs.Message("Could not open the picture", ex.Message, top); }
            }));
            items.Add(Item("Show in folder", () => ResultActions.ShowInFolder(top)));
            if (Items.Contains(top, StringComparer.OrdinalIgnoreCase))
                items.Add(Item("Take off the pile (the file stays)", () =>
                {
                    Instance.Options["items"] = string.Join('|', Items.Where(p => !p.Equals(top, StringComparison.OrdinalIgnoreCase)));
                    Save();
                    Gather();
                }));
            items.Add(new Separator());
        }
        items.Add(Item("Add pictures…", Choose));
        items.Add(Item("Use a folder…", ChooseFolder, Folder.Length > 0));
        if (Folder.Length > 0) items.Add(Item("Stop using the folder", () => { Instance.Options.Remove("folder"); Save(); Gather(); }));
        items.Add(Choice("New picture", "every", (Lang.T("Every hour"), ""), (Lang.T("Every day"), "day"), (Lang.T("Only when I click"), "never")));
        items.Add(Item("Write the date under it", () => { Instance.Options["caption"] = Instance.Opt("caption") == "none" ? "" : "none"; Save(); Host?.Rebuild(); }, Instance.Opt("caption") != "none"));
    }
}

/// <summary>One print: photo paper with a wide foot, the picture, and a line of handwriting.</summary>
internal sealed class PhotoPrint : FrameworkElement
{
    private static readonly DependencyProperty RawProperty = DependencyProperty.Register("Raw", typeof(double), typeof(PhotoPrint), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    // A print is a thing on the desk, like the moon in the sky: the same paper and ink on a light and a dark theme.
    private static readonly Brush Paper = Frozen(0xFF, 0xF8, 0xF6, 0xF1), Film = Frozen(0xFF, 0x2C, 0x33, 0x31), Ink = Frozen(0xFF, 0x2E, 0x2C, 0x33);
    private static readonly Pen Plus = Rounded(Paper, 2.5);
    private static readonly Brush[] Shade = [Frozen(0x0C, 0, 0, 0), Frozen(0x12, 0, 0, 0), Frozen(0x1C, 0, 0, 0)];
    private static readonly Typeface Hand = new(new FontFamily("Ink Free, Segoe Print, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private readonly BitmapSource? _picture;
    private readonly RotateTransform _turn = new();
    private readonly TranslateTransform _move = new();
    private readonly ScaleTransform _grow = new(1, 1);
    private Size _size;
    private double _border, _foot;

    internal string Path { get; }
    internal string Caption { get; }
    /// <summary>How this print happens to lie, −1 to 1: always the same for the same picture.</summary>
    internal double Lean { get; }

    internal PhotoPrint(string path, BitmapSource? picture, string caption, double lean)
    {
        (Path, _picture, Caption, Lean) = (path, picture, caption, lean);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _grow, _turn, _move } };
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        IsHitTestVisible = false;   // the pile is one thing to click
    }

    private static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var s = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        s.Freeze();
        return s;
    }

    private static Pen Rounded(Brush brush, double width)
    {
        var p = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    internal void Fit(Size room)
    {
        var small = Math.Min(room.Width, room.Height);
        _border = Math.Clamp(small * 0.045, 5, 11);
        _foot = Caption.Length > 0 ? Math.Clamp(small * 0.15, 18, 40) : _border * 2.2;
        _size = PhotoPile.Fit(room, _picture is null ? 1 : (double)_picture.PixelWidth / _picture.PixelHeight, _border, _foot, 4);
        Width = _size.Width + 2 * _border;
        Height = _size.Height + _border + _foot;
        InvalidateVisual();
    }

    internal void Go(double lean, double x, bool glide)
    {
        if (glide && IsLoaded)
        {
            Springs.To(_turn, RotateTransform.AngleProperty, lean, 0.42, 0.72);
            Springs.To(_move, TranslateTransform.XProperty, x, 0.42, 0.8);
            return;
        }
        Springs.Stop(_turn, RotateTransform.AngleProperty);
        Springs.Stop(_move, TranslateTransform.XProperty);
        _turn.Angle = lean;
        _move.X = x;
    }

    /// <summary>Slips in at the bottom of the pile.</summary>
    internal void Arrive()
    {
        if (Motion.Still) return;
        Opacity = 0;
        Motion.To(this, OpacityProperty, 1, 260);
        _grow.ScaleX = _grow.ScaleY = 0.92;
        Springs.Scale(_grow, 1, 0.4, 0.8);
    }

    /// <summary>Flicked off the top, to the side it leans to.</summary>
    internal void Leave(Action gone)
    {
        if (Motion.Still) { gone(); return; }
        var side = Lean < 0 ? -1 : 1;
        Springs.To(_move, TranslateTransform.XProperty, side * Width * 0.62, 0.5, 1);
        Springs.To(_turn, RotateTransform.AngleProperty, side * 13, 0.5, 1);
        Motion.To(this, OpacityProperty, 0, 280, null, gone);
    }

    /// <summary>The picture comes up out of the dark film.</summary>
    internal void Develop()
    {
        if (Motion.Still) return;
        SetValue(RawProperty, 1.0);
        Motion.To(this, RawProperty, 0, 2600);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(0, 0, Width, Height);
        for (var i = 0; i < Shade.Length; i++)
        {
            var r = all;
            r.Inflate(2.4 - i * 0.8, 2.4 - i * 0.8);
            r.Offset(0, 1.2);
            dc.DrawRoundedRectangle(Shade[i], null, r, 3, 3);
        }
        dc.DrawRoundedRectangle(Paper, null, all, 2, 2);
        var at = new Rect(_border, _border, _size.Width, _size.Height);
        dc.DrawRectangle(Film, null, at);
        if (_picture is not null)
        {
            var raw = (double)GetValue(RawProperty);
            if (raw > 0) dc.PushOpacity(1 - raw);
            dc.PushClip(new RectangleGeometry(at));
            dc.DrawImage(_picture, Cover(at, _picture.PixelWidth, _picture.PixelHeight));
            dc.Pop();
            if (raw > 0) dc.Pop();
        }
        else
        {
            var c = new Point(at.X + at.Width / 2, at.Y + at.Height / 2);
            var arm = Math.Min(at.Width, at.Height) * 0.09;
            dc.DrawLine(Plus, c - new Vector(arm, 0), c + new Vector(arm, 0));
            dc.DrawLine(Plus, c - new Vector(0, arm), c + new Vector(0, arm));
        }
        if (Caption.Length == 0) return;
        var text = new FormattedText(Caption, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Hand, Math.Clamp(_foot * 0.56, 11, 22), Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = Math.Max(10, _size.Width), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center };
        dc.DrawText(text, new Point(_border, _border + _size.Height + (_foot - text.Height) / 2));
    }

    /// <summary>Where to draw a picture so that it fills <paramref name="at"/> without being stretched.</summary>
    internal static Rect Cover(Rect at, double width, double height)
    {
        var k = Math.Max(at.Width / width, at.Height / height);
        return new Rect(at.X + (at.Width - width * k) / 2, at.Y + (at.Height - height * k) / 2, width * k, height * k);
    }
}
