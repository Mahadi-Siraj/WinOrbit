
namespace WinOrbit.Services;

/// <summary>Same numbering as Windows' <c>MediaPlaybackAutoRepeatMode</c>.</summary>
public enum MediaRepeat { Off = 0, Track = 1, List = 2 }

/// <summary>An app that plays media: <paramref name="Id"/> is its app id, <paramref name="Name"/> a friendly name.</summary>
public sealed record MediaPlayerInfo(string Id, string Name, string Title, string Artist, bool Playing, bool Shown);

/// <summary>What the full music view needs from a player: the real one (<see cref="MediaService"/>) or a preview.</summary>
public interface IPlayer
{
    bool HasTrack { get; }
    string Title { get; }
    string Artist { get; }
    string Album { get; }
    string Source { get; }
    string DisplayTitle { get; }
    bool IsPlaying { get; }
    System.Windows.Media.ImageSource? Art { get; }
    /// <summary>The same cover in more detail, where there is more.</summary>
    System.Windows.Media.ImageSource? LargeArt => Art;
    TimeSpan Duration { get; }
    TimeSpan Position { get; }
    /// <summary>How fast it plays: 1 is normal, 2 is double speed.</summary>
    double Rate => 1;
    bool CanSeek { get; }
    bool CanShuffle { get; }
    bool CanRepeat { get; }
    bool? Shuffle { get; }
    MediaRepeat? Repeat { get; }
    event Action? Changed;
    void PlayPause();
    void Next();
    void Previous();
    Task<bool> SeekAsync(TimeSpan position);
    Task<bool> ToggleShuffleAsync();
    Task<bool> CycleRepeatAsync();
}
