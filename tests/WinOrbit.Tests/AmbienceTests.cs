using System.Diagnostics;
using System.IO;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

public class AmbienceTests
{
    private const int Seconds = 12;

    private static float[] Make(string kind, uint seed = 7)
    {
        var sound = new Ambience(kind, seed);
        var all = new float[Ambience.Rate * 2 * Seconds];
        for (var i = 0; i < all.Length; i += 960) sound.Fill(all.AsSpan(i, 960));
        return all;
    }

    private static double Db(IEnumerable<float> s) { double sum = 0; var n = 0; foreach (var v in s) { sum += v * v; n++; } return 10 * Math.Log10(sum / n + 1e-12); }

    /// <summary>How often the wave crosses the middle in a second: low for a rumble, high for a hiss.</summary>
    private static double Pitch(float[] s) { var c = 0; for (var i = 2; i < s.Length; i += 2) if (s[i] >= 0 != s[i - 2] >= 0) c++; return c / 2.0 / Seconds; }

    [Fact]
    public void Each_sound_is_quiet_clean_and_its_own()
    {
        var pitch = new Dictionary<string, double>();
        foreach (var kind in Ambience.Kinds)
        {
            var s = Make(kind);
            Assert.All(s, v => Assert.InRange(v, -0.9f, 0.9f));
            Assert.InRange(Db(s), -36, -20);
            Assert.InRange(s.Average(), -0.01, 0.01);                       // no push on the speaker
            double both = 0, l2 = 0, r2 = 0;
            for (var i = 0; i < s.Length; i += 2) { both += s[i] * s[i + 1]; l2 += s[i] * s[i]; r2 += s[i + 1] * s[i + 1]; }
            Assert.InRange(both / Math.Sqrt(l2 * r2), -0.4, 0.6);           // one for each ear
            pitch[kind] = Pitch(s);
            if (Environment.GetEnvironmentVariable("SOUND_REPORT") is { } folder) Report(folder, kind, s, pitch[kind]);
        }
        Assert.True(pitch["Deep"] < pitch["Sea"] && pitch["Sea"] < pitch["Rain"], string.Join(", ", pitch));
    }

    [Fact]
    public void The_sea_comes_and_goes_and_rain_stays()
    {
        static double Swing(float[] s) { var each = s.Chunk(Ambience.Rate).Select(c => Db(c)).ToList(); return each.Max() - each.Min(); }
        Assert.True(Swing(Make("Sea")) > 7);
        Assert.True(Swing(Make("Rain")) < 5);
        Assert.InRange(Swing(Make("Deep")), 0, 4);
        foreach (var t in new[] { 0.0, 0.2999, 0.3001, 0.9999 }) Assert.InRange(Ambience.Wave(t + 1e-4) - Ambience.Wave(t), -0.001, 0.001);   // no step anywhere
    }

    [Fact]
    public void It_plays_only_in_a_block_and_never_over_a_call()
    {
        Assert.Equal("Rain", FocusSound.Wanted("Rain", null, true, false, false));
        Assert.Null(FocusSound.Wanted("Rain", null, false, false, false));      // paused, a break, a countdown
        Assert.Null(FocusSound.Wanted("Rain", null, true, true, false));        // a call
        Assert.Null(FocusSound.Wanted("Rain", null, true, false, true));        // the sleep timer
        Assert.Null(FocusSound.Wanted("Off", null, true, false, false));
        Assert.Null(FocusSound.Wanted("Whales", null, true, false, false));     // a settings file from elsewhere
        Assert.Equal("Sea", FocusSound.Wanted("Off", "Sea", false, false, false));
        Assert.False(FocusSound.IsCall(["Recorder"], ["Recorder"]));             // it always has the microphone open
        Assert.True(FocusSound.IsCall(["Recorder"], ["Recorder", "Teams"]));
        Assert.False(FocusSound.IsCall(["Recorder"], []));
    }

    [Fact]
    public void It_fades_in_changes_over_and_ends_in_silence()
    {
        var mixer = new FocusSound.Mixer();
        var second = new float[Ambience.Rate * 2];
        Assert.True(mixer.Want("Deep", 0.5));
        Assert.False(mixer.Want("Deep", 0.5));          // somebody plays it already
        Assert.True(mixer.Fill(second));
        Assert.Equal(0, second[0], 2);                  // no click at the start
        var first = Db(second);
        mixer.Fill(second); mixer.Fill(second);
        Assert.True(Db(second) > first + 3);

        mixer.Want("Rain", 0.5);
        for (var i = 0; i < 5; i++) Assert.True(mixer.Fill(second));
        var c = 0; for (var i = 2; i < second.Length; i += 2) if (second[i] >= 0 != second[i - 2] >= 0) c++;
        Assert.True(c > 2000, c.ToString());             // the hiss, not the hum

        mixer.Want(null, 0.5);
        var last = second[^2];
        Assert.True(mixer.Fill(second));
        Assert.InRange(second[0] - last, -0.1, 0.1);    // no cut
        mixer.Fill(second);
        Assert.Equal(0, second[^1], 3);
        while (mixer.Fill(second)) { }
        Assert.True(mixer.Want("Fire", 1));             // the next one needs a speaker again
        for (var i = 0; i < 4; i++) { mixer.Fill(second); Assert.All(second, v => Assert.InRange(v, -1f, 1f)); }
    }

    [Fact]
    public void Turning_it_down_is_heard_at_once()
    {
        var mixer = new FocusSound.Mixer();
        var second = new float[Ambience.Rate * 2];
        mixer.Want("Deep", 1);
        for (var i = 0; i < 3; i++) mixer.Fill(second);
        var loud = Db(second);
        mixer.Want("Deep", 0.1);
        mixer.Fill(second);
        mixer.Fill(second);
        Assert.True(Db(second) < loud - 30, $"{loud:0.0} → {Db(second):0.0} dB");
    }

    private static void Report(string folder, string kind, float[] s, double pitch)
    {
        var clock = Stopwatch.StartNew();
        Make(kind);
        File.AppendAllText(Path.Combine(folder, "sound.txt"), $"{kind}: {Db(s):0.0} dB, highest {s.Max(Math.Abs):0.00}, {pitch:0} Hz, {clock.Elapsed.TotalSeconds / Seconds * 100:0.00} % of a core\n");
        using var w = new BinaryWriter(File.Create(Path.Combine(folder, kind + ".wav")));
        w.Write("RIFF"u8); w.Write(36 + s.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(192000); w.Write((short)4); w.Write((short)16); w.Write("data"u8); w.Write(s.Length * 2);
        foreach (var v in s) w.Write((short)(v * 32767));
    }
}
