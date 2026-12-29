using WinOrbit.Services;

namespace WinOrbit.Core;

/// <summary>
/// How loud the voice's part of the sound was at each moment of a song, filled in as the song plays: 50 moments a second,
/// in eight bands of pitch. Pauses and jumps only leave holes. No sound can be made from it again.
/// </summary>
internal sealed class SongSound
{
    internal const int Rate = 50, Bands = 8;
    /// <summary>The edges of the bands in Hz: where singing is, above the bass and below the cymbals.</summary>
    internal static readonly double[] Edges = [300, 450, 650, 900, 1200, 1600, 2100, 2800, 3700];
    private const int Most = Rate * 60 * 12;
    private float[] _voice = [], _all = [];
    private bool[] _heard = [];

    /// <summary>How many moments have been heard.</summary>
    internal int Count { get; private set; }

    /// <param name="voice">What both speakers play alike, where singers are.</param>
    /// <param name="all">The two speakers together.</param>
    internal void Put(int moment, ReadOnlySpan<float> voice, ReadOnlySpan<float> all)
    {
        if (moment is < 0 or >= Most) return;
        if (moment >= _heard.Length)
        {
            var size = Math.Min(Most, Math.Max(moment + 1, Math.Max(Rate * 60, _heard.Length * 2)));
            Array.Resize(ref _heard, size);
            Array.Resize(ref _voice, size * Bands);
            Array.Resize(ref _all, size * Bands);
        }
        if (!_heard[moment]) { _heard[moment] = true; Count++; }
        voice[..Bands].CopyTo(_voice.AsSpan(moment * Bands));
        all[..Bands].CopyTo(_all.AsSpan(moment * Bands));
    }

    /// <summary>
    /// How much the voice comes in at each moment: the half second after it against the half second before. NaN where
    /// too little was heard. Each is judged against the 20 seconds around it and kept within limits, so that one loud
    /// entry of the band doesn't outweigh a verse.
    /// </summary>
    internal float[] Entries()
    {
        const int half = Rate / 4, apart = (int)(Rate * 0.3), around = Rate * 10;
        const float limit = 2.5f;
        int n = _heard.Length;
        var entries = new float[n];
        if (Count == 0) return entries.Select(_ => float.NaN).ToArray();
        var known = new int[n + 1];
        for (var i = 0; i < n; i++) known[i + 1] = known[i] + (_heard[i] ? 1 : 0);
        var sum = new double[n + 1];
        for (var b = 0; b < Bands; b++)
        {
            double mean = 0;
            for (var i = 0; i < n; i++) if (_heard[i]) mean += _all[i * Bands + b];
            var floor = mean / Count * 1e-3 + 1e-12;
            for (var i = 0; i < n; i++) sum[i + 1] = sum[i] + (_heard[i] ? Math.Log(_voice[i * Bands + b] + floor) : 0);
            for (var i = 0; i < n; i++) entries[i] += (float)((Level(i + apart) - Level(i - apart)) / Bands);
        }
        double Level(int at)
        {
            int from = at - half, to = at + half + 1;
            if (from < 0 || to > n) return double.NaN;
            var heard = known[to] - known[from];
            return heard < half * 8 / 5 ? double.NaN : (sum[to] - sum[from]) / heard;
        }

        var squares = new double[n + 1];
        var valid = new int[n + 1];
        for (var i = 0; i < n; i++)
        {
            var ok = !float.IsNaN(entries[i]);
            squares[i + 1] = squares[i] + (ok ? entries[i] * (double)entries[i] : 0);
            valid[i + 1] = valid[i] + (ok ? 1 : 0);
        }
        if (valid[n] == 0) return entries;
        var usual = squares[n] / valid[n];
        for (var i = 0; i < n; i++)
        {
            if (float.IsNaN(entries[i])) continue;
            int from = Math.Max(0, i - around), to = Math.Min(n, i + around + 1);
            var here = (squares[to] - squares[from]) / Math.Max(1, valid[to] - valid[from]);
            entries[i] = Math.Clamp((float)(entries[i] / Math.Sqrt(here + 0.15 * usual + 1e-9)), -limit, limit);
        }
        return entries;
    }
}

/// <summary>
/// Finds how far a song's words are from its singing. A video often has a longer beginning than the recording its lyrics
/// were timed to, so every line is off by the same few seconds. Lines start where the voice comes in, so the right shift
/// is the one that puts the most lines on such moments. Pure; <see cref="SongEar"/> does the listening.
/// </summary>
internal sealed class SongMatch
{
    /// <summary>Files are timed a little before the voice is at its full strength, and so should these be.</summary>
    internal const double Ahead = 0.3;
    /// <summary>A shift smaller than this isn't worth moving the words for.</summary>
    internal const double Small = 0.35;
    /// <summary>What a shift must score: enough for a file of the right length, and for one that may be another recording.</summary>
    internal const double Likely = 3, Certain = 4;
    /// <summary>How far ahead of every clearly different shift the best one must be.</summary>
    private const double Clear = 1.2;
    private const int FewestLines = 5;

    private readonly double[] _starts, _weights;
    private readonly double _reach, _least;
    private double? _last;

    /// <param name="reach">The largest shift to try, in seconds.</param>
    /// <param name="least"><see cref="Likely"/> or <see cref="Certain"/>.</param>
    internal SongMatch(IReadOnlyList<LyricLine> lines, double reach, double least)
    {
        var sung = lines.Where(l => l.Text.Any(char.IsLetterOrDigit)).ToList();
        _starts = sung.Select(l => l.At.TotalSeconds).ToArray();
        _weights = new double[sung.Count];
        var quiet = double.MinValue;
        for (var i = 0; i < sung.Count; i++)
        {
            // A line after a pause is easier to hear than one that follows the last at once.
            _weights[i] = Math.Clamp(0.35 + _starts[i] - quiet, 0.35, 0.7);
            quiet = _starts[i] + 0.32 * sung[i].Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        }
        (_reach, _least) = (reach, least);
    }

    /// <summary>Asked every few seconds as more is heard. Answers once two looks in a row clearly give the same shift: the seconds to show the words later.</summary>
    internal double? Look(SongSound sound)
    {
        var (shift, score, lead) = Best(sound.Entries());
        if (score < _least || lead < Clear) { _last = null; return null; }
        var agreed = _last is { } last && Math.Abs(last - shift) < 0.15;
        _last = shift;
        return agreed ? Settled(shift) : null;
    }

    internal static double Settled(double shift) => Math.Abs(shift - Ahead) < Small ? 0 : Math.Round(shift - Ahead, 2);

    /// <summary>The best shift, its score, and how much better that is than every shift that is clearly another one.</summary>
    internal (double Shift, double Score, double Lead) Best(float[] entries)
    {
        const double step = 0.04;
        var steps = (int)Math.Round(_reach / step);
        var scores = new double[steps * 2 + 1];
        var best = 0;
        for (var s = 0; s < scores.Length; s++)
        {
            var shift = (s - steps) * step;
            double total = 0, power = 0;
            var lines = 0;
            for (var i = 0; i < _starts.Length; i++)
            {
                var at = (int)((_starts[i] + shift) * SongSound.Rate);
                if (at < 0 || at >= entries.Length || float.IsNaN(entries[at])) continue;
                total += entries[at] * _weights[i];
                power += _weights[i] * _weights[i];
                lines++;
            }
            scores[s] = lines < FewestLines ? double.NegativeInfinity : total / Math.Sqrt(power) - 0.1 * Math.Abs(shift);
            if (scores[s] > scores[best]) best = s;
        }
        if (double.IsNegativeInfinity(scores[best])) return default;
        var next = double.NegativeInfinity;
        for (var s = 0; s < scores.Length; s++) if (Math.Abs(s - best) * step > 0.7) next = Math.Max(next, scores[s]);
        return ((best - steps) * step, scores[best], double.IsNegativeInfinity(next) ? 0 : scores[best] - next);
    }

    /// <summary>
    /// The lines from a moment on, with the last one (and its translation) from before it: several that all start at 0 would
    /// be taken for translations of each other.
    /// </summary>
    internal static List<LyricLine> NotBefore(IReadOnlyList<LyricLine> lines, TimeSpan start)
    {
        var from = lines.Where(l => l.At <= start).Select(l => l.At).DefaultIfEmpty(start).Max();
        return [.. lines.Where(l => l.At >= from)];
    }

    internal static List<LyricLine> Shifted(IReadOnlyList<LyricLine> lines, double seconds)
    {
        return NotBefore(lines, TimeSpan.FromSeconds(-seconds)).Select(l => new LyricLine(Moved(l.At), l.Text, l.Words?.Select(w => w with { At = Moved(w.At) }).ToList())).ToList();
        TimeSpan Moved(TimeSpan at) => at.TotalSeconds + seconds <= 0 ? TimeSpan.Zero : at + TimeSpan.FromSeconds(seconds);
    }

    /// <summary>One lyrics file by its times and its words: a translation often has the times of the original.</summary>
    internal static uint PrintWithWords(IReadOnlyList<LyricLine> lines)
    {
        var print = Print(lines);
        foreach (var line in lines)
            foreach (var c in line.Text) print = unchecked((print ^ c) * 16777619u);
        return print;
    }

    /// <summary>The same as the other one, for words without times.</summary>
    internal static uint Print(string untimed)
    {
        var print = 2166136261u;
        foreach (var c in untimed) print = unchecked((print ^ c) * 16777619u);
        return print;
    }

    /// <summary>Tells one lyrics file from another by its times, so a shift found for one is never used for the other.</summary>
    internal static uint Print(IReadOnlyList<LyricLine> lines)
    {
        var print = 2166136261u;
        foreach (var line in lines) print = unchecked((print ^ (uint)(long)line.At.TotalMilliseconds) * 16777619u);
        return print;
    }
}
