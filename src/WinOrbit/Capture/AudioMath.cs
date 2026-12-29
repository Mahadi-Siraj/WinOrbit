
namespace WinOrbit.Capture;

/// <summary>The sound arithmetic of a recording, kept apart so it can be tested.</summary>
internal static class AudioMath
{
    public readonly record struct Format(int Rate, int Channels, int Bits, bool Float)
    {
        public int BlockAlign => Channels * Bits / 8;
    }

    /// <summary>Reads a WAVEFORMATEX (or WAVEFORMATEXTENSIBLE): PCM 16/24/32-bit or 32-bit float, 1–8 channels. Null for anything else.</summary>
    public static Format? ParseFormat(ReadOnlySpan<byte> wave)
    {
        if (wave.Length < 16) return null;
        var tag = BitConverter.ToUInt16(wave[0..2]);
        var channels = BitConverter.ToUInt16(wave[2..4]);
        var rate = BitConverter.ToInt32(wave[4..8]);
        var bits = BitConverter.ToUInt16(wave[14..16]);
        bool isFloat;
        if (tag == 0xFFFE)
        {
            if (wave.Length < 26) return null;
            var sub = BitConverter.ToUInt16(wave[24..26]);   // the first two bytes of the SubFormat GUID
            if (sub is not (1 or 3)) return null;
            isFloat = sub == 3;
        }
        else if (tag is 1 or 3) isFloat = tag == 3;
        else return null;
        if (channels is < 1 or > 8 || rate is < 8000 or > 384_000) return null;
        if (isFloat ? bits != 32 : bits is not (16 or 24 or 32)) return null;
        return new Format(rate, channels, bits, isFloat);
    }

    /// <summary>AAC takes 44.1 or 48 kHz: keep those, and resample anything else to 48 kHz.</summary>
    public static int OutputRate(int rate) => rate is 44_100 or 48_000 ? rate : 48_000;

    /// <summary>
    /// Converts <paramref name="frames"/> frames to 16-bit stereo. Mono plays on both sides; with more than two channels
    /// the centre (dialogue) is mixed into both sides and the rest is left out.
    /// </summary>
    public static void ToStereo16(ReadOnlySpan<byte> src, int frames, Format f, Span<short> dst)
    {
        for (var i = 0; i < frames; i++)
        {
            var (l, r) = Stereo(src, i, f);
            dst[i * 2] = ToShort(l);
            dst[i * 2 + 1] = ToShort(r);
        }
    }

    /// <summary>One frame as left and right, from -1 to 1 (louder when the centre is mixed in).</summary>
    public static (float Left, float Right) Stereo(ReadOnlySpan<byte> src, int frame, Format f)
    {
        var bytes = f.Bits / 8;
        var at = frame * f.BlockAlign;
        var l = Read(src, at, f, bytes);
        var r = f.Channels > 1 ? Read(src, at + bytes, f, bytes) : l;
        if (f.Channels <= 2) return (l, r);
        var c = Read(src, at + 2 * bytes, f, bytes) * 0.7071f;
        return (l + c, r + c);
    }

    private static float Read(ReadOnlySpan<byte> s, int at, Format f, int bytes)
    {
        if (f.Float) return BitConverter.ToSingle(s.Slice(at, 4));
        return bytes switch
        {
            2 => BitConverter.ToInt16(s.Slice(at, 2)) / 32768f,
            3 => ((s[at] << 8) | (s[at + 1] << 16) | (s[at + 2] << 24)) / 2147483648f,
            _ => BitConverter.ToInt32(s.Slice(at, 4)) / 2147483648f,
        };
    }

    private static short ToShort(float v) => (short)Math.Clamp(MathF.Round(v * 32767f), -32768f, 32767f);

    /// <summary>
    /// Where a packet that was recorded at frame <paramref name="at"/> goes when <paramref name="written"/> frames are
    /// already in the track: silence to add first (it came after a gap), or frames to drop from its start (it overlaps
    /// silence that was already written). Within <paramref name="tolerance"/> it simply follows on.
    /// </summary>
    public static (long Pad, int Skip) Place(long written, long at, int frames, long tolerance)
    {
        if (at > written + tolerance) return (at - written, 0);
        if (at < written - tolerance) return (0, (int)Math.Min(frames, written - at));
        return (0, 0);
    }

    /// <summary>Linear resampling of 16-bit stereo, carrying its position from one block to the next.</summary>
    public sealed class Resampler
    {
        private readonly double _step;
        private double _pos;
        private short _lastL, _lastR;
        private short[] _out = new short[4096];

        public Resampler(int inRate, int outRate) => _step = (double)inRate / outRate;

        /// <summary>The block at the new rate (valid until the next call).</summary>
        public Span<short> Process(ReadOnlySpan<short> input)
        {
            var n = input.Length / 2;
            var produced = 0;
            while (true)
            {
                var i0 = (int)Math.Floor(_pos);
                if (i0 + 1 >= n) break;
                var f = _pos - i0;
                short l0 = i0 < 0 ? _lastL : input[2 * i0], r0 = i0 < 0 ? _lastR : input[2 * i0 + 1];
                short l1 = input[2 * (i0 + 1)], r1 = input[2 * (i0 + 1) + 1];
                if (_out.Length < (produced + 1) * 2) Array.Resize(ref _out, _out.Length * 2);
                _out[produced * 2] = (short)Math.Round(l0 + (l1 - l0) * f);
                _out[produced * 2 + 1] = (short)Math.Round(r0 + (r1 - r0) * f);
                produced++;
                _pos += _step;
            }
            if (n > 0) { _lastL = input[2 * (n - 1)]; _lastR = input[2 * (n - 1) + 1]; _pos -= n; }
            return _out.AsSpan(0, produced * 2);
        }
    }
}
