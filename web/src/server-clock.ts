// ages are measured against the server's clock, so a viewer on another machine
// with a skewed clock still sees the right "for 3m" and the right bay.
// generated_at is at most one poll old when an event arrives, which is close enough.

/** server time minus local time, measured when a roster arrives. 0 when generated_at is unreadable */
export function clockOffset(generatedAt: string, receivedAt: number): number {
  const server = Date.parse(generatedAt);
  return Number.isNaN(server) ? 0 : server - receivedAt;
}

/** the local clock moved onto the server's timeline */
export function serverNow(localNow: number, offset: number): number {
  return localNow + offset;
}
