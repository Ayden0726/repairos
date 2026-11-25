export type TimerSession = {
  id: string;
  technicianId: string;
  jobId: string;
  startedAt: string;
  pausedAt: string | null;
  endedAt: string | null;
};

export class TimerOverlapError extends Error {
  constructor() {
    super("This technician already has an active timer.");
    this.name = "TimerOverlapError";
  }
}

export function activeTimer(sessions: TimerSession[], technicianId: string): TimerSession | undefined {
  return sessions.find((session) => session.technicianId === technicianId && session.endedAt == null && session.pausedAt == null);
}

export function startTimer(sessions: TimerSession[], session: TimerSession): TimerSession[] {
  if (activeTimer(sessions, session.technicianId)) throw new TimerOverlapError();
  return [...sessions, session];
}

export function pauseTimer(sessions: TimerSession[], sessionId: string, at: string): TimerSession[] {
  return sessions.map((session) => (session.id === sessionId ? { ...session, pausedAt: at } : session));
}

export function resumeTimer(sessions: TimerSession[], sessionId: string): TimerSession[] {
  const target = sessions.find((session) => session.id === sessionId);
  if (!target) throw new Error("timer not found");
  if (activeTimer(sessions, target.technicianId)) throw new TimerOverlapError();
  return sessions.map((session) => (session.id === sessionId ? { ...session, pausedAt: null } : session));
}

/** Bench time excludes paused gaps. Waiting time is not included. */
export function benchSeconds(sessions: TimerSession[], jobId: string, nowIso: string): number {
  const now = Date.parse(nowIso);
  let total = 0;
  for (const session of sessions) {
    if (session.jobId !== jobId) continue;
    const start = Date.parse(session.startedAt);
    const end = session.endedAt
      ? Date.parse(session.endedAt)
      : session.pausedAt
        ? Date.parse(session.pausedAt)
        : now;
    if (Number.isFinite(start) && Number.isFinite(end) && end > start) total += Math.floor((end - start) / 1000);
  }
  return total;
}
