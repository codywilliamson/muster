import type { Session } from "./roster.ts";

/** the title, or the project when the agent hasn't named the session */
export function displayTitle(session: Session): string {
  const title = session.title.trim();
  return title.length > 0 ? title : session.project;
}

/** true when the title carries information beyond the project name */
export function hasOwnTitle(session: Session): boolean {
  return displayTitle(session) !== session.project;
}

// "claude-sonnet-5-5" -> "sonnet 5.5", "claude-fable-5-2" -> "fable 5.2", "gpt-5.4" stays.
export function compactModel(model: string | null): string | null {
  if (model === null || model.trim() === "") return null;
  // opencode-style "provider/model" ids: the provider is noise on a strip
  const bare = model.slice(model.lastIndexOf("/") + 1);
  const claude = /^claude-([a-z]+)-(\d+)(?:-(\d+))?/i.exec(bare);
  if (claude) {
    const [, family = "", major = "", minor] = claude;
    return minor ? `${family} ${major}.${minor}` : `${family} ${major}`;
  }
  // cursor-style "claude-4.5-sonnet-thinking" and "claude-3-5-sonnet-20241022"
  const claudeFirst = /^claude-(\d+)(?:[-.](\d{1,2}))?-([a-z]+)/i.exec(bare);
  if (claudeFirst) {
    const [, major = "", minor, family = ""] = claudeFirst;
    return minor ? `${family} ${major}.${minor}` : `${family} ${major}`;
  }
  return bare;
}

// 91755 -> "92k", 1200000 -> "1.2M", 640 -> "640"
export function compactTokens(tokens: number): string {
  if (tokens < 1000) return String(tokens);
  if (tokens < 1_000_000) return `${Math.round(tokens / 1000)}k`;
  return `${(tokens / 1_000_000).toFixed(1).replace(/\.0$/, "")}M`;
}

export interface ContextFill {
  text: string;
  /** 0..1 when the window is known, otherwise null */
  ratio: number | null;
}

export function contextFill(session: Session): ContextFill | null {
  const { context_tokens: tokens, context_window: window } = session;
  if (tokens === null) return null;
  if (window === null || window <= 0) return { text: `${compactTokens(tokens)} tok`, ratio: null };
  const ratio = Math.min(1, tokens / window);
  return { text: `${compactTokens(tokens)} / ${compactTokens(window)}`, ratio };
}

export const CONTEXT_PRESSURE_RATIO = 0.85;

/** "context 91%" once the window is nearly full, otherwise null */
export function contextPressure(session: Session): string | null {
  const fill = contextFill(session);
  if (fill === null || fill.ratio === null || fill.ratio < CONTEXT_PRESSURE_RATIO) return null;
  return `context ${Math.floor(fill.ratio * 100)}%`;
}
