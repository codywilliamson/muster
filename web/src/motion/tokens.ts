// the motion tokens from tokens.css, as numbers the Web Animations API can use.
// css is the source of truth; the fallbacks only cover a stylesheet that failed to load.

export interface MotionTokens {
  press: number;
  fast: number;
  base: number;
  move: number;
  slow: number;
  signal: number;
  stagger: number;
  easeOut: string;
  easeMove: string;
  easeExit: string;
  shift1: number;
  shift2: number;
  shift3: number;
}

const FALLBACK: MotionTokens = {
  press: 80,
  fast: 130,
  base: 220,
  move: 340,
  slow: 400,
  signal: 1400,
  stagger: 24,
  easeOut: "cubic-bezier(0.16, 1, 0.3, 1)",
  easeMove: "cubic-bezier(0.3, 0, 0.1, 1)",
  easeExit: "cubic-bezier(0.4, 0, 1, 1)",
  shift1: 4,
  shift2: 8,
  shift3: 16,
};

/** "220ms", "0.22s" or ".2s" as milliseconds */
export function parseMs(value: string, fallback: number): number {
  const match = /^\s*(-?\d*\.?\d+)(ms|s)\s*$/.exec(value);
  if (!match) return fallback;
  const amount = Number(match[1]);
  return match[2] === "s" ? amount * 1000 : amount;
}

export function parsePx(value: string, fallback: number): number {
  const match = /^\s*(-?\d*\.?\d+)px\s*$/.exec(value);
  return match ? Number(match[1]) : fallback;
}

export function readMotionTokens(read: (name: string) => string): MotionTokens {
  const ease = (name: string, fallback: string): string => read(name).trim() || fallback;
  return {
    press: parseMs(read("--dur-press"), FALLBACK.press),
    fast: parseMs(read("--dur-fast"), FALLBACK.fast),
    base: parseMs(read("--dur-base"), FALLBACK.base),
    move: parseMs(read("--dur-move"), FALLBACK.move),
    slow: parseMs(read("--dur-slow"), FALLBACK.slow),
    signal: parseMs(read("--dur-signal"), FALLBACK.signal),
    stagger: parseMs(read("--stagger"), FALLBACK.stagger),
    easeOut: ease("--ease-out", FALLBACK.easeOut),
    easeMove: ease("--ease-move", FALLBACK.easeMove),
    easeExit: ease("--ease-exit", FALLBACK.easeExit),
    shift1: parsePx(read("--shift-1"), FALLBACK.shift1),
    shift2: parsePx(read("--shift-2"), FALLBACK.shift2),
    shift3: parsePx(read("--shift-3"), FALLBACK.shift3),
  };
}

let cached: MotionTokens | null = null;

/** read once and kept; `forgetMotionTokens` clears it when the reduced-motion setting flips */
export function motionTokens(): MotionTokens {
  if (cached) return cached;
  const style = getComputedStyle(document.documentElement);
  cached = readMotionTokens((name) => style.getPropertyValue(name));
  return cached;
}

export function forgetMotionTokens(): void {
  cached = null;
}
