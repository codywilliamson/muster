// dev server: serves dist/ plus a mock /api/roster and /api/events (SSE)
// fed by a simulated fleet. scenario switches for screenshots and testing:
//   GET /__mock/scenario?name=live|empty|down
//   GET /__mock/source?agent=cursor&status=ok|failing|degraded|absent
// hooks for measuring and filming motion (dev server only):
//   GET /__mock/freeze?on=1|0     stop or resume the simulated changes
//   GET /__mock/shuffle           every session changes state and order at once
//   GET /__mock/state?id=<id>&state=working|needs_you|idle
//   GET /__mock/spawn             one more session; GET /__mock/drop?id=<id> removes one
// flags: --port <n>, --scenario <name>, --still (no simulated changes), --plain (no extra sessions), --crowd <n> (pad to n sessions)
import { createServer, type ServerResponse } from "node:http";
import { readFile } from "node:fs/promises";
import { dirname, extname, join, normalize } from "node:path";
import { fileURLToPath } from "node:url";
import { createMockWorld } from "./mock-world.ts";

type Scenario = "live" | "empty" | "down";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");
const dist = join(root, "dist");

function flag(name: string): string | undefined {
  const index = process.argv.indexOf(`--${name}`);
  return index >= 0 ? process.argv[index + 1] : undefined;
}

const PORT = Number(flag("port") ?? 5178);
const MOCK_UPDATE = process.argv.includes("--update");
let updateInstalled = false;
const STEP_MS = 2000;
const HEARTBEAT_MS = 15_000;
const SCENARIOS: readonly Scenario[] = ["live", "empty", "down"];

const world = createMockWorld(join(root, "mock", "roster.json"), !process.argv.includes("--plain"));
let frozen = process.argv.includes("--still");
const crowd = Number(flag("crowd") ?? 0);
if (crowd > 0) world.crowd(crowd);
const SESSION_STATES = ["working", "needs_you", "idle"] as const;
let scenario: Scenario = SCENARIOS.find((s) => s === flag("scenario")) ?? "live";
const SOURCE_STATUSES = ["ok", "failing", "degraded", "absent"] as const;
const streams = new Set<ServerResponse>();

const TYPES: Record<string, string> = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".svg": "image/svg+xml",
  ".png": "image/png",
  ".json": "application/json; charset=utf-8",
};

function currentJson(): string {
  const roster = world.roster();
  return JSON.stringify(scenario === "empty" ? { ...roster, sessions: [] } : roster);
}

function send(stream: ServerResponse): void {
  stream.write(`event: roster\ndata: ${currentJson()}\n\n`);
}

function broadcast(): void {
  for (const stream of streams) send(stream);
}

function dropStreams(): void {
  for (const stream of streams) stream.destroy();
  streams.clear();
}

/** the motion hooks: true when the world changed and should be sent out, null when the path isn't one */
function mockHook(url: URL): boolean | null {
  const id = url.searchParams.get("id") ?? "";
  switch (url.pathname) {
    case "/__mock/freeze":
      frozen = url.searchParams.get("on") !== "0";
      return false;
    case "/__mock/shuffle":
      world.shuffle();
      return true;
    case "/__mock/state": {
      const state = SESSION_STATES.find((s) => s === url.searchParams.get("state"));
      return state !== undefined && world.setSessionState(id, state);
    }
    case "/__mock/spawn":
      world.spawn();
      return true;
    case "/__mock/drop":
      return world.drop(id);
    default:
      return null;
  }
}

const server = createServer(async (req, res) => {
  const url = new URL(req.url ?? "/", `http://localhost:${PORT}`);

  if (url.pathname === "/__mock/scenario") {
    const name = SCENARIOS.find((s) => s === url.searchParams.get("name"));
    if (name) {
      scenario = name;
      if (name === "down") dropStreams();
      else broadcast();
    }
    res.writeHead(200, { "content-type": "text/plain" }).end(scenario);
    return;
  }

  const hooked = url.pathname.startsWith("/__mock/") ? mockHook(url) : null;
  if (hooked !== null) {
    if (hooked && scenario !== "down") broadcast();
    res.writeHead(200, { "content-type": "text/plain" }).end(hooked ? "changed" : "unchanged");
    return;
  }

  if (url.pathname === "/__mock/source") {
    const agent = url.searchParams.get("agent");
    const status = SOURCE_STATUSES.find((s) => s === url.searchParams.get("status"));
    if (agent && status) {
      world.setSourceStatus(agent, status);
      if (scenario !== "down") broadcast();
    }
    res.writeHead(200, { "content-type": "text/plain" }).end(status ?? "unchanged");
    return;
  }

  if (url.pathname.startsWith("/api/") && scenario === "down") {
    res.writeHead(503).end();
    return;
  }

  if (url.pathname === "/api/update") {
    if (!MOCK_UPDATE) {
      res.writeHead(204).end();
      return;
    }
    if (req.method === "POST") {
      if (req.headers["x-muster-update"] !== "0.99.0") {
        res.writeHead(409, { "content-type": "application/json" }).end(JSON.stringify({ error: "version changed" }));
        return;
      }
      updateInstalled = true;
    }
    res.writeHead(200, { "content-type": "application/json", "cache-control": "no-store" }).end(JSON.stringify({
      status: updateInstalled ? "updated" : "available", current: "0.98.0", latest: "0.99.0",
    }));
    return;
  }
  if (url.pathname === "/api/roster") {
    res.writeHead(200, { "content-type": "application/json", "cache-control": "no-store" }).end(currentJson());
    return;
  }

  if (url.pathname === "/api/events") {
    res.writeHead(200, {
      "content-type": "text/event-stream",
      "cache-control": "no-store",
      connection: "keep-alive",
    });
    streams.add(res);
    req.on("close", () => streams.delete(res));
    send(res);
    return;
  }

  const relative = url.pathname === "/" ? "index.html" : url.pathname.slice(1);
  const file = normalize(join(dist, relative));
  if (!file.startsWith(dist)) {
    res.writeHead(403).end();
    return;
  }
  try {
    const body = await readFile(file);
    res.writeHead(200, { "content-type": TYPES[extname(file)] ?? "application/octet-stream" }).end(body);
  } catch {
    res.writeHead(404).end("not found");
  }
});

setInterval(() => {
  if (!frozen && world.step() && scenario !== "down") broadcast();
}, STEP_MS);
setInterval(() => {
  for (const stream of streams) stream.write(": heartbeat\n\n");
}, HEARTBEAT_MS);

server.listen(PORT, "127.0.0.1", () => {
  console.log(`muster dev: http://localhost:${PORT}/  (scenario: ${scenario}${frozen ? ", still" : ""})`);
});
