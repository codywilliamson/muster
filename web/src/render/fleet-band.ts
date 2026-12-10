import { busiestColumn, FLEET_SCALE_FLOOR, PULSE_MINUTES, stackPulses, type FleetColumn, type FleetStack } from "../fleet.ts";
import type { Session } from "../roster.ts";
import { el, setText, svgEl } from "./dom.ts";

// the fleet activity band: every session's pulse stacked into one column per
// minute, split by agent. thin columns, one reference line at the peak,
// a time axis, and a readout line that answers hover instead of a tooltip.

export interface FleetBand {
  root: HTMLElement;
  render(sessions: readonly Session[]): void;
}

const HEIGHT = 56;
const TOP_ROOM = 12;
const COLUMN_GAP = 2;
const SEGMENT_GAP = 2;
const MIN_SEGMENT = 1.5;
const MIN_WIDTH = 120;

const ago = (minutes: number): string => (minutes === 0 ? "this minute" : `${minutes}m ago`);

function describeColumn(column: FleetColumn): string {
  if (column.total === 0) return `${ago(column.minutesAgo)} · quiet`;
  const parts = column.parts.map((p) => `${p.series} ${p.value}`).join(" · ");
  return `${ago(column.minutesAgo)} · ${column.total} events${column.parts.length > 1 ? ` (${parts})` : ""}`;
}

function summarize(stack: FleetStack): string {
  const busiest = busiestColumn(stack);
  if (!busiest) return "quiet for 30 minutes";
  return `busiest ${ago(busiest.minutesAgo)} · ${busiest.total} events/min`;
}

export function createFleetBand(): FleetBand {
  const root = el("section", "fleet");
  root.setAttribute("aria-labelledby", "fleet-title");
  const head = el("div", "fleet-head");
  const title = el("h2", "fleet-title", "Fleet activity");
  title.id = "fleet-title";
  const unit = el("span", "fleet-unit", "events per minute, last 30 minutes");
  const legend = el("ul", "fleet-legend");
  legend.setAttribute("aria-label", "agents");
  const readout = el("p", "fleet-readout");
  head.append(title, unit, legend, readout);

  const chart = svgEl("svg", "fleet-chart");
  chart.setAttribute("role", "img");
  chart.setAttribute("height", String(HEIGHT));
  const axis = el("div", "fleet-axis");
  axis.setAttribute("aria-hidden", "true");
  axis.append(el("span", "", "30m ago"), el("span", "", "15m"), el("span", "", "now"));
  root.append(head, chart, axis);

  let stack: FleetStack = stackPulses([]);
  let drawnKey = "";
  let hovered: number | null = null;

  function columnWidth(width: number): number {
    return (width - COLUMN_GAP * (PULSE_MINUTES - 1)) / PULSE_MINUTES;
  }

  function draw(width: number): void {
    const scale = Math.max(FLEET_SCALE_FLOOR, stack.peak);
    const plot = HEIGHT - TOP_ROOM;
    const colW = columnWidth(width);
    const marks: SVGElement[] = [];

    const baseline = svgEl("line", "fleet-baseline");
    baseline.setAttribute("x1", "0");
    baseline.setAttribute("x2", String(width));
    baseline.setAttribute("y1", String(HEIGHT - 0.5));
    baseline.setAttribute("y2", String(HEIGHT - 0.5));
    marks.push(baseline);

    if (stack.peak > 0) {
      const peakY = HEIGHT - (stack.peak / scale) * plot;
      const rule = svgEl("line", "fleet-rule");
      rule.setAttribute("x1", "0");
      rule.setAttribute("x2", String(width));
      rule.setAttribute("y1", String(peakY));
      rule.setAttribute("y2", String(peakY));
      const label = svgEl("text", "fleet-rule-label");
      label.setAttribute("x", "0");
      label.setAttribute("y", String(peakY - 3));
      label.textContent = `${stack.peak}/min`;
      marks.push(rule, label);
    }

    stack.columns.forEach((column, i) => {
      const x = i * (colW + COLUMN_GAP);
      if (i === hovered) {
        const band = svgEl("rect", "fleet-hover");
        band.setAttribute("x", String(x - COLUMN_GAP / 2));
        band.setAttribute("y", "0");
        band.setAttribute("width", String(colW + COLUMN_GAP));
        band.setAttribute("height", String(HEIGHT));
        marks.push(band);
      }
      let y = HEIGHT;
      column.parts.forEach((part, index) => {
        const gap = index > 0 ? SEGMENT_GAP : 0;
        const h = Math.max(MIN_SEGMENT, (part.value / scale) * plot - gap);
        y -= h + gap;
        const rect = svgEl("rect", "fleet-seg");
        rect.dataset.series = part.series;
        rect.setAttribute("x", x.toFixed(1));
        rect.setAttribute("y", y.toFixed(1));
        rect.setAttribute("width", colW.toFixed(1));
        rect.setAttribute("height", h.toFixed(1));
        rect.setAttribute("rx", "1");
        marks.push(rect);
      });
    });
    chart.setAttribute("viewBox", `0 0 ${width} ${HEIGHT}`);
    chart.replaceChildren(...marks);
  }

  function refresh(): void {
    const width = Math.max(MIN_WIDTH, Math.round(chart.getBoundingClientRect().width));
    const key = `${width}|${hovered}|${JSON.stringify(stack.columns)}`;
    if (key !== drawnKey) {
      drawnKey = key;
      draw(width);
    }
    const column = hovered === null ? null : stack.columns[hovered];
    setText(readout, column ? describeColumn(column) : summarize(stack));
  }

  chart.addEventListener("pointermove", (event) => {
    const box = chart.getBoundingClientRect();
    const index = Math.floor(((event.clientX - box.left) / box.width) * PULSE_MINUTES);
    const next = Math.max(0, Math.min(PULSE_MINUTES - 1, index));
    if (next !== hovered) {
      hovered = next;
      refresh();
    }
  });
  chart.addEventListener("pointerleave", () => {
    hovered = null;
    refresh();
  });

  return {
    root,
    render(sessions) {
      stack = stackPulses(sessions);
      const legendKey = stack.series.join(",");
      if (legend.dataset.key !== legendKey) {
        legend.dataset.key = legendKey;
        legend.replaceChildren(
          ...stack.series.map((series) => {
            const item = el("li", "fleet-key");
            const swatch = el("span", "fleet-swatch");
            swatch.dataset.series = series;
            item.append(swatch, document.createTextNode(series));
            return item;
          }),
        );
      }
      // one series needs no legend; the readout and title carry it
      legend.hidden = stack.series.length < 2;
      const only = stack.series.length === 1 ? `${stack.series[0]} ` : "";
      setText(unit, `${only}events per minute, last 30 minutes`);
      chart.setAttribute("aria-label", `${stack.total} events across the fleet in the last 30 minutes, ${summarize(stack)}`);
      refresh();
    },
  };
}
