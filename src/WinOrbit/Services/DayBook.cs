using System.Globalization;
using System.Windows.Threading;
using WinOrbit.Core;
using WinOrbit.Day;

namespace WinOrbit.Services;

/// <summary>One stretch of a day's tracked time, on the wall clock. <paramref name="Length"/> is the real time, also when the clocks change.</summary>
internal sealed record DayPiece(TimeSpan From, TimeSpan To, TimeSpan Length, string Kind, DaySpan? Span = null, bool Live = false);

/// <summary>The sums behind the day line. Spans are kept in UTC, a day is always the one on the wall.</summary>
internal static class DayMath
{
    /// <summary>A finished focus block that belongs to no kind.</summary>
    internal const string Focus = "focus";
    /// <summary>The PC slept or was off for longer than this: the time ends at the last moment it was awake.</summary>
    internal static readonly TimeSpan Gap = TimeSpan.FromMinutes(10);
    /// <summary>Nobody works longer in one go; somebody forgot to press stop.</summary>
    internal static readonly TimeSpan Longest = TimeSpan.FromHours(12);
    /// <summary>Shorter than this was a wrong press.</summary>
    internal static readonly TimeSpan Shortest = TimeSpan.FromMinutes(1);
    internal const int KeepDays = 400, MostSips = 60;
    /// <summary>Tracked time that makes a day count for the streak.</summary>
    internal static readonly TimeSpan StreakTime = TimeSpan.FromMinutes(10);

    internal static string Key(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static List<DayPiece> Pieces(IEnumerable<DaySpan> spans, DayRun? run, IEnumerable<FocusSession> focus, DateTime day, DateTime utcNow, TimeZoneInfo zone)
    {
        day = day.Date;
        var from = Island.LeaveBy.Utc(day, zone);
        var to = Island.LeaveBy.Utc(day.AddDays(1), zone);
        var list = new List<DayPiece>();
        var taken = new List<(DateTime From, DateTime To)>();

        void Add(DateTime a, DateTime b, string kind, DaySpan? span, bool live)
        {
            if (a < from) a = from;
            if (b > to) b = to;
            if (b <= a) return;
            list.Add(new(Wall(a), b == to ? TimeSpan.FromHours(24) : Wall(b), b - a, kind, span, live));
        }
        TimeSpan Wall(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone).TimeOfDay;

        foreach (var s in spans)
        {
            Add(s.Start, s.End, s.Kind, s, false);
            taken.Add((s.Start, s.End));
        }
        if (run is not null)
        {
            Add(run.Start, utcNow, run.Kind, null, true);
            taken.Add((run.Start, utcNow));
        }
        // A focus block during study is study. Only what is left over stands on its own.
        foreach (var f in focus)
        {
            if (f.Label != "Focus") continue;   // a kind's own block: its time is in the spans
            var start = f.Start.Kind == DateTimeKind.Utc ? f.Start : Island.LeaveBy.Utc(f.Start, zone);
            var end = start.AddMinutes(Math.Clamp(f.Minutes, 0, 24 * 60));
            if (end <= from || start >= to) continue;
            foreach (var (a, b) in Left(start, end, taken))
                if (b - a >= Shortest) Add(a, b, Focus, null, false);
        }
        return list.OrderBy(p => p.From).ThenBy(p => p.To).ToList();
    }

    /// <summary>What remains of a stretch once the others are cut out of it.</summary>
    internal static List<(DateTime From, DateTime To)> Left(DateTime from, DateTime to, IEnumerable<(DateTime From, DateTime To)> others)
    {
        var left = new List<(DateTime, DateTime)>();
        foreach (var (a, b) in others.Where(o => o.To > from && o.From < to).OrderBy(o => o.From))
        {
            if (a > from) left.Add((from, a));
            if (b > from) from = b;
            if (from >= to) return left;
        }
        left.Add((from, to));
        return left;
    }

    internal static TimeSpan Time(IEnumerable<DayPiece> pieces, string? kind = null) =>
        pieces.Where(p => kind is null || p.Kind == kind).Aggregate(TimeSpan.Zero, (sum, p) => sum + p.Length);

    /// <summary>Days with time on them, see <see cref="Trackers.Streak"/>.</summary>
    internal static int Streak(Func<DateTime, TimeSpan> time, DateTime today) => Trackers.Streak(d => time(d) >= StreakTime, today);

    /// <summary>
    /// What a run that was going at <paramref name="run"/>.Seen has become: still going, or ended. A PC that was away
    /// (asleep, off, WinOrbit closed) counts until it went; one that was never stopped ends at the longest time.
    /// </summary>
    internal static DateTime? EndedAt(DayRun run, DateTime utcNow)
    {
        if (run.Seen - run.Start >= Longest) return run.Start + Longest;
        if (utcNow - run.Seen > Gap) return run.Seen < run.Start ? run.Start : run.Seen;
        return utcNow - run.Start >= Longest ? run.Start + Longest : null;
    }

    /// <summary>When to say it is time for some water; null when it is not wanted (off, enough for today, night).</summary>
    internal static DateTime? Thirst(DateTime now, DateTime? last, DateTime awake, int every, int count, int goal)
    {
        if (every <= 0 || goal > 0 && count >= goal) return null;
        var since = last is { } l && l > awake ? l : awake;
        var at = since.AddMinutes(every);
        if (at < now) at = now;
        return at.TimeOfDay >= TimeSpan.FromHours(7) && at.TimeOfDay < TimeSpan.FromHours(22) && at.Date == now.Date ? at : null;
    }

    /// <summary>Whether a reminder planned for <paramref name="due"/> goes off when it should: by day and not long after.</summary>
    internal static bool OnTime(DateTime due, DateTime now) => now - due < TimeSpan.FromMinutes(2) && due - now < TimeSpan.FromMinutes(2) && now.Hour is >= 7 and < 22;

    /// <summary>"0 min", "42 min", "1 h 5 min", "12 h".</summary>
    internal static string Long(TimeSpan t) => Fmt.Length((int)Math.Max(0, t.TotalMinutes));

    /// <summary>For a big number: "42m", "1h 05".</summary>
    internal static string Short(TimeSpan t)
    {
        var m = (int)Math.Max(0, t.TotalMinutes);
        return m < 60 ? $"{m}m" : $"{m / 60}h {m % 60:00}";
    }

    /// <summary>Old days go. Newest last, so a damaged file with nonsense dates is cleaned too.</summary>
    internal static bool Prune(UserData data, DateTime utcNow)
    {
        var before = utcNow.AddDays(-KeepDays);
        var gone = data.Spans.RemoveAll(s => s is null || s.End <= s.Start || s.End < before || s.Start > utcNow.AddDays(1) || string.IsNullOrWhiteSpace(s.Kind));
        var oldest = Key(before);
        foreach (var key in data.Water.Where(w => w.Value is null || w.Value.Count == 0 || string.CompareOrdinal(w.Key, oldest) < 0).Select(w => w.Key).ToList())
        {
            data.Water.Remove(key);
            gone++;
        }
        gone += data.LightDays.RemoveAll(d => string.CompareOrdinal(d, oldest) < 0);
        gone += Trackers.Prune(data.Marks, utcNow.ToLocalTime());
        return gone > 0;
    }
}

/// <summary>
/// Your day: the time you give to things, water, and whatever else you keep track of. The island, the widget and the launcher all read and change it
/// here, so they can never disagree. It joins what WinOrbit already keeps (focus blocks, tasks, the calendar) and stays in
/// data.json on this PC. One kind runs at a time. A timer ticks once a minute, only while one runs.
/// </summary>
internal sealed class DayBook
{
    private readonly Store _store;
    private readonly TimerService _timers;
    private readonly Func<DaySettings> _settings;
    private readonly DispatcherTimer _tick = new(), _drink = new();
    private bool _morning;                // the water timer waits for the next day, not for the next glass
    private DateTime _seen, _awake = DateTime.Now, _nudged, _drinkAt;
    private DateTime? _away;              // since when nobody is at the PC
    private DateTime _due;                // when the block that runs reaches its end
    private string? _timed;               // the kind that focus blocks count for
    private DateTime _blockDone;
    private bool _completed;              // the timer's next change is a block or break reaching its end
    private bool _holding;                // changes of the timer made here
    private Action? _undo;

    /// <summary>A kind started or stopped, or a minute passed while one runs. Anything else that changes raises <see cref="Store.DataChanged"/>.</summary>
    internal event Action? Changed;
    /// <summary>A kind ended without being stopped: the PC slept, WinOrbit was closed, or (true) it ran for the longest time.</summary>
    internal event Action<DaySpan, bool>? EndedAway;
    private (DaySpan Span, bool Longest)? _endedBefore;
    internal event Action? Thirsty;

    internal DayBook(Store store, TimerService timers, Func<DaySettings>? settings = null)
    {
        _store = store;
        _timers = timers;
        _settings = settings ?? (() => store.Settings.Day);
        _tick.Tick += (_, _) => Tick(DateTime.UtcNow);
        _drink.Tick += (_, _) => DrinkDue();
        _timers.Changed += OnTimer;
        _timers.Completed += BlockDone;
    }

    private UserData Data => _store.Data;
    // For tests, which cannot wait for a night.
    internal DateTime Seen { set => _seen = value; }
    internal DateTime Due { get => _due; set => _due = value; }
    internal DateTime Awake { get => _awake; set => _awake = value; }
    internal DayRun? Run => Data.Run;

    /// <summary>What you keep track of, in your order, the glass of water last.</summary>
    internal List<DayKind> Shown => Trackers.Shown(_settings());
    /// <summary>The ones that take time, in your order.</summary>
    internal List<string> KindIds => Shown.Where(k => k.Measure == Trackers.Time).Select(k => k.Id).ToList();
    internal DayKind Kind(string id) => id == Trackers.Water ? Trackers.Glass(_settings()) : _settings().Kinds.FirstOrDefault(k => k?.Id == id) ?? new DayKind { Id = id, Name = DaySettings.NameOf(id) };
    internal string Name(string id) => DaySettings.Shown(id, Kind(id).Name);
    internal int WaterGoal => Math.Clamp(_settings().WaterGoal, 1, 30);
    internal TimeSpan RunTime => Run is { } r && DateTime.UtcNow - r.Start is { } t && t > TimeSpan.Zero ? t : TimeSpan.Zero;

    /// <summary>Whether the day is used at all: the launcher offers its commands only then.</summary>
    internal bool InUse => Data.Spans.Count > 0 || Data.Water.Count > 0 || Data.Marks.Count > 0 || Run is not null || _store.Settings.Island.Modules.Contains("day") || _store.Settings.Widgets.Any(w => w.Kind is "day" or "glance" && w.Visible);

    /// <summary>At start: takes up a run that was going a moment ago, and ends one that was not.</summary>
    internal void Load() => Load(DateTime.UtcNow);

    internal void Load(DateTime utcNow)
    {
        var changed = DayMath.Prune(Data, utcNow);
        if (Run is { } run)
        {
            if (string.IsNullOrWhiteSpace(run.Kind) || run.Start > utcNow) { Data.Run = null; changed = true; }
            // Its focus block did not survive the restart, so neither does the time that went with it.
            else if (run.Timed || DayMath.EndedAt(run, utcNow) is not null)
            {
                var end = DayMath.EndedAt(run, utcNow) ?? run.Seen;
                var longest = end - run.Start >= DayMath.Longest;
                if (Close(end) is { } span && utcNow - end < TimeSpan.FromHours(24)) _endedBefore = (span, longest);
                changed = true;
            }
            else { _seen = utcNow; Arm(); }
        }
        if (changed) _store.SaveData();
        PlanWater();
    }

    /// <summary>Once the island is there: says what ended while WinOrbit was closed.</summary>
    internal void TellEnded()
    {
        if (_endedBefore is not { } e) return;
        _endedBefore = null;
        if (Run is null) EndedAway?.Invoke(e.Span, e.Longest);
    }

    // ----- time -----

    internal void Toggle(string kind) { if (Run?.Kind == kind) Stop(); else Start(kind); }

    internal void Start(string kind)
    {
        if (Run?.Kind == kind) return;
        if (_timed == kind && _timers is { Mode: TimerMode.Focus, IsActive: true, Running: false }) { _timers.Start(); return; }   // its block was paused
        EndBlock();
        Begin(kind, false);
        Raise();
    }

    /// <summary>A kind for so long: a focus block that counts for it, with everything a focus block has (its ring, One Lap, the break after).</summary>
    internal void StartFor(string kind, int minutes)
    {
        EndBlock();
        if (Run is not null) Close(EndNow());
        _timed = kind;
        _blockDone = DateTime.UtcNow;
        _holding = true;
        _timers.SetMode(TimerMode.Focus, Math.Clamp(minutes, 1, 240), remember: false);
        _holding = false;
        _timers.Start();   // OnTimer begins the kind
    }

    internal DaySpan? Stop()
    {
        var span = Run is null ? null : Close(EndNow());
        EndBlock();
        Raise();
        return span;
    }

    /// <summary>
    /// When a run that stops now really ended. A timer or a press may come before the first <see cref="Tick"/> after a night
    /// asleep, so the same rules hold here; and a block never gives more than its own length.
    /// </summary>
    private DateTime EndNow()
    {
        var now = DateTime.UtcNow;
        if (Run is not { } run) return now;
        var end = DayMath.EndedAt(new DayRun { Start = run.Start, Seen = _seen }, now) ?? now;
        return run.Timed && end > _due ? _due : end;
    }

    private void Begin(string kind, bool timed)
    {
        var now = DateTime.UtcNow;
        if (Run is not null) Close(EndNow());
        Data.Run = new DayRun { Kind = kind, Start = now, Seen = now, Timed = timed };
        _seen = now;
        _undo = null;
        Arm();
    }

    private DaySpan? Close(DateTime end)
    {
        _tick.Stop();
        if (Data.Run is not { } run) return null;
        Data.Run = null;
        if (end - run.Start < DayMath.Shortest) return null;
        var span = new DaySpan { Kind = run.Kind, Start = run.Start, End = end };
        // Paused and gone on within a minute or two is one stretch, not two.
        if (Data.Spans.LastOrDefault() is { } last && last.Kind == span.Kind && span.Start - last.End is var pause && pause >= TimeSpan.Zero && pause <= TimeSpan.FromMinutes(2))
        {
            last.End = end;
            _undo = null;   // it would undo the time just added as well
            return last;
        }
        Data.Spans.Add(span);
        return span;
    }

    /// <summary>Lets go of the focus block that counts for a kind, if there is one.</summary>
    private void EndBlock()
    {
        if (_timed is null) return;
        _timed = null;
        if (_timers.Mode != TimerMode.Focus || !_timers.IsActive) return;
        _holding = true;
        _timers.Reset();
        _holding = false;
    }

    /// <summary>The finished block is part of its kind's time, so it does not show a second time as focus.</summary>
    private void BlockDone(TimerMode mode)
    {
        _completed = true;
        if (mode is TimerMode.Focus or TimerMode.Break) _blockDone = DateTime.UtcNow;
        if (mode == TimerMode.Focus && _timed is { } kind && Data.Sessions.LastOrDefault() is { } session) session.Label = kind;
    }

    /// <summary>The focus timer runs, pauses or ends, and the kind it counts for does the same.</summary>
    private void OnTimer()
    {
        var completed = _completed;
        _completed = false;
        if (_holding || _timed is not { } kind) return;
        var focus = _timers.Mode == TimerMode.Focus;
        if (_timers.Running && focus)
        {
            if (Run is not null) return;
            if (_timers.Elapsed < TimeSpan.FromSeconds(2) && Stale) { _timed = null; return; }   // a new block, long after the last one
            Begin(kind, true);
            _due = DateTime.UtcNow + _timers.Remaining;
            Raise();
            return;
        }
        if (Run is { Timed: true }) { Close(EndNow()); Raise(); }
        // After a block its break and the next block still belong to it. A reset or another timer ends that.
        if (_timers.IsActive && focus) return;
        if (focus && !completed || _timers.Mode is TimerMode.Countdown or TimerMode.Stopwatch || Stale) _timed = null;
    }

    private bool Stale => DateTime.UtcNow - _blockDone > TimeSpan.FromMinutes(30);

    private void Arm()
    {
        if (Run is not { } run) { _tick.Stop(); return; }
        // Wake as the shown minute changes.
        var into = (DateTime.UtcNow - run.Start).TotalSeconds % 60;
        _tick.Interval = TimeSpan.FromSeconds(Math.Clamp(60.2 - into, 1, 60.2));
        _tick.Stop();
        _tick.Start();
    }

    internal void Tick(DateTime utcNow)
    {
        if (Run is not { } run) { _tick.Stop(); return; }
        if (utcNow < _seen) _seen = utcNow;   // the clock was set back
        if (run.Start > utcNow) run.Start = utcNow;
        var saved = run.Seen;
        run.Seen = _seen;
        if (DayMath.EndedAt(run, utcNow) is { } end)
        {
            var longest = end - run.Start >= DayMath.Longest;
            var span = Close(end);
            EndBlock();
            Raise();
            if (span is not null) EndedAway?.Invoke(span, longest);
            return;
        }
        _seen = utcNow;
        // The file needs the time only for a crash: every five minutes is enough.
        if (utcNow - saved >= TimeSpan.FromMinutes(5) || utcNow < saved) { run.Seen = utcNow; _store.SaveData(); } else run.Seen = saved;
        Arm();
        Changed?.Invoke();
    }

    /// <summary>WinOrbit is closing: the time up to now is kept, and goes on if it is back soon.</summary>
    internal void Close()
    {
        _drink.Stop();
        if (Run is not { } run) return;
        _tick.Stop();
        run.Seen = DateTime.UtcNow - _seen > DayMath.Gap ? _seen : DateTime.UtcNow;
        if (!_store.DataUnread) _store.SaveData();
    }

    private void Raise()
    {
        _store.SaveData();
        Changed?.Invoke();
    }

    // ----- putting it right -----

    internal bool CanUndo => _undo is not null;

    /// <summary>Something else of the day was changed, such as an event: this is how it goes back.</summary>
    internal void Changing(Action back) => _undo = back;

    internal void Undo()
    {
        if (_undo is not { } undo) return;
        _undo = null;
        undo();
        Raise();
        PlanWater();
    }

    internal void Remove(DaySpan span)
    {
        var at = Data.Spans.IndexOf(span);
        if (at < 0) return;
        Data.Spans.RemoveAt(at);
        _undo = () => Data.Spans.Insert(Math.Min(at, Data.Spans.Count), span);
        Raise();
    }

    /// <summary>Stopped sooner than you pressed it. At least a minute stays.</summary>
    internal void Shorten(DaySpan span, int minutes)
    {
        if (!Data.Spans.Contains(span)) return;
        var was = span.End;
        var end = span.End.AddMinutes(-minutes);
        span.End = end - span.Start < DayMath.Shortest ? span.Start + DayMath.Shortest : end;
        _undo = () => span.End = was;
        Raise();
    }

    internal void Change(DaySpan span, string kind)
    {
        if (!Data.Spans.Contains(span) || span.Kind == kind) return;
        var was = span.Kind;
        span.Kind = kind;
        _undo = () => span.Kind = was;
        Raise();
    }

    // ----- reading -----

    internal List<DayPiece> Pieces(DateTime day) => DayMath.Pieces(Data.Spans, Run, Data.Sessions, day, DateTime.UtcNow, TimeZoneInfo.Local);
    internal int Streak() => DayMath.Streak(d => DayMath.Time(Pieces(d)), DateTime.Today);

    // ----- the other trackers -----

    private List<DayMark> Marks(string id) => Data.Marks.TryGetValue(id, out var m) && m is not null ? m : [];

    /// <summary>Without marks there is nothing to keep, and the tracker counts as unused.</summary>
    private void Keep(string id, List<DayMark>? marks) { if (marks is { Count: > 0 }) Data.Marks[id] = marks; else Data.Marks.Remove(id); }

    internal bool Light(DateTime day) => Data.LightDays.Contains(DayMath.Key(day));

    /// <summary>A light day: half the goal is enough, and the streak goes on.</summary>
    internal void SetLight(DateTime day, bool light)
    {
        var key = DayMath.Key(day);
        if (light == Data.LightDays.Contains(key)) return;
        if (light) Data.LightDays.Add(key); else Data.LightDays.Remove(key);
        Raise();
    }

    /// <summary>Where a tracker stands on a day.</summary>
    internal TrackerState State(DayKind kind, DateTime day) => kind.Id == Trackers.Water
        ? Trackers.Counted(kind, Name(kind.Id), Sips(day).Count, Light(day))
        : kind.Measure == Trackers.Time
            ? Trackers.Timed(kind, Name(kind.Id), d => DayMath.Time(Pieces(d), kind.Id), day, Light(day), day.Date == DateTime.Today && Run?.Kind == kind.Id)
            : Trackers.Marked(kind, Name(kind.Id), Marks(kind.Id), day, Light);

    /// <summary>What a press on a tracker does. False: it needs a number first.</summary>
    internal bool Press(DayKind kind, DateTime day)
    {
        if (kind.Id == Trackers.Water) { if (day.Date == DateTime.Today) Sip(); return true; }
        switch (kind.Measure)
        {
            case Trackers.Time: if (day.Date == DateTime.Today) Toggle(kind.Id); return true;
            case Trackers.Tick: Note(kind, Trackers.On(Marks(kind.Id), day) > 0 ? -1 : 1, day); return true;
            case Trackers.Count or Trackers.Steps when Trackers.Single(kind): Note(kind, 1, day); return true;
            default: return false;
        }
    }

    /// <summary>Adds to a tracker (or takes away: a negative amount), or writes a value down.</summary>
    internal void Note(DayKind kind, double amount, DateTime day, string? note = null)
    {
        if (kind.Id == Trackers.Water) { for (var n = Math.Min(Math.Abs(amount), DayMath.MostSips); n >= 1; n--) if (amount > 0) Sip(); else Unsip(); return; }
        if (kind.Measure == Trackers.Time || amount == 0 && kind.Measure != Trackers.Number || !double.IsFinite(amount)) return;
        var had = Data.Marks.TryGetValue(kind.Id, out var was) && was is not null;
        var next = Trackers.Noted(kind.Measure, had ? was! : [], amount, day.Date + DateTime.Now.TimeOfDay, note);
        // None left to take back, or ticked already: there is nothing to undo either.
        if (kind.Measure is not (Trackers.Number or Trackers.Money) && Trackers.On(next, day) == (had ? Trackers.On(was!.Where(m => m is not null), day) : 0)) return;
        Keep(kind.Id, next);
        _undo = () => Keep(kind.Id, was);
        Raise();
    }

    /// <summary>The newest entry of a day, to take back: a value or an amount of money.</summary>
    internal DayMark? LastNote(DayKind kind, DateTime day) => Marks(kind.Id).Where(m => m.On.Date == day.Date).MaxBy(m => m.On);

    internal void Forget(DayKind kind, DayMark mark)
    {
        var was = Marks(kind.Id);
        if (!was.Contains(mark)) return;
        Keep(kind.Id, was.Where(m => m != mark).ToList());
        _undo = () => Keep(kind.Id, was);
        Raise();
    }

    /// <summary>Changes the list of trackers itself; undo brings the old one back.</summary>
    internal void Arrange(Action<DaySettings> change)
    {
        var s = _settings();
        var (kinds, water, glasses) = (s.Kinds.Where(k => k is not null).Select(k => k.Copy()).ToList(), s.Water, s.WaterGoal);
        change(s);
        // Nothing runs that cannot be seen, and nothing that has no time any more. A block may be paused, or in its break.
        bool Lasts(string id) => s.Kinds.Any(k => k is { Away: false, Measure: Trackers.Time } && k.Id == id);
        if (Run is { } run && !Lasts(run.Kind)) Stop();
        if (_timed is { } timed && !Lasts(timed)) EndBlock();
        _undo = () => { (s.Kinds, s.Water, s.WaterGoal) = (kinds, water, glasses); _store.Save(); };
        _store.Save();
        PlanWater();
        Raise();
    }

    /// <summary>Whether anything was ever kept for it.</summary>
    internal bool Used(string id) => Data.Marks.ContainsKey(id) || Data.Spans.Any(s => s.Kind == id) || Run?.Kind == id || _timed == id;

    /// <summary>Whether there is one to take back on that day. A weekly count has only what that day gave it; the steps of a whole may go on any day.</summary>
    internal bool CanTake(DayKind kind, DateTime day) => kind.Id == Trackers.Water ? day.Date == DateTime.Today && Sips(day).Count > 0
        : kind.Measure == Trackers.Steps ? State(kind, day).Level > 0
        : kind.Measure == Trackers.Count && Trackers.On(Marks(kind.Id), day) > 0;

    /// <summary>A tracker that was put away goes for good, with everything it kept.</summary>
    internal void Delete(string id)
    {
        if (Run?.Kind == id) Stop();
        if (_timed == id) EndBlock();
        _settings().Kinds.RemoveAll(k => k is null || k.Id == id);
        Data.Marks.Remove(id);
        Data.Spans.RemoveAll(s => s.Kind == id);
        _undo = null;
        _store.Save();
        Raise();
    }

    // ----- water -----

    internal IReadOnlyList<int> Sips(DateTime day) => Data.Water.TryGetValue(DayMath.Key(day), out var s) ? s : [];

    internal void Sip()
    {
        var now = DateTime.Now;
        var key = DayMath.Key(now);
        if (!Data.Water.TryGetValue(key, out var list) || list is null) Data.Water[key] = list = [];
        if (list.Count >= DayMath.MostSips) return;
        list.Add((int)now.TimeOfDay.TotalMinutes);
        Raise();
        PlanWater();
    }

    internal void Unsip()
    {
        var key = DayMath.Key(DateTime.Now);
        if (!Data.Water.TryGetValue(key, out var list) || list.Count == 0) return;
        list.RemoveAt(list.Count - 1);
        if (list.Count == 0) Data.Water.Remove(key);
        Raise();
        PlanWater();
    }

    /// <summary>No glass now: the wait for the next reminder begins anew.</summary>
    internal void SkipWater() { _nudged = DateTime.Now; PlanWater(); }

    /// <summary>One timer until the next reminder, and none when reminders are off.</summary>
    internal void PlanWater()
    {
        _drink.Stop();
        if (_settings() is not { Water: true, WaterEvery: > 0 }) return;
        var now = DateTime.Now;
        // The clock or the time zone went back.
        if (_awake > now) _awake = now;
        if (_nudged > now) _nudged = now;
        var sips = Sips(now);
        DateTime? last = sips.Count > 0 ? now.Date.AddMinutes(sips[^1]) : null;
        if (_nudged.Date == now.Date && (last is null || _nudged > last)) last = _nudged;
        var at = DayMath.Thirst(now, last, _awake, _settings().WaterEvery, sips.Count, WaterGoal);
        _morning = at is null;   // enough for today, or it is night
        var next = at ?? now.Date.AddDays(now.Hour < 7 ? 0 : 1).AddHours(7);
        _drinkAt = next;
        _drink.Interval = next - now < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : next - now;
        _drink.Start();
    }

    private void DrinkDue()
    {
        _drink.Stop();
        // A timer that was due while the PC slept goes off as it wakes, at any hour. The wait begins anew then.
        if (_morning || !DayMath.OnTime(_drinkAt, DateTime.Now)) { Woke(); return; }
        _nudged = DateTime.Now;
        Thirsty?.Invoke();
        PlanWater();
    }

    /// <summary>Names, goals or the water reminder changed in the settings.</summary>
    internal void Refresh() { PlanWater(); Changed?.Invoke(); }

    /// <summary>The screen went off or was locked, or is back. Dimming, or a moment away, does not count.</summary>
    internal void Away(bool away) => Away(away, DateTime.Now);

    internal void Away(bool away, DateTime now)
    {
        if (away) { _away ??= now; return; }
        if (_away is not { } since) return;
        _away = null;
        if (now - since >= TimeSpan.FromMinutes(5)) Woke();
    }

    /// <summary>Somebody is back at the PC: the wait for the next glass begins now, not hours ago.</summary>
    internal void Woke() { _awake = DateTime.Now; PlanWater(); }

    internal void Dispose()
    {
        _tick.Stop();
        _drink.Stop();
        _timers.Changed -= OnTimer;
        _timers.Completed -= BlockDone;
    }
}
