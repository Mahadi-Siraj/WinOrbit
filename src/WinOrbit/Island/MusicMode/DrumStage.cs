using System.Windows;
using System.Windows.Media;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// Drum: the song is written round a heavy wheel that turns one word further each time and clicks into place. A word is
/// hollow until it is sung, and one with a picture of its own shows it. Only two colours.
/// </summary>
internal sealed class DrumStage : LyricStage
{
    private const double Step = 38, Turn = 0.46, Lead = 0.15, Between = Step / 4, Trail = 0.07;
    private const int Marks = 24;   // a whole number of words' worth, so a long mark stays a long one

    private WordBeat[] _beats = [];
    private readonly Dictionary<int, Slot> _slots = [];
    private readonly List<int> _old = [];
    private readonly ContainerVisual _wheel = new(), _words = new(), _echoes = new();
    private readonly (DrawingVisual Mark, TranslateTransform At, ScaleTransform Flat)[] _marks = new (DrawingVisual, TranslateTransform, ScaleTransform)[Marks];
    private TranslateTransform _left = new(), _right = new();
    private bool _built;

    protected override bool Counts => false;   // the next word is there, waiting

    protected override void Load() => _beats = WordBeat.Plan(Lines);
    internal override void Relayout() { _slots.Clear(); _words.Children.Clear(); _echoes.Children.Clear(); _wheel.Children.Clear(); Visuals.Clear(); _built = false; }

    private double Radius => ActualHeight * 0.33;
    private Point Middle => new(ActualWidth / 2, ActualHeight * 0.54);

    /// <summary>
    /// Which word faces us at a moment, with the turn to the next one on the way. Turns that overlap add up, so words sung
    /// quickly spin the wheel instead of making it jump.
    /// </summary>
    internal static double Facing(WordBeat[] beats, double at, double turn)
    {
        var now = WordBeat.Current(beats, at + Lead);
        var first = Math.Max(0, now - 3);
        var facing = first - 1.0;
        for (var i = first; i <= now; i++) facing += turn <= 0 ? 1 : Swing.Settle((at + Lead - beats[i].At) / turn, 1.1);
        return facing;
    }

    /// <summary>What is left to see of something at an angle on the wheel, in degrees: 1 facing us, 0 at the rim.</summary>
    internal static double Flat(double angle) => Math.Abs(angle) >= 90 ? 0 : Math.Cos(angle * Math.PI / 180);

    protected override void Draw(double at)
    {
        if (_beats.Length == 0) { if (_built) Relayout(); return; }
        if (!_built) Build();
        _echoes.Opacity = 1;
        var now = WordBeat.Current(_beats, at + Lead);
        for (var i = Math.Max(0, now - 1); i <= Math.Min(_beats.Length - 1, now + 1); i++) Phase(at, _beats[i].At - Lead, Turn + Trail);   // until the copies have caught up too
        var turn = Still ? 0 : Turn;
        var facing = Facing(_beats, at, turn);

        int first = Math.Max(0, now - 3), last = Math.Min(_beats.Length - 1, now + 3);
        _old.Clear();
        foreach (var k in _slots.Keys) if (k < first || k > last) _old.Add(k);
        foreach (var k in _old) if (_slots.Remove(k, out var gone)) { _words.Children.Remove(gone.Root); foreach (var e in gone.Echo) _echoes.Children.Remove(e.Root); }
        for (var i = first; i <= last; i++)
            if (!_slots.ContainsKey(i))
            {
                var slot = _slots[i] = new Slot(this, _beats[i].Text);
                _words.Children.Add(slot.Root);
                foreach (var e in slot.Echo) _echoes.Children.Add(e.Root);
            }

        double late = Facing(_beats, at - Trail / 2, turn), later = Facing(_beats, at - Trail, turn);
        foreach (var (i, slot) in _slots)
        {
            slot.Face.Put(this, (i - facing) * Step, 1);
            var sung = Phase(at, _beats[i].At - 0.05, 0.14);
            slot.Fill(sung, Swing.Settle(Phase(at, _beats[i].At + 0.05, 0.6), 1.3));
            if (slot.Echo.Length == 0) continue;
            // Only while it turns: what it leaves behind catches up as it stops.
            slot.Echo[0].Put(this, (i - late) * Step, 0.3 * Math.Min(1, Math.Abs(facing - late) * 6));
            slot.Echo[1].Put(this, (i - later) * Step, 0.16 * Math.Min(1, Math.Abs(facing - later) * 4));
        }

        // The marks along both rims go round with it.
        var turned = facing * Step;
        for (var k = 0; k < Marks; k++)
        {
            var angle = Around(k * Between - turned, Marks * Between);
            var flat = Flat(angle);
            _marks[k].Mark.Opacity = flat * 0.75;
            if (flat <= 0) continue;
            _marks[k].At.Y = Middle.Y + Radius * Math.Sin(angle * Math.PI / 180);
            _marks[k].Flat.ScaleY = flat;
        }

        // The two pointers are knocked aside by every click.
        var knock = now < 0 ? 0 : Swing.Shake(Phase(at, _beats[now].At - Lead, 0.5), 1.4) * 16 * Unit;
        (_left.X, _right.X) = (-knock, knock);

        // With nothing to sing it stands back; a new word turns it up again.
        var rest = now < 0 || _beats[now].Rises ? 0 : Phase(at, _beats[now].Leaves, 0.6);
        var back = now + 1 < _beats.Length ? Phase(at, _beats[now + 1].Shown, 0.4) : 0;
        _wheel.Opacity = now < 0 ? back : Mix(1, now + 1 < _beats.Length ? 0.25 : 0, rest * (1 - back));
    }

    /// <summary>An angle as the nearest way round a circle of <paramref name="whole"/>: from minus half of it to half.</summary>
    internal static double Around(double angle, double whole)
    {
        angle %= whole;
        return angle > whole / 2 ? angle - whole : angle < -whole / 2 ? angle + whole : angle;
    }

    internal override IEnumerable<(ContainerVisual Word, double Width, double Height)> Loose()
    {
        _echoes.Opacity = 0;   // a copy must not stay behind on the wheel; drawing shows them again
        return _slots.Values.Where(s => s.Root.Opacity > 0.3).Select(s => (s.Root, s.Width, s.Tall));
    }

    private void Build()
    {
        _built = true;
        (_left, _right) = (new(), new());   // transforms that live on would keep every pointer they ever moved
        double u = Unit, side = ActualWidth * 0.36, r = Radius;
        var ink = SceneStage.Ink(Accent);
        Brush solid = new SolidColorBrush(ink).Frozen();

        // The wheel's face, lighter where it turns towards us.
        var face = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (at, a) in new (double, byte)[] { (0, 0), (0.28, 12), (0.5, 34), (0.72, 12), (1, 0) }) face.GradientStops.Add(new GradientStop(ink with { A = a }, at));
        var body = new DrawingVisual();
        using (var dc = body.RenderOpen())
        {
            // Two colours only, whatever is behind: black, and the cover's.
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(214, 0, 0, 0)).Frozen(), null, new Rect(0, 0, ActualWidth, ActualHeight));
            dc.DrawRectangle(face.Frozen(), null, new Rect(Middle.X - side, Middle.Y - r, side * 2, r * 2));
        }
        _wheel.Children.Add(body);

        var pen = new Pen(solid, 2.6 * u) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }.Frozen();
        for (var k = 0; k < Marks; k++)
        {
            var length = (k % 4 == 0 ? 30 : 14) * u;
            var mark = new DrawingVisual();
            using (var dc = mark.RenderOpen())
            {
                dc.DrawLine(pen, new Point(-side, 0), new Point(-side + length, 0));
                dc.DrawLine(pen, new Point(side - length, 0), new Point(side, 0));
            }
            TranslateTransform at = new(Middle.X, 0);
            ScaleTransform flat = new();
            mark.Transform = new TransformGroup { Children = { flat, at } };
            _marks[k] = (mark, at, flat);
            _wheel.Children.Add(mark);
        }
        foreach (var way in new[] { -1, 1 })
        {
            var pointer = new DrawingVisual();
            var tip = new StreamGeometry();
            using (var g = tip.Open())
            {
                g.BeginFigure(new Point(Middle.X + way * (side + 12 * u), Middle.Y), true, true);
                g.PolyLineTo([new Point(Middle.X + way * (side + 40 * u), Middle.Y - 17 * u), new Point(Middle.X + way * (side + 40 * u), Middle.Y + 17 * u)], true, true);
            }
            using (var dc = pointer.RenderOpen()) dc.DrawGeometry(solid, null, tip.Frozen());
            pointer.Transform = way < 0 ? _left : _right;
            _wheel.Children.Add(pointer);
        }
        _wheel.Children.Add(_echoes);
        _wheel.Children.Add(_words);
        Visuals.Add(_wheel);
    }

    /// <summary>Something lying on the wheel: placed and flattened by its angle alone.</summary>
    private sealed class Lying
    {
        internal readonly ContainerVisual Root = new();
        private readonly ScaleTransform _size = new();
        private readonly TranslateTransform _at = new();
        internal Lying() => Root.Transform = new TransformGroup { Children = { _size, _at } };

        internal void Put(DrumStage stage, double angle, double opacity)
        {
            var flat = Flat(angle);
            Root.Opacity = opacity * flat * Mix(1, 0.7, Math.Min(1, Math.Abs(angle) / Step));
            if (Root.Opacity <= 0) return;
            var size = Mix(1, 0.5, Math.Min(1, Math.Abs(angle) / Step));
            (_size.ScaleX, _size.ScaleY) = (size, size * flat);
            (_at.X, _at.Y) = (stage.Middle.X, stage.Middle.Y + stage.Radius * Math.Sin(angle * Math.PI / 180));
        }
    }

    /// <summary>One word on the wheel: hollow and filled, with its picture and the two copies that trail behind it.</summary>
    private sealed class Slot
    {
        internal readonly Lying Face = new();
        internal ContainerVisual Root => Face.Root;
        internal readonly Lying[] Echo;
        internal readonly double Width, Tall;
        private readonly DrawingVisual _hollow = new(), _filled = new();
        private readonly DrawingVisual? _picture;
        private readonly ScaleTransform _pop = new();
        private readonly TranslateTransform _aside = new();   // the word makes room as its picture appears
        private readonly double _room;

        internal Slot(DrumStage stage, string text)
        {
            double full = Math.Min(stage.ActualHeight * 0.235, stage.ActualWidth * 0.15), room = stage.ActualWidth * 0.62;
            var icon = WordPicture.For(text);
            var beside = icon is null ? 0 : 0.92;   // the picture and the gap before it, in letter heights
            var word = new StageWord(text, stage.Family, FontWeights.ExtraBold, full, stage.Dpi, -0.045);
            if (word.Width + beside * full > room) word = new StageWord(text, stage.Family, FontWeights.ExtraBold, BigWordStage.Fit(word.Width + beside * full, full, room), stage.Dpi, -0.045);
            var size = word.Size;
            (Width, Tall) = (word.Width + beside * size, Tall(word));

            Brush ink = new SolidColorBrush(SceneStage.Ink(stage.Accent)).Frozen();
            _room = (RightToLeft(text) ? 1 : -1) * beside * size / 2;
            var shape = word.Shape();
            using (var dc = _hollow.RenderOpen()) dc.DrawGeometry(null, new Pen(ink, Math.Max(1.2, size * 0.02)) { LineJoin = PenLineJoin.Round }.Frozen(), shape);
            using (var dc = _filled.RenderOpen()) word.Draw(dc, ink);
            _hollow.Transform = _filled.Transform = _aside;
            Root.Children.Add(_hollow);
            Root.Children.Add(_filled);

            if (icon is not null)
            {
                _picture = new DrawingVisual();
                var scale = size * 0.68 / 24;
                using (var dc = _picture.RenderOpen())
                {
                    dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, -12 * scale, -12 * scale).Frozen());
                    dc.DrawGeometry(null, new Pen(ink, 2.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }.Frozen(), icon);
                    dc.Pop();
                }
                var side = RightToLeft(text) ? -1 : 1;
                _picture.Transform = new TransformGroup { Children = { _pop, new TranslateTransform(side * (Width / 2 - size * 0.34), 0).Frozen() } };
                Root.Children.Add(_picture);
            }

            Echo = stage.Lite || stage.Still ? [] : [new Lying(), new Lying()];
            foreach (var e in Echo)
            {
                var copy = new DrawingVisual { Transform = _aside };
                using (var dc = copy.RenderOpen()) word.Draw(dc, ink);
                e.Root.Children.Add(copy);
            }
        }

        internal void Fill(double sung, double pop)
        {
            _filled.Opacity = sung;
            _hollow.Opacity = 1 - sung;
            if (_picture is null) return;
            _aside.X = _room * Math.Min(1, pop);
            _picture.Opacity = Math.Min(1, pop * 3);
            _pop.ScaleX = _pop.ScaleY = Math.Max(0.001, pop);
        }
    }
}

/// <summary>The small line picture that belongs to a word, for the words that have an obvious one. Unit tested.</summary>
internal static class WordPicture
{
    private const string
        Heart = "M12,20.2 C4.2,14.6 3,11.4 3,8.8 A4.6,4.6 0 0 1 12,7.2 A4.6,4.6 0 0 1 21,8.8 C21,11.4 19.8,14.6 12,20.2 Z",
        Star = "M12,3 L14.6,9 L21,9.6 L16.2,13.9 L17.6,20.4 L12,17 L6.4,20.4 L7.8,13.9 L3,9.6 L9.4,9 Z",
        Eye = "M2.4,12 C5.4,7 8.6,5.4 12,5.4 C15.4,5.4 18.6,7 21.6,12 C18.6,17 15.4,18.6 12,18.6 C8.6,18.6 5.4,17 2.4,12 Z M12,9 A3,3 0 1 1 11.99,9 Z",
        House = "M3.4,11.4 L12,3.8 L20.6,11.4 M5.8,9.6 L5.8,20 L18.2,20 L18.2,9.6 M10,20 L10,14.4 L14,14.4 L14,20",
        Flame = "M12,2.8 C12.6,6.6 18.4,9 18.4,14.6 A6.4,6.4 0 0 1 5.6,14.6 C5.6,11.8 7.2,10.4 8,8.6 C9,9.6 9.4,10.4 9.6,11.4 C11.2,9.4 12,6.4 12,2.8 Z",
        Waves = "M2.6,8 C5,5.6 7,5.6 9.4,8 C11.8,10.4 13.8,10.4 16.2,8 C18,6.2 19.6,5.8 21.4,7 M2.6,15.6 C5,13.2 7,13.2 9.4,15.6 C11.8,18 13.8,18 16.2,15.6 C18,13.8 19.6,13.4 21.4,14.6",
        Phone = "M8,2.8 L16,2.8 A1.8,1.8 0 0 1 17.8,4.6 L17.8,19.4 A1.8,1.8 0 0 1 16,21.2 L8,21.2 A1.8,1.8 0 0 1 6.2,19.4 L6.2,4.6 A1.8,1.8 0 0 1 8,2.8 Z M10.6,18 L13.4,18",
        Note = "M9,17.6 L9,5.4 L19,3.6 L19,15.8 M9,17.6 A2.7,2.7 0 1 1 8.99,17.5 Z M19,15.8 A2.7,2.7 0 1 1 18.99,15.7 Z",
        Road = "M8.6,3.6 L3.6,20.4 M15.4,3.6 L20.4,20.4 M12,4 L12,6.8 M12,10.4 L12,13.6 M12,17.2 L12,20.4",
        City = "M3.4,20.4 L3.4,10 L9,10 L9,20.4 M9,20.4 L9,4 L15,4 L15,20.4 M15,20.4 L15,8.6 L20.6,8.6 L20.6,20.4 Z M12,7.6 L12,7.7 M12,11.6 L12,11.7 M12,15.6 L12,15.7",
        Key = "M8,8 A4,4 0 1 1 7.99,8 Z M11.6,12 L21,12 M17,12 L17,15.4 M20.4,12 L20.4,14.6",
        Crown = "M3.6,18.8 L20.4,18.8 L21,7.4 L16,11.4 L12,4.8 L8,11.4 L3,7.4 Z";

    internal static readonly (string Path, string[] Words)[] Known =
    [
        (Heart, ["love", "loved", "lover", "loves", "loving", "heart", "hearts", "kiss"]),
        (Star, ["star", "stars", "starlight", "wish", "famous"]),
        (Eye, ["eye", "eyes", "see", "look", "looking", "watch", "watching"]),
        (House, ["home", "house"]),
        (Flame, ["fire", "burn", "burning", "flame", "flames", "hot"]),
        (Waves, ["sea", "ocean", "water", "wave", "waves", "river"]),
        (Phone, ["phone", "call", "calling", "text"]),
        (Note, ["music", "song", "songs", "sing", "singing", "melody", "radio"]),
        (Road, ["road", "roads", "highway", "drive", "driving", "street", "streets"]),
        (City, ["city", "cities", "town", "downtown"]),
        (Key, ["key", "keys", "unlock"]),
        (Crown, ["king", "queen", "crown"]),
        (LineIcons.Moon, ["night", "nights", "tonight", "midnight", "moon", "moonlight"]),
        (LineIcons.Sun, ["sun", "sunlight", "sunshine", "summer", "shine", "day", "days"]),
        (LineIcons.Sunset, ["sunset", "sunrise", "morning", "horizon", "golden"]),
        (LineIcons.Rain, ["rain", "raining", "tears", "cry", "crying"]),
        (LineIcons.Snow, ["snow", "winter", "cold"]),
        (LineIcons.Cloud, ["cloud", "clouds", "sky", "heaven"]),
        (LineIcons.Bolt, ["lightning", "electric", "power", "energy"]),
        (LineIcons.Clock, ["time", "clock", "hour", "hours", "minute", "minutes", "late", "ready"]),
        (LineIcons.Airplane, ["fly", "flying", "plane", "away"]),
        (LineIcons.Leaf, ["leaf", "leaves", "green", "garden"]),
        (LineIcons.Cup, ["coffee", "tea"]),
        (LineIcons.Mic, ["voice", "talk", "talking", "speak"]),
    ];
    private static readonly Dictionary<string, Geometry> Drawn = [];

    /// <summary>The path of the first word that has a picture, or null.</summary>
    internal static string? Path(string text)
    {
        foreach (var part in text.Split([' ', '-', '—'], StringSplitOptions.RemoveEmptyEntries))
        {
            var word = new string([.. part.Where(char.IsLetter)]);
            foreach (var (path, words) in Known) if (words.Contains(word, StringComparer.OrdinalIgnoreCase)) return path;
        }
        return null;
    }

    internal static Geometry? For(string text)
    {
        if (Path(text) is not { } path) return null;
        if (Drawn.TryGetValue(path, out var known)) return known;
        var drawn = Geometry.Parse(path);
        drawn.Freeze();
        return Drawn[path] = drawn;
    }
}
