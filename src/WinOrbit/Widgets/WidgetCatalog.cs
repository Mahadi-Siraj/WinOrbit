using WinOrbit.Design;

namespace WinOrbit.Widgets;

public static class WidgetCatalog
{
    // Default sizes come from WidgetSizes (Small 160×160, Medium 336×160, Wide 512×160, Large 336×336), so new widgets
    // line up with each other. Widgets placed by earlier versions keep the size they were given.
    public static readonly List<WidgetKind> All = new()
    {
        new("clock", "Clock", "Eighteen styles, from minimal to Orbit letters, water, posters and dot matrix. Pick one under Clocks above, or right-click › Style.", Glyph.Clock, "Time", 336, 160, 120, 80, i => new ClockWidget(i)),
        new("calendar", "Calendar", "Month view with today highlighted.", Glyph.Calendar, "Time", 336, 336, 230, 236, i => new CalendarWidget(i)),
        new("worldclock", "World clock", "Up to five cities, each with its daylight for the next 24 hours. Point along it to see what time it will be everywhere.", Glyph.Globe, "Time", 336, 160, 200, 96, i => new WorldClockWidget(i)),
        new("system", "System monitor", "CPU, memory, GPU, network and disk at a glance.", Glyph.Chip, "System", 336, 336, 220, 130, i => new SystemWidget(i)),
        new("media", "Now playing", "Artwork, track details and playback controls.", Glyph.Music, "Media", 336, 160, 260, 112, i => i.Variant == "record" ? new RecordWidget(i) : new MediaWidget(i)),
        new("focus", "Focus timer", "Pomodoro, countdown and stopwatch with today's session count.", Glyph.Stopwatch, "Productivity", 336, 336, 220, 240, i => new FocusWidget(i)),
        new("notes", "Notes", "A sticky note that saves as you type. Stored only on this PC.", Glyph.Note, "Productivity", 336, 160, 160, 120, i => new NotesWidget(i)),
        new("tasks", "Tasks", "A checklist for tasks or daily objectives.", Glyph.List, "Productivity", 336, 336, 220, 160, i => new TasksWidget(i)),
        new("day", "Day", "Your day as a line: study, work and business, water, what is next and what is left to do. The same as the island's Day tab.", Island.IslandWindow.GlyphDay, "Productivity", 336, 336, 300, 150, i => new DayWidget(i)),
        new("glance", "Day at a glance", "One part of your day in a small widget: what runs now, water, your goals, the week or only the line. Right-click › Shows.", Island.IslandWindow.GlyphDay, "Productivity", 160, 160, 140, 100, i => new GlanceWidget(i)),
        new("prayer", "Prayer times", "The five prayers on the sun's real path over your town, and how long until the next. Worked out on this PC, no internet needed.", Glyph.Clock, "Time", 336, 160, 140, 110, i => new PrayerWidget(i)),
        new("agenda", "Agenda", "What is next in your calendar as tickets. The stub with the time tears off when it starts.", Glyph.Calendar, "Time", 336, 160, 150, 110, i => new AgendaWidget(i)),
        new("countdown", "Countdown", "The days until an exam, a trip or a birthday as a field of lights. One goes out every midnight.", Glyph.Stopwatch, "Time", 336, 160, 120, 110, i => new CountdownWidget(i)),
        new("moon", "Moon", "Tonight's moon as it looks in the sky. Slide along the month and watch the shadow cross it. Worked out on this PC, no internet needed.", Glyph.Moon, "Time", 336, 160, 120, 110, i => new MoonWidget(i)),
        new("sun", "Sun", "A year of light over your town, every day from midnight to midnight in the colours of its sky. Point along it for any day's sunrise and sunset. Worked out on this PC, no internet needed.", Glyph.Brightness, "Time", 336, 160, 120, 110, i => new SunWidget(i)),
        new("photos", "Photos", "Your pictures as a pile of prints. Click for the next one. What you took on this day in earlier years comes first.", Glyph.Photo, "Aesthetic", 336, 336, 130, 120, i => new PhotosWidget(i)) { DefaultStyle = "bare" },
        new("launcher", "Launcher", "Pin apps, files and folders. Drop items onto it to add them.", Glyph.Tiles, "Desktop", 336, 160, 150, 96, i => new LauncherWidget(i)),
        new("recyclebin", "Recycle Bin", "Item count and size, with open and empty actions.", Glyph.Delete, "Desktop", 160, 160, 150, 104, i => new RecycleBinWidget(i)),
        new("battery", "Battery", "Charge, charging and time left, as a slim outline. Shows mains power on a PC without a battery.", Glyph.Battery, "System", 160, 160, 120, 64, i => new BatteryWidget(i)) { DefaultStyle = "bare" },
        new("drives", "Drive space", "Each fixed drive as a diamond that fills up, with its free space.", "", "System", 336, 160, 200, 64, i => new DrivesWidget(i)) { DefaultStyle = "bare" },
        new("visualiser", "Music line", "A thin line that moves with the music, only while something plays.", Glyph.Sound, "Media", 336, 160, 160, 48, i => new VisualiserWidget(i)) { DefaultStyle = "bare" },
        new("words", "Words", "The line being sung, its words filling with ink one by one. Needs synced lyrics.", Glyph.Music, "Media", 512, 160, 240, 96, i => new WordsWidget(i)) { DefaultStyle = "bare" },
        new("text", "Text", "A line of your own: a quote, a label or a reminder.", Glyph.Edit, "Aesthetic", 336, 160, 140, 64, i => new TextWidget(i)) { DefaultStyle = "bare" },
        new("quote", "Quote", "A new quote each day, or your own. Next quote moves on.", Glyph.Note, "Aesthetic", 512, 160, 220, 96, i => new QuoteWidget(i)) { DefaultStyle = "bare" },
        new("ambient", "Ambient card", "A wallpaper-matched gradient card with a greeting and the date.", Glyph.Color, "Aesthetic", 336, 160, 200, 110, i => new AmbientWidget(i)),
        new("weather", "Weather", "Optional. Uses the internet only if you enable it in Settings › Privacy.", Glyph.Cloud, "Online (optional)", 336, 160, 230, 128, i => new WeatherWidget(i)),
    };

    public static WidgetKind? Find(string id) => All.FirstOrDefault(k => k.Id == id);

    /// <summary>
    /// Text-only styles of other widgets, made to sit beside the clock skins on the wallpaper (all added Bare):
    /// (kind, style, name, what it shows, size).
    /// </summary>
    public static readonly (string Kind, string Variant, string Name, string About, string Size)[] Companions =
    {
        ("media", "record", Lang.T("Now playing · Record"), Lang.T("The cover is the sleeve, and the record slides out and turns. Turn it by hand to move through the song."), "m"),
        ("media", "caption", Lang.T("Now playing · Caption"), Lang.T("The song between two hairlines, centred. Controls show on hover."), "m"),
        ("media", "listening", Lang.T("Now you're listening"), Lang.T("The artist and the song under a spaced heading, the song in the accent colour."), "w"),
        ("visualiser", "", Lang.T("Music line"), Lang.T("A thin line that moves with what's playing. Rests flat when nothing plays."), "m"),
        ("words", "", "Words", Lang.T("The line being sung, on your wallpaper. Nothing between songs. Needs synced lyrics."), "w"),
        ("quote", "", "Quote", Lang.T("A quote a day with its author in the accent colour, or your own."), "w"),
        ("battery", "", "Battery", Lang.T("Charge as a slim outline and a percentage, with time left."), "s"),
        ("drives", "", Lang.T("Drive space · Diamonds"), Lang.T("Each drive as a diamond that fills up, free space beside it."), "m"),
        ("system", "slashes", Lang.T("System · Slashes"), Lang.T("CPU, RAM and GPU as a terminal readout of slashes."), "m"),
        ("weather", "line", Lang.T("Weather · Line"), Lang.T("The place and the sky in spaced capitals. Needs weather turned on."), "m"),
        ("recyclebin", "label", Lang.T("Recycle bin · Label"), Lang.T("Files and size beside the bin. Double-click opens it."), "m"),
        ("launcher", "icons", Lang.T("Launcher · Icon row"), Lang.T("Your apps as one row of monochrome icons, no names."), "m"),
    };
}
