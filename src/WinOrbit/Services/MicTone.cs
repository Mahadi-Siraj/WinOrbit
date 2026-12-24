using System.IO;
using System.Media;
using WinOrbit.Core;

namespace WinOrbit.Services;

/// <summary>
/// Two soft notes that say what the microphone shortcut did while no island can show it (a full-screen game, or the
/// island is open or off): down for muted, up for on, and the low note twice when nothing changed. Made here, not a file.
/// </summary>
internal static class MicTone
{
    private const int Rate = 22050;
    private const double Low = 440, High = 660, Note = 0.09;
    private static SoundPlayer? _player;

    internal static void Play(bool? off)
    {
        try
        {
            _player?.Dispose();
            _player = new SoundPlayer(new MemoryStream(Wave(off)));
            _player.Play();
        }
        catch (Exception ex) { Log.WarnOnce("Microphone tone", ex); }
    }

    internal static byte[] Wave(bool? off)
    {
        double[] notes = off switch { true => [High, Low], false => [Low, High], null => [Low, Low] };
        var each = (int)(Rate * Note);
        var size = notes.Length * each * 2;
        using var stream = new MemoryStream(44 + size);
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8); w.Write(36 + size); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(size);
        foreach (var note in notes)
            for (var i = 0; i < each; i++)
            {
                var t = (double)i / each;
                var swell = Math.Min(1, t * 12) * Math.Pow(1 - t, 1.5);   // no click at either end
                w.Write((short)(Math.Sin(i * note * Math.Tau / Rate) * swell * 0.22 * short.MaxValue));
            }
        return stream.ToArray();
    }
}
