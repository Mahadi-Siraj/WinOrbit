namespace WinOrbit.Island;

/// <summary>One way Music Mode can show the words. A new look needs a stage and a line in <see cref="All"/>, nothing else.</summary>
internal sealed record MusicLook(string Id, string Name, string About, Func<LyricStage> Make)
{
    internal static readonly MusicLook[] All =
    [
        new("constellation", Lang.T("Constellation"), Lang.T("Each line is a map of stars"), () => new ConstellationStage()),
        new("word", Lang.T("Big Word"), Lang.T("One word at a time"), () => new BigWordStage()),
        new("lines", Lang.T("Lines"), Lang.T("The words scroll by"), () => new LinesStage()),
        new("ember", Lang.T("Ember"), Lang.T("Words heat up when sung"), () => new EmberStage()),
        new("page", Lang.T("Front Page"), Lang.T("Every line set like a magazine"), () => new FrontPageStage()),
        new("slam", Lang.T("Slam"), Lang.T("Words thrown on like stickers"), () => new SlamStage()),
        new("terminal", Lang.T("Terminal"), Lang.T("The song types itself"), () => new TerminalStage()),
        new("departures", Lang.T("Departures"), Lang.T("Letters flip on a station board"), () => new DeparturesStage()),
        new("groove", Lang.T("Groove"), Lang.T("The song is cut into a record"), () => new GrooveStage()),
        new("trampoline", Lang.T("Trampoline"), Lang.T("Words bounce on a rope"), () => new TrampolineStage()),
        new("orbit", Lang.T("Orbit"), Lang.T("The line circles the cover"), () => new OrbitStage()),
        new("warp", Lang.T("Warp"), Lang.T("Words rush out of the centre"), () => new WarpStage()),
        new("tide", Lang.T("Tide"), Lang.T("Words rise out of still water"), () => new TideStage()),
        new("acted", Lang.T("Acted Out"), Lang.T("Cursor and island act it out"), () => new ActStage()),
        new("lamp", Lang.T("Lamplight"), Lang.T("A lamp swings to each word"), () => new LampStage()),
        new("drum", Lang.T("Drum"), Lang.T("Words turn on a wheel"), () => new DrumStage()),
        new("room", Lang.T("Room Light"), Lang.T("The screen lights your room"), () => new RoomStage()),
        new("manga", Lang.T("Manga"), Lang.T("Every line a page, in black ink"), () => new MangaStage(false)),
        new("comic", Lang.T("Colour Comic"), Lang.T("The same pages, in full colour"), () => new MangaStage(true)),
        new("map", Lang.T("Night Drive"), Lang.T("A drive through the city"), () => new MapStage()),
        new("story", Lang.T("Storybook"), Lang.T("A pen writes, pictures pop up"), () => new StoryStage()),
        new("messages", Lang.T("Messages"), Lang.T("The song texts you"), () => new MessagesStage()),
    ];

    /// <summary>The look with this name, or the first one when a newer or edited settings file names another.</summary>
    internal static MusicLook Find(string? id) => Array.Find(All, l => l.Id == id) ?? All[0];
}
