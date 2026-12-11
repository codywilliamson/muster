// whether desktop notifications can work here, and a short reason when not

export interface NotifyFacts {
  hasApi: boolean;
  secure: boolean;
  permission: NotificationPermission;
}

export function notifyBlockedReason(facts: NotifyFacts): string | null {
  if (!facts.secure) return "needs localhost or https";
  if (!facts.hasApi) return "not supported in this browser";
  if (facts.permission === "denied") return "blocked in browser settings";
  return null;
}

export function readNotifyFacts(): NotifyFacts {
  const hasApi = typeof Notification !== "undefined";
  return { hasApi, secure: window.isSecureContext, permission: hasApi ? Notification.permission : "default" };
}
