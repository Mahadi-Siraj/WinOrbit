// Usage: node docs/first-look/export.cjs path/to/new-file.html
const fs = require("node:fs");
const path = require("node:path");
const output = process.argv[2];
if (!output?.endsWith(".html")) throw new Error("Choose a new HTML output file.");
const html = fs.readFileSync(path.join(__dirname, "index.html"), "utf8");
const standalone = html.replace(/src="\.\.\/assets\/([a-z0-9-]+\.png)"/g, (_, name) => {
  const data = fs.readFileSync(path.join(__dirname, "../assets", name));
  return `src="data:image/png;base64,${data.toString("base64")}"`;
});
fs.writeFileSync(output, standalone, { flag: "wx" });
