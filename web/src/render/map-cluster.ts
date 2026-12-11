import { bayOf } from "../attention.ts";
import { listChildren } from "../child-list.ts";
import type { Cluster } from "../clusters.ts";
import { displayTitle } from "../labels.ts";
import { GEOMETRY, CHILD_W, type ClusterLayout, type SessionPlacement } from "../map-layout.ts";
import { sessionKey, type Session } from "../roster.ts";
import { motionMode } from "../motion/mode.ts";
import { el, setAttr, setText, svgEl } from "./dom.ts";
import { fadeAway } from "./flip-play.ts";
import type { MapDetail } from "./map-detail.ts";
import { createChildNode, createSessionNode, setPosition, type ChildNode, type SessionNode } from "./map-node.ts";

// one project cluster: hub heading, quiet svg links and lanes behind, and a
// real nested list of sessions and their children placed on top, so screen
// readers get project > session > subagents while the eye gets a diagram.

export interface ClusterView {
  root: HTMLElement;
  update(cluster: Cluster, layout: ClusterLayout, now: number, quiet: boolean): void;
  /** tags the nodes of these sessions as changed while the tab was hidden */
  markNews(keys: readonly string[]): void;
}

interface SessionEntry {
  root: HTMLElement;
  node: SessionNode;
  list: HTMLElement;
  more: HTMLElement;
  children: Map<string, ChildNode>;
}

const LANE_LABEL = "shared folder";
const LANE_TEXT_INSET = 8;
const LANE_TEXT_BASELINE = 14;

let clusterCount = 0;

function setPath(path: SVGPathElement, d: string): void {
  // css `d` lets chromium glide links alongside the nodes; the attribute is the fallback
  if (path.getAttribute("d") === d) return;
  path.setAttribute("d", d);
  path.style.setProperty("d", d === "" ? "none" : `path("${d}")`);
}

function folderCount(cluster: Cluster): string {
  const sessions = `${cluster.sessions.length} ${cluster.sessions.length === 1 ? "session" : "sessions"}`;
  return cluster.workspaces.length > 1 ? `${sessions} · ${cluster.workspaces.length} folders` : sessions;
}

export function createClusterView(detail: MapDetail, onCopy: (text: string) => Promise<boolean>): ClusterView {
  const root = el("li", "cluster");
  const headingId = `cluster-${++clusterCount}`;
  root.setAttribute("aria-labelledby", headingId);
  const heading = el("h2", "cluster-head");
  heading.id = headingId;
  const hub = el("span", "cluster-hub");
  hub.setAttribute("aria-hidden", "true");
  const name = el("span", "cluster-name");
  const meta = el("span", "cluster-meta");
  heading.append(hub, name, meta);

  const edges = svgEl("svg", "cluster-edges");
  edges.setAttribute("aria-hidden", "true");
  const lanes = svgEl("g", "cluster-lanes");
  const links = svgEl("path", "cluster-links");
  const childLinks = svgEl("path", "cluster-child-links");
  edges.append(lanes, links, childLinks);

  const list = el("ul", "cluster-sessions");
  list.setAttribute("role", "list");
  root.append(edges, heading, list);

  const entries = new Map<string, SessionEntry>();
  let laneKey = "";

  function entryFor(key: string): SessionEntry {
    let entry = entries.get(key);
    if (entry) return entry;
    const item = el("li", "map-session");
    const node = createSessionNode(detail, onCopy);
    const childList = el("ul", "map-children");
    childList.setAttribute("role", "list");
    const more = el("li", "map-more");
    more.style.inlineSize = `${CHILD_W}px`;
    more.style.blockSize = `${GEOMETRY.childH}px`;
    item.append(node.root, childList);
    entry = { root: item, node, list: childList, more, children: new Map() };
    entries.set(key, entry);
    return entry;
  }

  function drawLanes(layout: ClusterLayout): void {
    const key = JSON.stringify(layout.lanes);
    if (key === laneKey) return;
    laneKey = key;
    lanes.replaceChildren(
      ...layout.lanes.flatMap((lane) => {
        const rect = svgEl("rect", "cluster-lane");
        rect.setAttribute("x", String(lane.x));
        rect.setAttribute("y", String(lane.y));
        rect.setAttribute("width", String(lane.w));
        rect.setAttribute("height", String(lane.h));
        rect.setAttribute("rx", "4");
        const label = svgEl("text", "cluster-lane-label");
        label.setAttribute("x", String(lane.x + LANE_TEXT_INSET));
        label.setAttribute("y", String(lane.y + LANE_TEXT_BASELINE));
        label.textContent = LANE_LABEL;
        return [rect, label];
      }),
    );
  }

  function updateChildren(entry: SessionEntry, session: Session, place: SessionPlacement, now: number): void {
    const { shown, hidden } = listChildren(session.children);
    const parentTitle = displayTitle(session);
    const seen = new Set<string>();
    const wanted: HTMLElement[] = [];
    shown.forEach((child, i) => {
      seen.add(child.id);
      let view = entry.children.get(child.id);
      if (!view) {
        view = createChildNode(detail);
        entry.children.set(child.id, view);
      }
      const spot = place.children[i];
      if (spot) setPosition(view.root, spot.x - place.x, spot.y - place.y);
      view.update(child, parentTitle, now);
      wanted.push(view.root);
    });
    for (const [id, view] of entry.children) {
      if (!seen.has(id)) {
        view.root.remove();
        entry.children.delete(id);
      }
    }
    if (place.more) {
      setPosition(entry.more, place.more.x - place.x, place.more.y - place.y);
      setText(entry.more, place.more.label);
      const working = hidden.filter((c) => c.state !== "idle").length;
      setAttr(entry.more, "title", hidden.map((c) => c.title).join("\n"));
      setAttr(entry.more, "aria-label", `${place.more.count} more subagents, ${working} live`);
      wanted.push(entry.more);
    } else {
      entry.more.remove();
    }
    wanted.forEach((node, index) => {
      if (entry.list.children[index] !== node) entry.list.insertBefore(node, entry.list.children[index] ?? null);
    });
    setAttr(entry.list, "aria-label", `${session.children.length} subagents of ${parentTitle}`);
    entry.list.hidden = wanted.length === 0;
  }

  return {
    root,
    markNews(keys) {
      for (const key of keys) entries.get(key)?.node.markNews();
    },
    update(cluster, layout, now, quiet) {
      root.style.inlineSize = `${layout.width}px`;
      root.style.blockSize = `${layout.height}px`;
      edges.setAttribute("viewBox", `0 0 ${layout.width} ${layout.height}`);
      setText(name, cluster.name);
      setText(meta, folderCount(cluster));
      setAttr(heading, "title", cluster.workspaces.map((w) => w.sessions[0]?.cwd ?? w.key).join("\n"));
      setPath(links, layout.links);
      setPath(childLinks, layout.childLinks);
      drawLanes(layout);

      const seen = new Set<string>();
      cluster.sessions.forEach((session, index) => {
        const key = sessionKey(session);
        const place = layout.sessions[index];
        if (!place) return;
        seen.add(key);
        const entry = entryFor(key);
        setPosition(entry.root, place.x, place.y);
        const bay = bayOf(session, now);
        entry.root.dataset.bay = bay;
        entry.node.update(session, bay, now, quiet);
        updateChildren(entry, session, place, now);
        if (list.children[index] !== entry.root) list.insertBefore(entry.root, list.children[index] ?? null);
      });
      for (const [key, entry] of entries) {
        if (!seen.has(key)) {
          // it is placed by transform, so it can fade where it stands while the rest close up
          fadeAway(entry.root, motionMode());
          entries.delete(key);
        }
      }
    },
  };
}
