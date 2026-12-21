# Afterlight — a WinOrbit listening study

Open `index.html` beside `song.mp3` in a modern browser. Both files work offline. This experiment is separate from the WPF app, its user data and its lyric provider. It uses an original 48-second instrumental with accompanying sample text. There is no recorded singer or word-level alignment.

## Compare the two readings

1. Play the track. **Line** is the starting view. Switch to **Constellation** with C or the top switch. Both views use the same audio element, its current playback time, the same text and the same cue table.
2. Jump to Chorus at 0:12 and Reprise at 0:36. The refrain should trace the same shape. Loop the section or use the arrow keys to seek three seconds either way. The skip buttons move by phrase.
3. At 0:24 the instrumental break clears the points. The second half of Bridge has rapid cues. Try 2× speed, change scripts, then use Reading options to reduce motion or turn timestamps off. No timing means a free-scrolling transcript.
4. With a reader, alternate which view they try first. Ask them to look away for three seconds and point out the current phrase when they return. Record mistakes and time to find it in each view. Keep Line as the default until there is evidence for a change.

## Development

To share one offline file, run `node standalone.cjs ../Afterlight.html`. Choose a new filename for each export. The script uses only Node built-ins and refuses to overwrite an existing file.

Run `node check.cjs` in this folder with Playwright and its Chromium installed. Set `CHROMIUM_PATH` to use a local Chromium. The check embeds the audio in memory, monitors network requests and tests six viewport sizes. It does not exercise Windows media sessions.

The cover uses seeded Canvas drawing. The audio is already bundled. To regenerate it, run `python compose.py` with NumPy and SciPy, then `ffmpeg -i song.wav -b:a 128k song.mp3`. The waveform samples in the HTML are a static amplitude summary of the included arrangement. Keep generated WAV files out of commits.
