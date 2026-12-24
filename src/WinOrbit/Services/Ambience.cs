namespace WinOrbit.Services;

/// <summary>
/// Sounds to work to, made while they play: nothing is stored, looped or downloaded, so they never repeat. Stereo, one
/// noise source for each ear, so the sound is around you and not in the middle of your head.
/// </summary>
internal sealed class Ambience
{
    internal const int Rate = 48000;
    /// <summary>The names in settings and on the island.</summary>
    internal static readonly string[] Kinds = ["Rain", "Sea", "Fire", "Deep"];

    private readonly string _kind;
    private readonly Ear _left, _right;
    private readonly List<Grain> _grains = [];
    private uint _seed;
    private double _time;
    private double _flicker, _flickerTo = 1;

    internal Ambience(string kind, uint seed)
    {
        (_kind, _seed) = (kind, seed | 1);
        (_left, _right) = (new Ear(Seed()), new Ear(Seed()));
    }

    /// <summary>Fills left, right, left, right… between -1 and 1.</summary>
    internal void Fill(Span<float> stereo)
    {
        for (var i = 0; i + 1 < stereo.Length; i += 2)
        {
            _time += 1.0 / Rate;
            var (l, r) = _kind switch { "Rain" => Rain(), "Sea" => Sea(), "Fire" => Fire(), _ => Deep() };
            for (var g = _grains.Count - 1; g >= 0; g--)
            {
                var grain = _grains[g];
                var v = grain.Step();
                l += v * (1 - grain.Pan);
                r += v * grain.Pan;
                if (grain.Over) _grains.RemoveAt(g); else _grains[g] = grain;
            }
            stereo[i] = (float)Math.Tanh(l);       // two drops at once never crackle
            stereo[i + 1] = (float)Math.Tanh(r);
        }
    }

    /// <summary>A soft hiss far off, a lower wash on the roof, and single drops close by, each a tiny ringing bubble.</summary>
    private (double, double) Rain()
    {
        var gust = 1 + 0.22 * Math.Sin(_time * 0.31) + 0.13 * Math.Sin(_time * 0.83 + 1);
        if (Chance(42 * gust))
        {
            var near = Random();
            var pitch = 900 + 3600 * Random() * Random();
            _grains.Add(new Grain(pitch, pitch * 0.35, 0.003 + 0.010 * Random(), 0.012 + 0.10 * near * near * near, 0.1 + 0.8 * Random(), 0));
        }
        return (Of(_left), Of(_right));
        double Of(Ear e)
        {
            var white = e.White();
            return (e.High(e.LowA(white, 6500), 900) * 0.055 + e.LowB(white, 420) * 0.16) * gust;
        }
    }

    /// <summary>Two swells that never meet in the same way twice. A wave rises quickly, breaks, and draws back over the sand.</summary>
    private (double, double) Sea()
    {
        var near = Wave(_time / 11.3);
        var far = Wave(_time / 8.1 + 0.37) * 0.45;
        var swell = 0.16 + near + far;
        var bright = 350 + 3800 * (near + far * 0.6);       // the breaking is bright, the drawing back dull
        return (Of(_left, 1), Of(_right, 0.92));
        double Of(Ear e, double side)
        {
            var white = e.White();
            return (e.LowA(white, bright) * 0.16 + e.LowB(white, 180) * 0.42) * swell * side;
        }
    }

    internal static double Wave(double turns)
    {
        var t = turns - Math.Floor(turns);
        return t < 0.3 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.3) : Math.Pow(1 - (t - 0.3) / 0.7, 2.2);
    }

    /// <summary>A low flutter with the crackling of dry wood: little cracks that come in handfuls.</summary>
    private (double, double) Fire()
    {
        if (Chance(9)) _flickerTo = 0.6 + 0.8 * Random();
        _flicker += (_flickerTo - _flicker) * 0.0006;
        if (Chance(_flicker > 1.05 ? 26 : 5))
            _grains.Add(new Grain(1200 + 3800 * Random(), 0, 0.0008 + 0.0035 * Random(), 0.03 + 0.42 * Math.Pow(Random(), 5), 0.25 + 0.5 * Random(), Seed() | 1));
        return (Of(_left), Of(_right));
        double Of(Ear e)
        {
            var white = e.White();
            return (e.LowA(e.LowB(white, 110), 160) * 1.5 + e.High(e.LowC(white, 2400), 500) * 0.014) * _flicker;
        }
    }

    /// <summary>Brown noise: a far-off plane, or being under water. It covers voices without a hiss.</summary>
    private (double, double) Deep()
    {
        var breath = 1 + 0.06 * Math.Sin(_time * 0.21);
        return (Of(_left), Of(_right));
        double Of(Ear e) => e.High(e.LowA(e.LowB(e.White(), 70), 600), 22) * 2.3 * breath;
    }

    /// <summary>A start of its own: the numbers that follow each other here also follow each other there, one step apart.</summary>
    private uint Seed() { var s = Next() * 2654435761u; return s ^ s >> 16; }
    private uint Next() { _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5; return _seed; }
    private double Random() => Next() / (double)uint.MaxValue;
    private bool Chance(double perSecond) => Random() < perSecond / Rate;

    /// <summary>One ear's own noise and the filters it goes through (one pole each).</summary>
    private sealed class Ear(uint seed)
    {
        private uint _s = seed | 1;
        private double _a, _b, _c, _h;
        internal double White() { _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5; return _s / 2147483648.0 - 1; }
        internal double LowA(double x, double hz) => _a += (x - _a) * Share(hz);
        internal double LowB(double x, double hz) => _b += (x - _b) * Share(hz);
        internal double LowC(double x, double hz) => _c += (x - _c) * Share(hz);
        internal double High(double x, double hz) => x - (_h += (x - _h) * Share(hz));
        private static double Share(double hz) { var w = Math.Tau * hz / Rate; return w / (1 + w); }
    }

    /// <summary>A drop (a ringing that rises a little) or a crack (a scrap of noise), gone within milliseconds.</summary>
    private struct Grain(double hz, double rise, double length, double loud, double pan, uint noise)
    {
        private double _phase, _t;
        private readonly bool _crack = noise != 0;
        private uint _s = noise;
        internal readonly double Pan => pan;
        internal readonly bool Over => _t > length * 7;
        internal double Step()
        {
            _t += 1.0 / Rate;
            var fade = Math.Exp(-_t / length) * Math.Min(1, _t / 0.0004);
            _phase += Math.Tau * (hz + rise * Math.Min(1, _t / length)) / Rate;
            var v = Math.Sin(_phase);
            if (_crack) { _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5; v = v * 0.4 + (_s / 2147483648.0 - 1) * 0.6; }
            return v * fade * loud;
        }
    }
}
