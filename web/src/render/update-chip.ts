interface UpdateInfo {
  status: "available" | "up_to_date" | "updated" | "unavailable";
  current: string;
  latest: string;
}

const UPDATE_INTERVAL_MS = 6 * 60 * 60 * 1000;

function isUpdateInfo(value: unknown): value is UpdateInfo {
  if (typeof value !== "object" || value === null) return false;
  const item = value as Record<string, unknown>;
  return typeof item.status === "string" && ["available", "up_to_date", "updated", "unavailable"].includes(item.status)
    && typeof item.current === "string" && typeof item.latest === "string";
}

async function readUpdate(response: Response): Promise<UpdateInfo | null> {
  if (response.status === 204) return null;
  if (!response.ok) throw new Error(`update request failed (${response.status})`);
  const payload: unknown = await response.json();
  if (!isUpdateInfo(payload)) throw new Error("invalid update response");
  return payload;
}

export function createUpdateChip(): HTMLElement {
  const root = document.createElement("div");
  root.className = "update-chip";
  root.hidden = true;
  const button = document.createElement("button");
  button.type = "button";
  button.className = "update-chip-button";
  const message = document.createElement("span");
  message.className = "update-chip-message";
  message.setAttribute("role", "status");
  root.append(button, message);
  let available: UpdateInfo | null = null;
  let installed = false;
  let busy = false;

  function showAvailable(info: UpdateInfo): void {
    available = info;
    root.hidden = false;
    button.hidden = false;
    button.disabled = false;
    button.textContent = `Update to ${info.latest}`;
    button.setAttribute("aria-label", `Update Muster from ${info.current} to ${info.latest}`);
    message.textContent = "";
  }

  function showInstalled(): void {
    installed = true;
    root.hidden = false;
    button.hidden = true;
    message.textContent = "Installed · restart Muster";
  }

  async function check(): Promise<void> {
    if (busy || installed) return;
    try {
      const result = await readUpdate(await fetch("/api/update", { cache: "no-store" }));
      if (busy || installed) return;
      if (result?.status === "updated") showInstalled();
      else if (result?.status === "available") showAvailable(result);
      else { available = null; root.hidden = true; }
    } catch {
      // update checks must never interrupt the roster
    }
  }

  button.addEventListener("click", async () => {
    const info = available;
    if (!info || busy) return;
    if (!window.confirm(`Install Muster ${info.latest}? Restart Muster after installation to use it.`)) return;
    busy = true;
    button.disabled = true;
    button.textContent = "Updating…";
    message.textContent = "";
    try {
      const response = await fetch("/api/update", {
        method: "POST",
        headers: { "X-Muster-Update": info.latest },
      });
      if (response.status === 409) {
        busy = false;
        showAvailable(info);
        await check();
        return;
      }
      const result = await readUpdate(response);
      if (result?.status !== "updated") throw new Error("update was not installed");
      showInstalled();
    } catch {
      button.disabled = false;
      button.textContent = `Retry update to ${info.latest}`;
      button.removeAttribute("aria-label");
      message.textContent = "Update failed";
    } finally {
      busy = false;
    }
  });

  void check();
  window.setInterval(() => { void check(); }, UPDATE_INTERVAL_MS);
  return root;
}
