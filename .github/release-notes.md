## WinOrbit — the Dynamic Island and desktop suite Windows deserves

Free, open source (GPL-3.0), ~0.1 % CPU at idle, zero telemetry. Memory depends on what you turn on: about 125 to 200 MB private with the default settings, about 285 to 415 MB (and up to about 2.5 % CPU) with live glass over a moving wallpaper and a desktop full of widgets, highest just after the start ([measurements](https://github.com/Mahadi-Siraj/WinOrbit/blob/main/docs/TEST-REPORT.md)).

### Download
| File | For |
|---|---|
| `WinOrbit-Setup-*.exe` | **Recommended.** Per-user install, no admin prompt. Needs the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) — setup checks and links it. |
| `WinOrbit-Portable-*-win-x64.zip` | No install and no runtime needed. Unzip anywhere, run `WinOrbit.exe`. |
| `SHA256SUMS.txt` | Checksums for both. |

Windows 10 (2004+) and Windows 11, 64-bit. **Not code-signed** — if SmartScreen warns, choose *More info → Run anyway*. [Code signing policy](https://github.com/Mahadi-Siraj/WinOrbit/blob/main/CODE_SIGNING_POLICY.md)

▶ **[Watch the demo on YouTube](https://youtube.com/shorts/y_mH75sHQvM)**: no download needed.

### New in 3.2
- 🎛️ **Control Centre in one piece again**: one framed glass pane with everything on one grid. The separate pieces of 3.1 are gone, and so is the glass that trailed behind when the tab opened
- ✋ **Lay it out yourself**: hold the Control Centre to edit it, then drag controls where you want them, add and remove them, and undo. Every control can be a dot, a pill, a block or stand upright, and so can volume and brightness
- 📏 **As small as you like**: fit everything into two or three rows, and the panel is only as tall as its rows. Switch off all names and descriptions for round buttons without text
- 💧 **Glass strength**: one slider in Settings › Appearance › Glass, from calm and frosted to twice as clear and curved, for the island and the widgets
- 🧲 **Tidy up widgets**: right-click a widget and every column gets one width, straight edges and even gaps. One click undoes it

Tried on one desktop PC (Windows 11, one 60 Hz screen) and by 3,967 automatic tests. Not tried by hand: dragging controls with a real mouse, a laptop, a second screen, Windows 10.

### New in 3.1
- 🎛️ **Control Centre in separate pieces of glass**: each group is its own block, like on a phone, and all of it can be reached by keyboard and read by a screen reader
- 🎚️ **The shape beside a song hears bass, voice and treble**, in five looks: Bars, Mirror, Dots, Wave and Liquid. Switch on *Move with the music* and it follows what really plays
- 🌈 **Music Mode's edge**: a glow, a visualizer, both or nothing
- 🔔 **Reminders wait for you**: a reminder stays on the island until you answer it. Prefer it to go by itself? Switch off *Keep reminders until I answer*
- 📅 **Your week starts when you say**: choose the first day, and the week row shows this week with today marked
- 😴 **Rests when nobody is looking**: animations and checks stop while the island is tucked away, a full-screen app covers it or the screen is off
- 🧠 **Gives memory back**: closed widgets and settings pages no longer keep theirs
- 🪟 **Settings opens with its first picture**, not as an empty window
- 🎙️ **The microphone dot goes when the app closes**, and the sound bars come back by themselves and follow quiet microphones too
- 🎬 **Recordings end well** when the drive is nearly full or a screen is unplugged, run at the right speed on 75 and 144 Hz screens and keep their sound when you change the output
- 🎤 **Lyrics return after an advert**, and the weather keeps its last report while you are offline
- 👓 **Easier to read**: small text has more contrast on light looks
- 🔒 **Safer**: a backup from somebody else can't point the Photos widget at another computer, and a held Enter can't confirm shutting down
- ⭐ **A star button** in Settings, and one card that asks once
- 🧹 **About 340 bugs fixed**: every file was read, then the app as one whole. Most were small. The two that mattered most: a full drive could lose a recording, and a backup from somebody else could reach another computer

Tried on one desktop PC (Windows 11, one 60 Hz screen) and by 3,886 automatic tests. Not tried by hand: a laptop, a second screen, 75 and 144 Hz screens, Windows 10, a full drive, sleep.

### New in 3.0
- 🌍 **In your language**: Spanish, French, German and Brazilian Portuguese, next to English. WinOrbit follows the language of Windows, and you can choose another in Settings. What you type in the launcher stays in English for now
- ✂️ **Copy text from screen** (Ctrl+Alt+T): the screens freeze, the text on them lights up, drag over what you want and it's copied. Windows' own text recognition, on this PC
- 🖍️ **Mark up screenshots**: arrows, boxes, numbers and words. **Hide private details** finds emails, phone numbers, cards and keys and puts glass over them that can't be taken off again (it can miss some, so check)
- 🔍 **Magnifying lens**: a round glass flies out of the island to your pointer and enlarges the live screen under it. Clicks go through it; Ctrl + wheel zooms
- 💧 **The launcher grows out of the island**: a drop leaves it, lands and spreads into the search bar, from whichever edge your island lives on. You can type from the first moment
- 🕘 **The launcher knows what time it is**: before you type it shows your next event, a running timer, what you just downloaded or copied and the song you paused, then the apps you usually open at this hour. All counted on your PC and never sent anywhere.
- 🧹 **Clipboard history can forget**: after 1, 8 or 24 hours, or each time you lock the PC. Pinned text stays
- ⏻ **Restart, shut down, sign out and screen off** from the launcher. The first Enter only asks, and apps with unsaved work can still stop it
- 🎛️ **Your own Control Centre**: choose its eight switches, with new ones for Timer, Screenshot, Lock, Screen off, Music Mode and Skylight
- ⭕ **A rim that tells the time of day**: choose *Day* and a fine line fills round the island from morning to midnight, or round your focus block while one runs
- 🎛️ **Profiles say why**: when a rule switches your desktop, the island gives the reason and a button to go back. There is a Profile tile for the Control Centre too
- 🖱️ **Scroll with a key held**: Ctrl turns only the app in front up or down, Shift the brightness
- 🗂️ **Five messages, one card**: notifications from the same chat share one card that counts, and one row in the tab
- 🤫 **Quiet during calls**: switch it on and cards wait while an app uses your microphone, then one line says what there was
- 📊 **Your focus week**: the Focus tab shows the last seven days of finished blocks as small bars
- 📡 **No internet, and back online**: the island says when the Wi-Fi is still connected but the internet behind it is gone, and when it returns
- 💾 **Full drive, restart due**: the island says once when a drive is almost full, or when Windows is waiting for a restart. Click the card to go straight to the right page
- 🩺 **Tell the launcher what's wrong**: type `no sound`, `wifi not working`, `pc slow` or `disk full` and it looks at your PC and says what it finds ("The sound is muted", "Memory is 91% full"), with the fix on Enter
- 🔎 **The launcher finds your files**: type part of a name. It uses the index Windows already keeps, so nothing leaves your PC. `file budget` looks among files only
- 🪄 **Words of your own**: `study` opens your folder, starts your music app and a 50-minute timer; `yt lofi` searches YouTube. Make them in Settings, and see how each line was understood before you save
- 🧩 **Put my windows back**: type `save desk study` once. Later `desk study` opens the missing apps and puts every window where it was, while a little map in the island fills in. Undo is one click
- 🌕 **Tonight's moon on your desktop**: a new widget draws the real moon, with its seas, its craters and the true edge of its night. Slide along the month and watch the shadow cross it. Type `full moon` in the launcher for the date. Worked out on your PC
- 🌅 **A year of light on your desktop**: every day from midnight to midnight in the colours of its sky. Point along it for any day's sunrise and sunset, or type `golden hour` in the launcher
- 🌌 **Skylight**: the real sky over your town fills the screen, with the time standing behind the hills. Drag through the day, point at a star for its name and constellation, or press Space and watch a whole day go by. It can open by itself when you step away. Needs no internet
- ⏳ **A countdown made of lights**: one light for every day until your exam, trip or birthday, and one goes out each midnight. Type `days until 12 june` in the launcher, or `days until ramadan`, and Enter puts it on the desktop
- 🤫 **Quiet for an hour**: right-click the island, or type `quiet 2h`. Pop-ups stay away, and one line at the end tells you what there was. You can also hide the island for a while; it comes back by itself
- 🪟 **Make way for windows** (off by default): the island stays on your desktop and slides away only while a window covers its place
- 💿 **A record player on your desktop**: the cover is the sleeve, and the record slides out and turns while your music plays. Turn it by hand to move through the song
- 🎟️ **What is next, as tickets**: the new Agenda widget shows your coming events. When one starts, the stub with the time tears off, and the next ticket lights up
- 📸 **Your photos as a pile of prints**: drop pictures or a folder on the new widget. Click and the top one slides to the back, and what you took on this day in earlier years comes first: "3 years ago today"
- 🌊 **A clock you can stir**: the new Water style fills with the hour. Move the pointer through it and it ripples, carry it and it sloshes, and every new minute a drop falls in
- 🌍 **A world clock that shows when to call**: every city has a strip of its next 24 hours in the colours of its own sky. Point along one and all the cities move to that moment. You can add any big city by name
- ⛅ **Slide through the weather**: the next 24 hours are one line, coloured by temperature, with the rain under it. Move along it and the big number and the sky behind the glass turn to that hour. One press shows the week
- 🧩 **Add-ons**: extras not everybody needs stay out of sight until you switch them on (Settings › Add-ons)
- 🌅 **Prayer times**, the first add-on, worked out on your PC with no internet: a widget that draws the sun's real path over your town with each prayer on it, the next one in the island if you like, and "next prayer" in the launcher. Ten methods, both Asr times and corrections to match your mosque
- ⌨️ **More by keyboard**: clipboard and notification rows, the player's name on the Media tab, and the colour swatches in Settings can be reached with Tab, pressed with Enter and read by a screen reader
- 💧 **Pick a colour**: a glass drop magnifies whatever you point at and its rim takes the colour. Click to copy the code, or keep several and see how well they read together
- 📸 **Screenshots and screen recording** (Ctrl+Alt+S): an area, a window or the whole screen. Photos are copied and fly into the island; videos are MP4 with your speakers' sound (never the microphone), with a stop button on the island
- 🔁 **Echoes in Music Mode**: a word sung again ("oh, oh, oh") sends out its own outline, one more each time, in Lines and Big Word
- 🎵 **Music Mode**: the words of the song, full screen. In Constellation each word lands on its own star as it is sung and joins the line's constellation; Big Word shows one huge word at a time; Lines scrolls the whole song. Ember heats the words up, Front Page sets every line like a magazine, Slam throws them on like stickers, Terminal types them and Departures flips them on a station board. In Groove the song is cut into a record: it turns with the voice and every word lights up under the needle. Compare them with your own song, with a light in the cover's colours round the edge. Nudge the timing per song, or drop in your own `.lrc` file
- 📖 **Thirteen more looks for Music Mode**, twenty-two in all. A **lamp** on a cord swings over to light each word, and a heavy **drum** of words clicks round and shows a little picture for the ones that have one. Read the song as a **manga** page in black ink or as a **colour comic**, drive it through a city at night, let a pen write it in a **storybook** with pop-up pictures, or have it **text you**. Words bounce on a rope, orbit the cover, rush out of the centre, rise from still water, get acted out by a cursor, or light up your room
- 🖼️ **Your own picture behind the words**: drop one on Music Mode or choose it in the options. Or pick **Spill**, where the cover's colours run out of the middle in long slow bands
- 📈 **Your day, as one line** (off by default): a new island tab where the line lifts while you study or work, with your glasses of water, goals, tasks and what is next. Press play and the time runs in the closed island. Type `study 45m`, `water` or `dentist fri 3pm`
- 🌄 **Dashboard**: your day over the whole screen. The sun crosses the hills of your day, your calendar hangs from the line as tickets, and exams, trips and birthdays count down along a road at the top. Drag a task onto the line to give it a time
- 🕕 **Times read properly**: with the 12-hour clock, everything that says when something is now says AM or PM, and a whole hour is simply "6 PM".
- 🎯 **Track what matters to you**: study, work, the gym, pages, a course, money, sleep, weight, or something of your own with its own colour and goal. Start from a ready-made set and change what you like
- 🥛 **Your day on the desktop**: the whole page as a widget, or small ones for one thing each: a glass that fills, hills that grow to your goals, what runs now, your week, or just the line. All in step with the island
- 🍂 **Pause, and the words let go**: they fall, bounce once and pile up at the bottom of Music Mode. Press play and they fly back into place. The light round the edge sets off and rolls out with them, and now carries two of the cover's colours
- ⏭️ **Skip to the good part**: press C in Music Mode and the song jumps to its next chorus. WinOrbit finds it from the words that come back, and marks each one under the position bar
- 〰️ **The line under a song remembers it**: thin in the verse, full in the chorus, so on the second listen you see the chorus coming. And an app you never want on the island can be hidden from its music tab
- 💿 **A cover for songs that have none**: drawn from the song's name, one arc for each letter, in the artist's own colours
- 🚪 **When you step away**: leave with music on and Music Mode fills the screen by itself, then goes the moment you're back (off until you choose a time)
- 🌙 **Fall asleep to your music**: pick a time, or "after this song", in Music Mode or the launcher. Sound and light go down together, whatever plays is paused, and your volume is back in the morning
- 🔁 **Not the right words?** Music Mode can now look for other words for a song, or hide them for just that song, and remembers it
- 📝 **Words on your desktop**: a new widget with the line being sung, straight on your wallpaper. Words wait as thin outlines and fill with ink as they are sung. It fades away when the music stops, and a click opens Music Mode
- 👂 **Lyrics that find their place**: a video often starts later than the album's song. WinOrbit hears where the singing starts and moves the words to fit (this PC's sound only, never the microphone, nothing kept or sent). Covers in Music Mode are sharper too
- 📷 **Screenshots with Live glass on include WinOrbit**: press the usual keys and the glass holds still for a moment. Live glass also gets going again by itself after sleep, a lock or a graphics driver restart
- 🫧 **A ripple in the Screen glow** (off by default, with the glow): plug in, connect or finish something and rings of light run out from the middle of the screen. With Live glass on, they bend what is behind them
- 🔋 **Five charging animations** for the whole screen: a glass ball that fills and bubbles away into the island, a tide, a hundred stars, plucked strings and an eclipse. Choose one from live pictures, and choose whether charging shows on the island, on the screen, on both or on neither
- 🎚️ **Master mode**: every part of the island's look on one page, with your own island on your own wallpaper reacting at the top. Six ready looks, a colour for each thing (sound is green), 22 sliders for shape, motion, timing and light, undo, hold to compare, and a short code to share your look
- 🗣️ **Just say it**: `volume 40`, `louder`, `spotify 30%`, `mute discord`, `brightness 50`, `next song` in the launcher. Timers can carry a name too: `timer 10m tea`
- ⏩ **Podcasts, faster**: long things jump 15 seconds back and 30 ahead, the time shows how much is left when you click it, and players that allow it get a speed button. Or type `jump to 12:30`, `back 30`, `speed 1.5`
- 📂 **More with a launcher result**: Ctrl+K or a right click opens its folder, copies its path, or runs an app as administrator. Recent files show their picture
- 🔎 **Describe it, flip it**: type "make the island smaller" or "stop the glow" in the launcher or the settings search and it finds the setting. Simple on/off settings can be switched right there (Ctrl+Enter), with six seconds to undo
- 🎙️ **Mute from anywhere**: give your microphone a shortcut that works in every app. In a call the island also shows how long it has lasted. With a headset or a webcam as well, pick the microphone next to the sound output; if you are muted, you stay muted
- 🗓️ **Plans in plain words, and when to leave**: type "dentist fri 3pm leave 20 min before" in the launcher or the island's calendar. The island counts down the last half hour, tells you once when it's time to go, and warns you when a focus session would run past it
- 👋 **A better first start**: you now meet your island and pick its look, and a new install begins in solid black with five tabs instead of a crowded bar. It looks at your PC and picks Light, Balanced or Full by itself, asks for dark or light, and ends with a short tour of what is where
- 🖼️ **Pick the look from pictures**: shape, material, motion and screen edge are shown on your own island, change it at once, and can be undone or compared
- 🌗 **A new look opens from your click**: pick a theme, dark or light, or a colour, and it spreads across the window in a circle of light, then over your widgets and the island. Undo closes it again. Changing colours is also several times quicker
- ✅ **A proper finish**: when a timer, download, activity or coding agent is done, its ring closes into a green tick. Changing numbers roll, and a song's cover grows from the island into the player
- 🌧️ **Focus sounds** (off by default): let a focus block sound like rain, the sea, a fire or a deep hum. The sound is made while it plays, so it never repeats and nothing is downloaded. It steps aside for a call, and when it goes quiet the block is over.
- 🔘 **One Lap** (off by default): start a focus block and one small dot leaves the island, goes once round the edge of the screen and is home when the block ends. A notch marks a calendar event that comes before then. Every finished focus block now offers **10 more**
- 🤖 **Coding agents in full**: a track from Read to Done, the last steps, an orange rim that breathes when one needs you, and a button back to its terminal
- 📥 **The file shelf swallows**: hold a file over the island and the glass reaches for it, lights up, makes room and says what letting go will do. Drag something off the shelf and it hangs from your pointer like a card, swinging as you move; if the place you let go doesn't want it, it flies back to the shelf
- 🧲 **Drop tiles**: hold files over the island and it offers what suits them beside Keep. Let go on **Zip**, **Smaller copy** or **Copy text** and a card tells you the result ("4.1 MB to 620 KB"), ready to drag into a chat. Your own files are never changed, and Cancel leaves nothing behind
- 🗂️ **A calmer Dynamic Island page**: every part is one line that opens, with a count of what is on. A white accent no longer turns the whole Settings window white
- 🧩 **Live activities from your scripts and apps** (off by default): one line of JSON through WinOrbit's local pipe puts a progress ring, countdown or value on the island, with a card when it needs you and when it's done
- 💬 **AI chat on the island** (off by default): a model on your PC (Ollama, LM Studio) with nothing going online, or Claude or OpenAI with your own key, kept in Windows Credential Manager
- 📊 **AI usage**: how much of Claude Code's 5-hour window you've used and when it resets, read from its own files, offline
- 🔔 **Windows notifications on the island** (off by default), with a Notifications tab to open, dismiss or clear them
- 🎨 **Colour palettes**: Catppuccin, Nord, Dracula, Tokyo Night, Gruvbox, Rosé Pine and Solarized, each with its own background, text and accent, and their light flavours by day
- 🎮 **Game bar** (Ctrl+Alt+P): CPU, GPU (with temperature on NVIDIA) and RAM in a corner while you play. Clicks go through, it's left out of recordings, and it can show itself in full-screen games. No FPS counter: that needs code inside the game, which WinOrbit never runs
- 🎛️ **Control Centre tab** laid out like a phone's, volume by app, a file shelf you drag files on and off, two live activities at once, and your choice of tabs and open size
- 🫧 **Feel**: switches and sliders you can flick, glass on every control, and a calmer open and close
- 💧 **Moving the island feels like moving a drop**: it flows with your hand, glides on when you throw it, and an outline marks the exact middle and draws it in. A Centre bubble and button bring it back, and the open island has a bar to carry it by
- ❄️ **Weather in the glass** (off by default): snow falls inside the island and settles like in a snow globe, and whirls up when you carry it. Rain gathers in drops that run down. With the weather outside, or whenever you like
- 🧲 **The island and widgets stay under your hand** while you drag them, also with a fast gaming mouse, and Live glass follows a slowly moving wallpaper smoothly instead of in steps
- 🛟 **Safe mode**: if WinOrbit fails to start three times in a row, the next start leaves the demanding parts off, says which, and one click brings them back
- 🏎️ **Smoother**: the equaliser, call meter and music line now move at your screen's own rate instead of about 16 pictures a second, and Live glass updates up to 60 times a second on a strong PC, up to 30 on others with the clear looks (20 with the rest), so it uses more of the processor while things move behind it
- 🖱️ **Scrolling with some life**: one turn of the wheel glides instead of jumping, the cards trail a little behind the pointer and settle, and the ends of a page give softly. Still with Reduce motion on
- 👆 **Middle-click the island** to play or pause. Scrolling over it is finer on a touchpad, and a page you were already scrolling no longer changes the volume when the pointer slides over the island
- 🐛 On PCs whose graphics driver doesn't show the settings window, it is no longer drawn by the processor, so it scrolls smoothly there too
- 🧊 **Live glass without the lag**: at rest the graphics card draws it, so the island moves as smoothly as with it off, for less than half the processor time
- 🛠️ **A round of refining**: about fifty bugs fixed, one feel for every animation, the calendar and the colour picker work by keyboard, and removing a widget you wrote in asks first
- 🐛 The window's minimise, maximise and close buttons no longer show twice
- 🖼️ **Small ones**: a turned phone photo copied from the shelf pastes the right way up, two capture tools can no longer open over each other, and copy text from screen waits for Live glass

Tested on one PC: Windows 11, one 1920 × 1080 screen at 60 Hz, a GTX 1660 SUPER, with 3,500 automatic tests and a stress run on every screen edge. Not tested: a laptop, more than one screen, scaling above 100 %, Windows 10, weak graphics, headphones, a real call, waking from sleep, and lyrics for every video in a browser. Not code-signed.

### New in 2.0
- 💧 **Liquid glass that moves.** Two new themes, **Liquid Clear** and **Liquid Frosted**, give the glass a thick, rounded rim that bends the wallpaper beyond its edge, with a hint of prism and a lit rim. The glass flexes when the island grows or shrinks and wobbles back, light sweeps round the rim when it opens or closes, and the panel comes into focus through it. Any theme can have it with the new **Liquid lens** slider in the Liquid Glass Editor. It runs on the graphics card (pixel shader 3.0); without one, or with Curved glass edges off, you get the classic curved edge. Reduce motion keeps the lens and drops the movement
- 🔍 **Sharper Live glass with the clear looks**: a quarter-size picture of the windows behind, up to 20 times a second, instead of an eighth at 10
- 🧩 **Widgets on one grid.** Four sizes built from one unit, **Small** 160 × 160, **Medium** 336 × 160, **Wide** 512 × 160 and **Large** 336 × 336, with the same 16 px margins inside every widget, so widgets side by side line up. Right-click › **Size** to switch. Widgets you placed before keep their size
- 🪟 **Bare widgets**: right-click › **Look** › **Bare** drops the glass card, leaving the text on your wallpaper with a soft shadow that reads on light and dark wallpapers
- 🕰️ **Seventeen clock styles**, with a live **Clocks** gallery at the top of the Widgets page: click one to put it on your desktop. New desktop skins: **Orbit** (the weekday in WinOrbit's own geometric **Orbit letters**, far apart), **Hairline** (a greeting stack between two fading lines), **Poster** (a huge accent numeral with the month across it), **Label** (a boxed weekday over ticks for the day's half hours, the time cut out of a solid bar), **Week** (outlined time, the week with today ringed), **Heavy** and **Story** (the time told as a sentence). Plus Minimal, Stacked, Ambient date, Greeting, Spaced, Outline, Big date, Script, Mono and an LED-style **Dot matrix**
- 🧷 **Matching pieces** for the skins: text-only Now playing (**Caption**), System (**Slashes**, a terminal readout), Weather (**Line**), Recycle bin (**Label**) and Launcher (**Icon row**, your apps drawn as glyphs in the text colour, without names), all straight on the wallpaper
- 🔋 **More matching pieces**: **Battery** (big figures and a battery outline that fills), **Drive space** (a diamond per drive that fills as the drive fills), **Quote** (one a day, or your own) and **Now you're listening** for Now playing
- 〰️ **Music line**: one thin line that moves with what's playing, mirrored from the middle. It runs only while music plays and lies still otherwise
- 🎨 **Desktop sets**: a whole look in one click (a clock skin with its matching pieces, a theme, the island's glance and liquid glass on or off), each shown live on your own wallpaper. Five built in, **Save my desktop as a set…**, and **Share** / **Import** `.winorbitset` files with friends (your pinned apps, name and own quotes are left out). Profiles › Restore previous desktop brings back what you had
- 👋 **A first start that looks good straight away**: three quick steps on Home: pick a look, choose liquid or classic glass on a live sample and the colour mode, then simple or all settings
- 💧 **Liquid glass on or off** with one switch (Appearance › Glass, or the tray menu), for anyone who prefers calm frosted glass
- 🪨 **Not a glass person?** Pick the **Surface** of the island and widgets in Appearance › Glass or at the first start: **Glass**, the new **Gradient** (a soft fade from your accent colour into your wallpaper's colours), **Smoked**, **Solid** or plain **Black**. The island and widgets can also be set apart. **Live glass** is now in simple settings, the first start and the tray menu too
- 🌸 **Three new looks with their own colour**: **Neon** (violet liquid glass, a hot-pink glow and a pink-to-cyan sheen), **Sakura** (blush-pink liquid glass by day, plum at night) and **Ember** (charcoal with a molten-orange glow). Frosted Glass and Minimal Dark looked too much like Liquid Frosted and AMOLED Black, so they're no longer offered (they keep working if you use one), and Soft Light stays white over dark wallpapers instead of turning grey. Theme cards show each look's own frost and rim, so Liquid Clear, Liquid Frosted and Pure Liquid Glass no longer look alike in the gallery
- 🎧 **Lo-fi profile**: Neon glass, a big clock with a visualiser and Now playing stacked under it, and new songs pop up on the island. Leaving the **Night** profile now puts your screen brightness back
- 📸 **Screenshot with WinOrbit** (tray menu): Live glass keeps WinOrbit out of normal screenshots, so this takes one and draws the island and widgets back in, exactly where they are. Saved to your Screenshots folder and copied, ready to post your setup
- ⌨️ `WinOrbit.exe --profile lofi` switches profile from a shortcut, a Stream Deck button or Task Scheduler
- 🔔 **Tell me about updates (opt-in)**: say yes once and WinOrbit asks GitHub for the latest version number at start-up and every 48 hours. A new version gets a card on the island and a note on Home with a direct **Download** link to the installer. Nothing installs by itself, and it's off until you turn it on
- ✉️ **Report bugs without GitHub**: About & Diagnostics › Report a bug or share an idea (also in the tray menu) opens an email with your setup filled in, an Instagram message, or the GitHub forms
- 🧭 **Simple settings** for new installs: each page shows what most people change and says how many advanced settings it's hiding, with a button to show them. Search still finds every setting. If you're updating, you keep all settings
- 🔤 **Widgets match the clock's lettering**: pick a Mono or Dot matrix clock and every widget turns monospaced, a Poster or Label clock makes them narrow, Orbit or Hairline makes them light and airy. Widgets › Layout › Match the clock's lettering (on by default)
- 🎛️ **One design for every widget**: a small header with an accent dot and spaced capitals, big light numbers, data in a monospaced font and segmented meters. The System monitor is now a HUD of segmented meters (its rings no longer spill out of their circles), the World clock marks day and night, and the Recycle bin, Notes, Tasks, Now playing, Launcher and Weather widgets follow the same look
- 🌗 **Bare widgets stay readable**: their text colour comes from the wallpaper under them, so a light theme over a dark wallpaper no longer puts dark text on a dark picture
- 🏝️ **Choose your island's glance.** Some of you would rather keep the time on the desktop, so the resting capsule can now show the **Clock** (as before, still the default), **System** (CPU and memory), **Status** (Wi-Fi or Ethernet, Bluetooth, battery), **Eyes** that follow your pointer, blink and doze off, or nothing (**Quiet**). Dynamic Island › Collapsed capsule › When nothing is happening
- 🔒 **Still private and light.** The only new network access is the update check, off until you turn it on. The Status glance listens to Windows' own change events and the Eyes read only the pointer's position, both only while they're on screen. The Eyes cost about 1 % of one CPU core while visible on our test PC; the other glances cost nothing extra
- 🔤 **English everywhere**: day and month names, AM/PM and numbers are English whatever language Windows uses, so a clock never mixes languages. The week still starts on your region's first day
- 🐛 **Fixed: flat previews.** The glass in WinOrbit's own previews (Home, the first-start sample) lost its frost, so it never looked like the real thing
- 🐛 **Fixed: a blank settings window that never recovered.** With some graphics drivers Windows lists no monitor under the graphics card, so WinOrbit thought the screen was off: the check that rescues a blank window never ran, and Live glass showed the wallpaper instead of the windows behind. It now asks Windows' display configuration too
- 🪟 **Fixed: Live glass sometimes showing the wallpaper instead of the window behind.** A capture started while a window was being moved or shown was refused by Windows, and a graphics-driver reset stopped it too; either way it stayed off until you turned it off and on. It now starts captures a moment later and gets back up by itself after a failure
- 🕑 **Fixed: clocks stuck in the old time zone.** After Windows moved to another time zone (travelling, or changed by hand), WinOrbit's clocks kept the old zone until it was restarted. They now update at once
- 🗂️ **Your settings carry over**: old widgets keep their size and glass, and the island keeps the clock

Untested here: multiple monitors, scaling above 100 %, Windows 10, an Arm64 PC, the Status battery and the Battery widget on a laptop (the test PC is a desktop), the first-start liquid glass sample drawn by the graphics card (it was only seen in software rendering), the liquid lens on graphics cards other than an NVIDIA GTX 1660 SUPER, and whether a DisplayPort monitor that is switched off still counts as "no screen" with the new display check.

### New in 1.4
- 🧱 **Now on .NET 10 (LTS).** .NET 8, which WinOrbit 1.3 used, stopped getting security fixes from Microsoft on 10 November 2026; .NET 10 gets them until November 2028
- ⬇️ **The installer needs the .NET 10 Desktop Runtime (x64)** instead of .NET 8. Setup checks for it and links Microsoft's download page, and now also looks where Arm64 PCs keep the x64 runtime
- ⚡ **The portable version starts faster and uses half the memory:** 0.78 s instead of 1.30 s to start, and 166 MB instead of 332 MB committed, on our test PC. The zip is a little bigger (89 MB instead of 75 MB)
- ⚡ **The installed version starts faster too:** 0.63 s instead of 0.80 s for 1.3.2 on our test PC. .NET now compiles what WinOrbit needs while starting on a spare core, from a list of method names it keeps in your WinOrbit folder (`startup.jitprofile`). The first start after installing or updating writes that list, so that one start takes as long as before (about 0.9 s)
- 🗂️ **Your settings carry over unchanged** — notes, tasks, events, widgets and themes too. A new test loads files written by 1.3.2 itself, so a later change can't silently reset them

The installed version uses about the same memory as 1.3.2. Untested here: an Arm64 PC, Windows 10.

### New in 1.3.2
- 🎵 **Now playing shows the right song sooner.** When a player started (or another one took over) while WinOrbit was still loading the title and cover, a progress or play/pause update could cancel that load, leaving the previous app's title or no cover. Fixed, with tests
- 🎬 **A 39-second demo video** is attached to this release (`WinOrbit-demo.mp4`)
- 🖼️ **More to see in the README:** cards in motion, the island glowing with each song's colours, weather and calendar tabs, and widgets on a real desktop

### New in 1.3.1
- 🪄 Island cards show longer second lines in full (they were cut off at about 40 characters, e.g. a coding agent's permission request)
- 🩺 About & Diagnostics no longer calls software rendering a driver problem when you switched it on yourself in Settings
- 📖 README lists every 1.3 feature; the user guide explains the local pipe's reply

### New in 1.3
- 🤖 **Coding agents** (opt-in) — an Agents tab that shows what Claude Code, Codex or your own tools are doing: working, needs you, done. The island keeps an orange rim while a session waits for your OK and flashes green when one finishes. Setup is copy-and-paste from Settings; WinOrbit never edits those tools' settings, and only a short title, the folder name and a few words of status are kept (in memory)
- 🎚️ **Volume by app** and an **output device switch** (speakers, headphones, HDMI) in the Control Centre
- 📸 **Screenshot cards** — a thumbnail after Win+PrtScn: click to open, drag it into a chat, or show it in its folder
- ⬇️ **Finished-download cards** — click to open (programs are only shown in their folder, never started)
- 🫧 **Side bubble** — short alerts (Caps Lock, keyboard language, "copied") split off beside a busy capsule instead of replacing your music or call
- 🎙️ **Microphone pill** during calls — the app, a live level and Windows' own mute
- ⌨️ **Launcher** (Alt+Space) — `timer 5 min`, `focus 50`, `stopwatch`, `remind me in 20 min to stretch`, `time in Tokyo` (offline), and `clip` to search clipboard history
- 📅 **Calendar import** from `.ics` files, repeating events included (stays on this PC)
- 🌧️ **Rain soon** (opt-in), **keyboard language** card, **Bluetooth battery** on the "Connected" card
- 🧩 **Cards from your scripts** (opt-in) — a local, current-user-only pipe your own scripts can use to show "Build finished"
- 🪟 **Live glass** (opt-in, Windows 11) — glass shows the windows behind it, not just the wallpaper; **curved glass edges**; a new **Black** material
- 🌊 **Smoother motion** — calmer shared springs: the island opens and closes with one small overshoot and no slow creep, drawing about 40 % fewer frames per motion (less CPU)
- 🔒 **Check for updates** only when you click it, through the network switch; **copy a setup summary** for bug reports (no names or paths)
- 🐛 Fixes — a script that never read its reply could block the local pipe; turning Live glass off no longer risks waiting on a capture in progress; the settings window no longer falls back to software drawing for the whole session after the monitor was off; lyrics for "(Official Video)" titles

Untested here: multiple monitors, scaling above 100 %, Windows 10, Codex, a real call with the microphone pill.

### Highlights
- 🏝️ **Dynamic Island** — now playing with album art, seek bar and ±10 s, music-reactive equaliser, synced lyrics (opt-in), VLC/foobar2000/Winamp/PotPlayer/MPC/mpv support
- ⚡ **Live activities** — volume & brightness meter, charging animation, low battery, Energy Saver, focus timer, downloads
- 🛡️ **Privacy dots** — microphone 🟠, camera 🟢, location 🔵, with the app's name
- 🎛️ **Control Centre** — 12 liquid-glass tiles (Wi-Fi, Bluetooth, Night light, Dark mode, Power mode, Microphone, Keep awake, Focus, Widgets…)
- 🔎 **Launcher** (Alt+Space) — apps, settings, actions, recent files, calculator, unit conversion
- 📋 **Clipboard history** (opt-in, memory-only) and a **file shelf**
- 🧊 Wallpaper-aware **liquid-glass** widgets and themes, Wallpaper Engine matching, profiles, Windows tweaks with one-click revert

Upgrading from a build named *Glasswave* keeps your settings.

Made by **mssatalite** — [Instagram @mssatalite](https://www.instagram.com/mssatalite/) · [GitHub: Mahadi Siraj](https://github.com/Mahadi-Siraj)
