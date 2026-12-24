namespace WinOrbit.Island;

/// <summary>One way Music Mode can show the words. A new look needs a stage and a line in <see cref="All"/>, nothing else.</summary>
internal sealed record MusicLook(string Id, string Name, string About, Func<LyricStage> Make)
{
    internal static readonly MusicLook[] All =
    [
        new("constellation", "Constellation", "Each line is a map of stars", () => new ConstellationStage()),
        new("word", "Big Word", "One word at a time", () => new BigWordStage()),
        new("lines", "Lines", "The words scroll by", () => new LinesStage()),
        new("ember", "Ember", "Words heat up when sung", () => new EmberStage()),
        new("page", "Front Page", "Every line set like a magazine", () => new FrontPageStage()),
        new("slam", "Slam", "Words thrown on like stickers", () => new SlamStage()),
        new("terminal", "Terminal", "The song types itself", () => new TerminalStage()),
        new("departures", "Departures", "Letters flip on a station board", () => new DeparturesStage()),
        new("groove", "Groove", "The song is cut into a record", () => new GrooveStage()),
        new("trampoline", "Trampoline", "Words bounce on a rope", () => new TrampolineStage()),
        new("orbit", "Orbit", "The line circles the cover", () => new OrbitStage()),
        new("warp", "Warp", "Words rush out of the centre", () => new WarpStage()),
        new("tide", "Tide", "Words rise out of still water", () => new TideStage()),
        new("acted", "Acted Out", "Cursor and island act it out", () => new ActStage()),
        new("lamp", "Lamplight", "A lamp swings to each word", () => new LampStage()),
        new("drum", "Drum", "Words turn on a wheel", () => new DrumStage()),
        new("room", "Room Light", "The screen lights your room", () => new RoomStage()),
        new("manga", "Manga", "Every line a page, in black ink", () => new MangaStage(false)),
        new("comic", "Colour Comic", "The same pages, in full colour", () => new MangaStage(true)),
        new("map", "Night Drive", "A drive through the city", () => new MapStage()),
        new("story", "Storybook", "A pen writes, pictures pop up", () => new StoryStage()),
        new("messages", "Messages", "The song texts you", () => new MessagesStage()),
    ];

    /// <summary>The look with this name, or the first one when a newer or edited settings file names another.</summary>
    internal static MusicLook Find(string? id) => Array.Find(All, l => l.Id == id) ?? All[0];
}
