// Build the exact offline page used by check.cjs without an audio server or a bundler.
const fs = require("node:fs");
const path = require("node:path");

function standalone() {
  const html = fs.readFileSync(path.join(__dirname, "index.html"), "utf8");
  const audio = fs.readFileSync(path.join(__dirname, "song.mp3"));
  const marker = 'src="song.mp3"';
  if (html.split(marker).length !== 2 || !audio.length)
    throw new Error("Expected one audio source and a nonempty song.mp3");
  return html.replace(marker, `src="data:audio/mpeg;base64,${audio.toString("base64")}"`);
}

module.exports = standalone;
if (require.main === module) {
  const output = process.argv[2];
  if (!output || !output.endsWith(".html"))
    throw new Error("Usage: node standalone.cjs <new-file.html>");
  fs.writeFileSync(output, standalone(), { flag: "wx" });
}
