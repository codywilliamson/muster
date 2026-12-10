import { sessionKey, type Session } from "./roster.ts";

// groups sessions into project clusters and, inside each, into workspaces.
//
// the rule, kept deliberately simple:
//   - same workspace: equal cwd (after normalizing slashes, case on windows paths)
//   - same project: equal `project` (leaf folder name, case-insensitive), or
//     one cwd sits in a dot folder inside the other (repo/.worktrees/feature,
//     repo/.claude/worktrees/x). a plain subfolder does not count: an umbrella
//     folder like ~/src would otherwise swallow every project under it.
// sessions joined by either rule, directly or through a third, share a cluster.

export interface Workspace {
  /** normalized cwd */
  key: string;
  sessions: Session[];
}

export interface Cluster {
  key: string;
  /** the project name of the root-most folder in the cluster */
  name: string;
  /** every session, ordered by workspace, then start time, then key */
  sessions: Session[];
  workspaces: Workspace[];
}

const WINDOWS_PATH = /^[a-z]:[\\/]|\\/i;

export function normalizePath(cwd: string): string {
  const slashed = cwd.trim().replace(/\\/g, "/").replace(/\/+$/, "");
  return WINDOWS_PATH.test(cwd) ? slashed.toLowerCase() : slashed;
}

const HIDDEN_FOLDER_PREFIX = ".";

export function isNestedWorktree(repo: string, child: string): boolean {
  return repo.length > 0 && child.startsWith(`${repo}/${HIDDEN_FOLDER_PREFIX}`);
}

function sameProject(a: Session, b: Session): boolean {
  const projectA = a.project.trim().toLowerCase();
  if (projectA !== "" && projectA === b.project.trim().toLowerCase()) return true;
  const cwdA = normalizePath(a.cwd);
  const cwdB = normalizePath(b.cwd);
  return cwdA === cwdB || isNestedWorktree(cwdA, cwdB) || isNestedWorktree(cwdB, cwdA);
}

const startedMs = (s: Session): number => (s.started_at === null ? Number.MAX_SAFE_INTEGER : Date.parse(s.started_at) || 0);

function compareInCluster(a: Session, b: Session): number {
  const byFolder = normalizePath(a.cwd).localeCompare(normalizePath(b.cwd));
  return byFolder || startedMs(a) - startedMs(b) || sessionKey(a).localeCompare(sessionKey(b));
}

function rootOf(sessions: readonly Session[]): Session {
  // shortest path is the repo root when one folder holds another; ties go alphabetical
  return [...sessions].sort((a, b) => {
    const pa = normalizePath(a.cwd);
    const pb = normalizePath(b.cwd);
    return pa.length - pb.length || pa.localeCompare(pb);
  })[0]!;
}

function groupWorkspaces(sessions: readonly Session[]): Workspace[] {
  const byKey = new Map<string, Session[]>();
  for (const session of sessions) {
    const key = normalizePath(session.cwd);
    const list = byKey.get(key) ?? [];
    list.push(session);
    byKey.set(key, list);
  }
  return [...byKey].map(([key, list]) => ({ key, sessions: list }));
}

/** clusters in alphabetical order, so a state change never moves a cluster */
export function deriveClusters(sessions: readonly Session[]): Cluster[] {
  const parent = sessions.map((_, i) => i);
  const find = (i: number): number => {
    while (parent[i] !== i) i = parent[i] = parent[parent[i]!]!;
    return i;
  };
  for (let i = 0; i < sessions.length; i++) {
    for (let j = i + 1; j < sessions.length; j++) {
      if (sameProject(sessions[i]!, sessions[j]!)) parent[find(j)] = find(i);
    }
  }

  const groups = new Map<number, Session[]>();
  sessions.forEach((session, i) => {
    const root = find(i);
    const list = groups.get(root) ?? [];
    list.push(session);
    groups.set(root, list);
  });

  const clusters = [...groups.values()].map((members): Cluster => {
    const ordered = [...members].sort(compareInCluster);
    const root = rootOf(ordered);
    return {
      key: normalizePath(root.cwd) || sessionKey(root),
      name: root.project.trim() || root.cwd,
      sessions: ordered,
      workspaces: groupWorkspaces(ordered),
    };
  });
  return clusters.sort((a, b) => a.name.toLowerCase().localeCompare(b.name.toLowerCase()) || a.key.localeCompare(b.key));
}
