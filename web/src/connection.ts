import { parseRoster, type Roster } from "./roster.ts";

// live link to the binary: SSE first, polling /api/roster while SSE is down,
// reconnect with capped exponential backoff. never throws at the caller.

export type LinkStatus = "connecting" | "live" | "polling" | "down";

export interface LinkHandlers {
  onRoster(roster: Roster): void;
  onStatus(status: LinkStatus): void;
}

export const EVENTS_URL = "api/events";
export const ROSTER_URL = "api/roster";
const BACKOFF_START_MS = 1000;
const BACKOFF_MAX_MS = 30_000;
const POLL_INTERVAL_MS = 5000;

export function nextBackoff(previousMs: number): number {
  return previousMs <= 0 ? BACKOFF_START_MS : Math.min(BACKOFF_MAX_MS, previousMs * 2);
}

export function connectRoster(handlers: LinkHandlers): void {
  let source: EventSource | null = null;
  let backoff = 0;
  let reconnectTimer = 0;
  let pollTimer = 0;
  let status: LinkStatus | null = null;

  function setStatus(next: LinkStatus): void {
    if (status === next) return;
    status = next;
    handlers.onStatus(next);
  }

  function accept(text: string): boolean {
    const roster = parseRoster(text);
    if (roster) handlers.onRoster(roster);
    return roster !== null;
  }

  async function poll(): Promise<void> {
    try {
      const response = await fetch(ROSTER_URL, { cache: "no-store" });
      if (response.ok && accept(await response.text()) && status !== "live") setStatus("polling");
      else if (!response.ok && status !== "live") setStatus("down");
    } catch {
      if (status !== "live") setStatus("down");
    }
  }

  function startPolling(): void {
    if (pollTimer) return;
    void poll();
    pollTimer = window.setInterval(() => void poll(), POLL_INTERVAL_MS);
  }

  function stopPolling(): void {
    window.clearInterval(pollTimer);
    pollTimer = 0;
  }

  function open(): void {
    if (status !== "polling") setStatus(status === null ? "connecting" : "down");
    source = new EventSource(EVENTS_URL);
    source.addEventListener("roster", (event) => {
      if (accept(event.data)) {
        backoff = 0;
        stopPolling();
        setStatus("live");
      }
    });
    source.onerror = () => {
      // EventSource retries by itself, but with no backoff and no polling;
      // take over so a dead server doesn't get hammered
      source?.close();
      source = null;
      if (status === "live" || status === "connecting") setStatus("down");
      startPolling();
      backoff = nextBackoff(backoff);
      window.clearTimeout(reconnectTimer);
      reconnectTimer = window.setTimeout(open, backoff);
    };
  }

  open();
}
