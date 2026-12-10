import { KNOWN_AGENTS, type AgentKind, type Session } from "./roster.ts";

// stacks every session's 30-minute pulse into one timeline, one column per
// minute, split by agent. agents stack in a fixed order (known ones first,
// unknown ones folded into "other") so a color always means the same agent.

export const PULSE_MINUTES = 30;
export const OTHER_AGENT = "other";
/** keeps a quiet fleet from drawing full-height bars out of one event */
export const FLEET_SCALE_FLOOR = 10;

export type FleetSeries = (typeof KNOWN_AGENTS)[number] | typeof OTHER_AGENT;

export const SERIES_ORDER: readonly FleetSeries[] = [...KNOWN_AGENTS, OTHER_AGENT];

export interface FleetColumn {
  /** minutes before now; the last column is 0 */
  minutesAgo: number;
  total: number;
  /** events per series, only series with events, in stack order */
  parts: { series: FleetSeries; value: number }[];
}

export interface FleetStack {
  columns: FleetColumn[];
  /** series with any events in the window, in stack order */
  series: FleetSeries[];
  peak: number;
  total: number;
}

export function seriesOf(agent: AgentKind): FleetSeries {
  return SERIES_ORDER.find((s) => s === agent && s !== OTHER_AGENT) ?? OTHER_AGENT;
}

// pulses are oldest first; a short one lines up with the right (newest) edge
function valueAt(pulse: readonly number[], column: number): number {
  const index = pulse.length - PULSE_MINUTES + column;
  const value = index >= 0 ? pulse[index] : 0;
  return typeof value === "number" && Number.isFinite(value) ? Math.max(0, value) : 0;
}

export function stackPulses(sessions: readonly Session[]): FleetStack {
  const sums = SERIES_ORDER.map(() => new Array<number>(PULSE_MINUTES).fill(0));
  for (const session of sessions) {
    const row = sums[SERIES_ORDER.indexOf(seriesOf(session.agent))]!;
    for (let col = 0; col < PULSE_MINUTES; col++) row[col]! += valueAt(session.pulse, col);
  }

  const columns: FleetColumn[] = [];
  for (let col = 0; col < PULSE_MINUTES; col++) {
    const parts = SERIES_ORDER.flatMap((series, i) => {
      const value = sums[i]![col]!;
      return value > 0 ? [{ series, value }] : [];
    });
    columns.push({ minutesAgo: PULSE_MINUTES - 1 - col, total: parts.reduce((t, p) => t + p.value, 0), parts });
  }

  const series = SERIES_ORDER.filter((_, i) => sums[i]!.some((v) => v > 0));
  const total = columns.reduce((t, c) => t + c.total, 0);
  return { columns, series, peak: Math.max(0, ...columns.map((c) => c.total)), total };
}

/** the busiest minute; the most recent one wins a tie. null when the window is empty */
export function busiestColumn(stack: FleetStack): FleetColumn | null {
  let best: FleetColumn | null = null;
  for (const column of stack.columns) if (column.total > 0 && (!best || column.total >= best.total)) best = column;
  return best;
}
