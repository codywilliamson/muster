// bundles src/main.ts to dist/app.js (+ app.css) and copies the static shell.
// output is fixed-name and relative so the .NET binary can embed it as-is.
import { KNOWN_AGENTS } from "../src/roster.ts";
import { build } from "esbuild";
import { copyFile, mkdir, rm, stat } from "node:fs/promises";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const dist = join(root, "dist");
const minify = process.argv.includes("--minify");

await rm(dist, { recursive: true, force: true });
await mkdir(dist, { recursive: true });

await build({
  entryPoints: { app: join(root, "src", "main.ts") },
  outdir: dist,
  bundle: true,
  format: "esm",
  target: ["es2022", "chrome111", "safari16.4", "firefox113"],
  minify,
  legalComments: "none",
  logLevel: "warning",
});

// everything the exe serves besides the bundle; the manifest and icons make the page installable
const STATIC_FILES = [
  "favicon.svg", "manifest.json", "icon.svg", "icon-maskable.svg", "AGENT-MARKS.txt",
  ...KNOWN_AGENTS.map((agent) => `agent-${agent}.svg`),
];

await copyFile(join(root, "index.html"), join(dist, "index.html"));
for (const file of STATIC_FILES) await copyFile(join(root, "public", file), join(dist, file));

for (const file of ["index.html", "app.js", "app.css", ...STATIC_FILES]) {
  const { size } = await stat(join(dist, file));
  console.log(`${file.padEnd(18)} ${(size / 1024).toFixed(1).padStart(6)} KB`);
}
