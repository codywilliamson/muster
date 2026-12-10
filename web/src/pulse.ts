// turns the 30-minute pulse into svg path data for a small sparkline.
// a floor on the scale keeps one stray event from looking like a storm.

export const PULSE_SCALE_FLOOR = 8;

export interface PulsePaths {
  line: string;
  area: string;
}

const round = (n: number): number => Math.round(n * 10) / 10;

export function pulsePaths(pulse: readonly number[], width: number, height: number, inset = 1): PulsePaths {
  const values = pulse.length > 0 ? pulse : [0];
  const peak = Math.max(PULSE_SCALE_FLOOR, ...values);
  const usable = height - inset * 2;
  const step = values.length > 1 ? width / (values.length - 1) : 0;
  const points = values.map((v, i) => {
    const x = round(values.length > 1 ? i * step : width / 2);
    const y = round(inset + usable - (Math.max(0, v) / peak) * usable);
    return `${x},${y}`;
  });
  const line = `M${points.join("L")}`;
  const lastX = values.length > 1 ? width : round(width / 2);
  const firstX = values.length > 1 ? 0 : round(width / 2);
  const area = `${line}L${lastX},${height}L${firstX},${height}Z`;
  return { line, area };
}

/** total events in the window; used for the sparkline's accessible label */
export function pulseTotal(pulse: readonly number[]): number {
  return pulse.reduce((sum, v) => sum + Math.max(0, v), 0);
}
