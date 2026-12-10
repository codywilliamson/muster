// bundles src/main.ts to dist/app.js (+ app.css) and copies the static shell.
// output is fixed-name and relative so the .NET binary can embed it as-is.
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

await copyFile(join(root, "index.html"), join(dist, "index.html"));
await copyFile(join(root, "public", "favicon.svg"), join(dist, "favicon.svg"));

for (const file of ["index.html", "app.js", "app.css", "favicon.svg"]) {
  const { size } = await stat(join(dist, file));
  console.log(`${file.padEnd(12)} ${(size / 1024).toFixed(1).padStart(6)} KB`);
}
