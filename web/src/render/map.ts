import { deriveClusters } from "../clusters.ts";
import { layoutCluster, sessionsPerRow } from "../map-layout.ts";
import type { Session } from "../roster.ts";
import { el } from "./dom.ts";
import { createClusterView, type ClusterView } from "./map-cluster.ts";
import { createMapCallout } from "./map-callout.ts";
import { createMapDetail } from "./map-detail.ts";
import { createFleetBand } from "./fleet-band.ts";

// the map view: the fleet activity band on top, then one cluster per
// project in a wrapping flow. clusters keep alphabetical order and each
// lays itself out from counts alone, so live updates don't rearrange it.

export interface MapView {
  render(sessions: readonly Session[], now: number): void;
  /** shows a short message in the detail card of one session's node */
  flash(key: string, text: string): void;
}

export function createMap(host: HTMLElement, onCopy: (text: string) => Promise<boolean>): MapView {
  const band = createFleetBand();
  const clustersHost = el("ul", "map-clusters");
  clustersHost.setAttribute("role", "list");
  clustersHost.setAttribute("aria-label", "projects");
  const detail = createMapDetail(host);
  const findNode = (key: string): HTMLElement | null =>
    clustersHost.querySelector<HTMLElement>(`.map-node[data-key="${CSS.escape(key)}"]`);
  const callout = createMapCallout(findNode);
  host.append(callout.root, band.root, clustersHost, detail.root);

  const views = new Map<string, ClusterView>();
  let last: { sessions: readonly Session[]; now: number } | null = null;
  let width = 0;
  let wasHidden = true;

  function render(sessions: readonly Session[], now: number): void {
    last = { sessions, now };
    if (host.hidden) {
      wasHidden = true;
      return;
    }
    const quiet = wasHidden;
    wasHidden = false;
    callout.render(sessions, now);
    band.render(sessions);
    width = clustersHost.clientWidth;
    const perRow = sessionsPerRow(width);
    const seen = new Set<string>();
    deriveClusters(sessions).forEach((cluster, index) => {
      seen.add(cluster.key);
      let view = views.get(cluster.key);
      if (!view) {
        view = createClusterView(detail, onCopy);
        views.set(cluster.key, view);
      }
      view.update(cluster, layoutCluster(cluster, perRow), now, quiet);
      if (clustersHost.children[index] !== view.root) clustersHost.insertBefore(view.root, clustersHost.children[index] ?? null);
    });
    for (const [key, view] of views) {
      if (!seen.has(key)) {
        view.root.remove();
        views.delete(key);
      }
    }
    detail.refresh();
  }

  // a width change can change how many sessions fit per row, and the band redraws to the pixel
  new ResizeObserver(() => {
    if (last && !host.hidden && clustersHost.clientWidth !== width) render(last.sessions, last.now);
  }).observe(clustersHost);

  return {
    render,
    flash(key, text) {
      const node = findNode(key);
      if (node) detail.flash(node, text);
    },
  };
}
