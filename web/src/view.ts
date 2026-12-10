// which view is showing lives in location.hash, so a kiosk can be pointed
// straight at the map with #map. anything else is the board, the default.

export type View = "board" | "map";

export const VIEWS: readonly View[] = ["board", "map"];

const MAP_HASH = "#map";

export function viewFromHash(hash: string): View {
  return hash.trim().toLowerCase() === MAP_HASH ? "map" : "board";
}

/** the hash to write for a view; the board is the bare url */
export function hashForView(view: View): string {
  return view === "map" ? MAP_HASH : "";
}
