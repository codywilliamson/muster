import { listChildren } from "./child-list.ts";
import { normalizePath, type Cluster } from "./clusters.ts";
import { sessionKey } from "./roster.ts";

// computed, not simulated: one cluster's geometry from its sessions and how
// many session columns fit. the project hub sits top left; sessions hang off
// a bus beneath it in rows; each session's children fan down beneath it.
// positions depend only on order and counts, so a state or activity change
// moves nothing, and the same roster always draws the same picture.

export const GEOMETRY = {
  pad: 14,
  header: 24,
  headerGap: 8,
  sessionW: 248,
  sessionH: 62,
  childH: 24,
  childGap: 4,
  childIndent: 28,
  childTop: 10,
  spineInset: 14,
  colGap: 20,
  rowGap: 22,
  busSpace: 14,
  laneLabel: 20,
  lanePad: 6,
  trunk: 16,
  hubMark: 10,
} as const;

const G = GEOMETRY;
export const CHILD_W = G.sessionW - G.childIndent;

export interface Point {
  x: number;
  y: number;
}

export interface Box extends Point {
  w: number;
  h: number;
}

export interface ChildPlacement extends Point {
  id: string;
}

export interface SessionPlacement extends Point {
  key: string;
  children: ChildPlacement[];
  /** the fold satellite ("+N finished"), when children overflow */
  more: (Point & { label: string; count: number }) | null;
}

export interface ClusterLayout {
  key: string;
  width: number;
  height: number;
  hub: Point;
  sessions: SessionPlacement[];
  /** shared-folder lanes behind sessions that share a cwd */
  lanes: Box[];
  /** svg path data: hub, bus and drops */
  links: string;
  /** svg path data: session to child spines and ticks */
  childLinks: string;
}

/** how many session columns fit in a given width (at least one) */
export function sessionsPerRow(availableWidth: number): number {
  const usable = availableWidth - G.pad * 2 - G.trunk + G.colGap;
  return Math.max(1, Math.floor(usable / (G.sessionW + G.colGap)));
}

function childBlockHeight(rows: number): number {
  return rows === 0 ? 0 : G.childTop + rows * (G.childH + G.childGap) - G.childGap;
}

export function layoutCluster(cluster: Cluster, perRow: number): ClusterLayout {
  const { sessions } = cluster;
  const count = sessions.length;
  const cols = Math.max(1, Math.min(count, perRow));
  const rows = Math.ceil(count / cols);
  const connected = count > 1;
  const sharedFolders = new Set(cluster.workspaces.filter((w) => w.sessions.length > 1).map((w) => w.key));
  const trunkW = rows > 1 ? G.trunk : 0;
  const offset = (connected ? G.busSpace : 0) + (sharedFolders.size > 0 ? G.laneLabel : 0);
  const colX = (col: number): number => G.pad + trunkW + col * (G.sessionW + G.colGap);
  const hub: Point = { x: G.pad, y: G.pad + (G.header - G.hubMark) / 2 };
  const hubX = hub.x + G.hubMark / 2;

  const placements: SessionPlacement[] = [];
  const lanes: Box[] = [];
  const links: string[] = [];
  const childLinks: string[] = [];
  let rowTop = G.pad + G.header + G.headerGap;
  let lastBusY = rowTop;

  for (let row = 0; row < rows; row++) {
    const members = sessions.slice(row * cols, row * cols + cols);
    const top = rowTop + offset;
    const busY = rowTop + G.busSpace / 2;
    let tallest = 0;

    members.forEach((session, col) => {
      const x = colX(col);
      const { shown, hidden, foldLabel } = listChildren(session.children);
      const lines = shown.length + (hidden.length > 0 ? 1 : 0);
      const childY = (i: number): number => top + G.sessionH + G.childTop + i * (G.childH + G.childGap);
      placements.push({
        key: sessionKey(session),
        x,
        y: top,
        children: shown.map((child, i) => ({ id: child.id, x: x + G.childIndent, y: childY(i) })),
        more: hidden.length > 0 ? { x: x + G.childIndent, y: childY(shown.length), label: foldLabel, count: hidden.length } : null,
      });
      tallest = Math.max(tallest, G.sessionH + childBlockHeight(lines));

      if (connected) links.push(`M${x + G.sessionW / 2},${busY}V${top}`);
      if (lines > 0) {
        const spineX = x + G.spineInset;
        const mid = (i: number): number => childY(i) + G.childH / 2;
        childLinks.push(`M${spineX},${top + G.sessionH}V${mid(lines - 1)}`);
        for (let i = 0; i < lines; i++) childLinks.push(`M${spineX},${mid(i)}H${x + G.childIndent}`);
      }
    });

    if (connected) {
      const lastCenter = colX(members.length - 1) + G.sessionW / 2;
      links.push(`M${hubX},${busY}H${lastCenter}`);
      lastBusY = busY;
    }

    // contiguous runs of one shared folder get a lane, broken at row ends
    let start = 0;
    while (start < members.length) {
      const folder = normalizePath(members[start]!.cwd);
      let end = start + 1;
      while (end < members.length && normalizePath(members[end]!.cwd) === folder) end++;
      if (sharedFolders.has(folder)) {
        const span = end - start;
        lanes.push({
          x: colX(start) - G.lanePad,
          y: top - G.laneLabel,
          w: span * G.sessionW + (span - 1) * G.colGap + G.lanePad * 2,
          h: G.laneLabel + G.sessionH + G.lanePad,
        });
      }
      start = end;
    }

    rowTop += offset + tallest + G.rowGap;
  }

  if (connected) links.unshift(`M${hubX},${hub.y + G.hubMark}V${lastBusY}`);

  return {
    key: cluster.key,
    width: G.pad * 2 + trunkW + cols * G.sessionW + (cols - 1) * G.colGap,
    height: rowTop - G.rowGap + G.pad,
    hub,
    sessions: placements,
    lanes,
    links: links.join(""),
    childLinks: childLinks.join(""),
  };
}
