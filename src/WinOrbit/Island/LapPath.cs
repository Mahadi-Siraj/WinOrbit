using System.Windows;
using WinOrbit.Core;
using WinOrbit.Interop;
using WinOrbit.Design;

namespace WinOrbit.Island;

/// <summary>
/// The way of One Lap's dot, in screen pixels: from the middle of the closed island to the edge of the screen, once round it
/// clockwise, and back into the island. A place on it is the distance gone, 0 to <see cref="Round"/>.
/// </summary>
/// <param name="Track">Where the middle of the dot runs: the screen, less half a dot.</param>
/// <param name="Home">The island's place on the track, clockwise from the top left corner.</param>
/// <param name="Clear">How far along the edge the dot is clear of the island. The lap itself is between two of these.</param>
/// <param name="Near">How far along the edge the island may reach when it is open.</param>
/// <param name="Inset">How far in from the track the island's middle is.</param>
internal readonly record struct LapPath(Int32Rect Track, string Edge, int Home, int Clear, int Near, double Inset)
{
    /// <summary>The dot with its dark rim, and its tail (at 100 %).</summary>
    internal const double Dot = 8, Tail = 24;
    /// <summary>Seconds: out of the island, back into it, and slowing down when the timer is paused.</summary>
    internal const double Launch = 0.5, Return = 0.6, Stop = 0.4;
    /// <summary>Faster than this (pixels a second) it follows the screen's frames. Only a preview or a minute-long session is.</summary>
    internal const double Smooth = 60;

    internal double Round => 2.0 * (Track.Width + Track.Height);

    /// <param name="offset">The island's own place: along its edge from the middle, and away from the edge.</param>
    /// <param name="island">The closed island at its narrowest, before <paramref name="size"/> makes all of it larger or smaller.</param>
    internal static LapPath For(string edge, (double Along, double Away) offset, bool flush, Size island, double size, Native.RECT bounds, Native.RECT work, double scale)
    {
        var margin = (int)Math.Round((Dot / 2 + 1) * scale);
        var track = new Int32Rect(bounds.Left + margin, bounds.Top + margin, Math.Max(1, bounds.Width - 2 * margin), Math.Max(1, bounds.Height - 2 * margin));
        var side = edge is "Left" or "Right";
        var limit = IslandWindow.AlongLimit(edge, bounds, scale);
        var along = Math.Clamp(Math.Clamp(offset.Along, -limit, limit) * scale + (side ? track.Height : track.Width) / 2.0, 0, side ? track.Height : track.Width);
        int w = track.Width, h = track.Height;
        var home = (int)Math.Round(edge switch
        {
            "Bottom" => w + h + (w - along),
            "Left" => 2 * w + h + (h - along),
            "Right" => w + along,
            _ => along
        });
        // The taskbar's depth, on the edges where the island keeps clear of it.
        var bar = edge switch { "Bottom" => bounds.Bottom - work.Bottom, "Left" => work.Left - bounds.Left, "Right" => bounds.Right - work.Right, _ => 0 };
        var inset = bar + ((flush ? 0 : Math.Clamp(offset.Away, 0, 120)) + (side ? island.Width : island.Height) * size / 2) * scale - margin;
        var clear = (side ? island.Height / 2 + 24 : 140) * size * scale;
        return new(track, edge, home, (int)Math.Round(Math.Min(clear, (w + h) / 4.0)), (int)Math.Round(370 * size * scale), Math.Max(0, inset));
    }

    /// <summary>How far the dot has gone when this share (0 to 1) of the session is over. The same speed all the way.</summary>
    internal double Gone(double share) => Clear + Math.Clamp(share, 0, 1) * (Round - 2.0 * Clear);

    /// <summary>Pixels a second.</summary>
    internal double Speed(TimeSpan total) => total <= TimeSpan.Zero ? 0 : (Round - 2.0 * Clear) / total.TotalSeconds;

    internal Point At(double gone)
    {
        gone = Math.Clamp(gone, 0, Round);
        var on = MusicEdge.Along((Home + gone) / Round, Track.Width, Track.Height);
        // The first and the last stretch bend between the edge and the middle of the island.
        var near = Math.Min(1, Math.Min(gone, Round - gone) / (Clear * 0.6));
        var pull = Inset * (1 - near * near * (3 - 2 * near));
        var (dx, dy) = Edge switch { "Bottom" => (0, -1), "Left" => (1, 0), "Right" => (-1, 0), _ => (0, 1) };
        return new(Track.X + on.X + dx * pull, Track.Y + on.Y + dy * pull);
    }

    /// <summary>It fades in as it leaves the island and out as it comes home.</summary>
    internal double Shine(double gone) => Math.Clamp(Math.Min(gone, Round - gone) / (Clear * 0.35), 0, 1);

    /// <summary>Whether the island, open or closed, goes in front of the dot here.</summary>
    internal bool Behind(double gone) => Math.Min(gone, Round - gone) < Near;

    /// <summary>The same spot of the screen as a distance on this path, after the island has moved or the screen has changed.</summary>
    internal double From(LapPath old, double gone)
    {
        var spot = (old.Home + gone) / old.Round * Round - Home;
        return spot - Math.Floor(spot / Round) * Round;
    }

    /// <summary>Where a window of this size goes to hold the dot: round it, but never over the end of the screen.</summary>
    internal static Int32Rect Box(Point dot, int size, Native.RECT bounds) => new(
        Math.Clamp((int)Math.Round(dot.X) - size / 2, bounds.Left, Math.Max(bounds.Left, bounds.Right - size)),
        Math.Clamp((int)Math.Round(dot.Y) - size / 2, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - size)), size, size);

    /// <summary>The notch for something at this distance: a short bar that stands on the screen's edge.</summary>
    internal Int32Rect Notch(double gone, Native.RECT bounds, double scale)
    {
        int thin = Math.Max(2, (int)Math.Round(4 * scale)), tall = (int)Math.Round(14 * scale);
        var at = At(gone);
        int x = (int)Math.Round(at.X) - thin / 2, y = (int)Math.Round(at.Y) - thin / 2;
        var d = (Home + gone) % Round;
        return d <= Track.Width ? new(x, bounds.Top, thin, tall)
            : (d -= Track.Width) <= Track.Height ? new(bounds.Right - tall, y, tall, thin)
            : d - Track.Height <= Track.Width ? new(x, bounds.Bottom - tall, thin, tall)
            : new(bounds.Left, y, tall, thin);
    }

    /// <summary>
    /// How long until the dot has a whole pixel to go. Saving power it moves once a second at most. Null once it is there,
    /// or when it doesn't move at all.
    /// </summary>
    internal TimeSpan? Next(double gone, double speed, bool saving)
    {
        var end = Gone(1);
        if (speed <= 0 || gone >= end - 0.001) return null;
        var wait = (Math.Min(end, Math.Floor(gone + 0.001) + 1) - gone) / speed;
        return TimeSpan.FromSeconds(Math.Clamp(wait, saving ? 1 : 0.015, 60));
    }

    /// <summary>With Reduced Motion the dot stands still and takes one step each time this much is over.</summary>
    internal static TimeSpan StillTime(TimeSpan elapsed, TimeSpan step) => step <= TimeSpan.Zero ? elapsed : TimeSpan.FromTicks(Math.Max(0, elapsed.Ticks) / step.Ticks * step.Ticks);

    /// <summary>How far it still rolls when the timer is paused: from its speed to a stop in <see cref="Stop"/> seconds.</summary>
    internal static double Coast(double speed) => speed * Stop / 2;

    /// <summary>The first thing in the calendar that starts before the session ends, as time from now; null when nothing does.</summary>
    internal static TimeSpan? Meeting(IEnumerable<CalendarEvent> events, DateTime now, TimeSpan left)
    {
        TimeSpan? first = null;
        foreach (var e in events)
            if (e.Start is { } start && start > now && start - now < left && !(first <= start - now)) first = start - now;
        return first;
    }
}

/// <summary>A way from one place to another in a set time: how much of it is left, in pixels.</summary>
internal readonly record struct LapGlide(double Off, double Seconds, Func<double, double> Ease)
{
    /// <summary>From some speed to a stop, and backwards in time from a stop to that speed: pausing and going on.</summary>
    internal static double Slow(double t) => 1 - (1 - t) * (1 - t);
    internal static double Out(double t) => Physics.EaseOut(t);
    internal static double InOut(double t) => Physics.Smooth(t);

    internal double Left(double seconds) => Over(seconds) ? 0 : Off * (1 - Ease(Math.Max(0, seconds) / Seconds));
    internal bool Over(double seconds) => Seconds <= 0 || seconds >= Seconds;
}
