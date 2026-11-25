import { createContext, useContext, useEffect, useState, type ReactNode } from "react";
import { api, loadDesktopConfig, ping, setApiBase, storeToken } from "@/api";

export type User = { id: string; name: string; email: string; role: "owner" | "admin" | "counter" | "technician" };

type SessionValue = {
  ready: boolean;
  user: User | null;
  online: boolean;
  setupNeeded: boolean;
  browserPreview: boolean;
  protectedStorage: boolean;
  refreshSetup: () => Promise<void>;
  signIn: (email: string, password: string) => Promise<void>;
  setupOwner: (name: string, email: string, password: string) => Promise<void>;
  signOut: () => Promise<void>;
};

const SessionContext = createContext<SessionValue | null>(null);

export function SessionProvider({ children }: { children: ReactNode }) {
  const [ready, setReady] = useState(false);
  const [user, setUser] = useState<User | null>(null);
  const [online, setOnline] = useState(false);
  const [setupNeeded, setSetupNeeded] = useState(false);
  const [browserPreview, setBrowserPreview] = useState(false);
  const [protectedStorage, setProtectedStorage] = useState(false);

  async function refreshSetup() {
    const status = await api<{ needed: boolean }>("/api/setup");
    setSetupNeeded(status.needed);
  }

  useEffect(() => {
    let stop = false;
    void (async () => {
      const storage = await loadDesktopConfig();
      if (stop) return;
      setBrowserPreview(storage.browserPreview);
      setProtectedStorage(storage.protectedStorage);
      const up = await ping();
      setOnline(up);
      if (up) {
        try {
          await refreshSetup();
          const me = await api<{ user: User }>("/api/auth/me");
          setUser(me.user);
        } catch {
          setUser(null);
        }
      }
      setReady(true);
    })();
    const timer = window.setInterval(() => {
      void ping().then(setOnline);
    }, 4000);
    return () => {
      stop = true;
      window.clearInterval(timer);
    };
  }, []);

  async function signIn(email: string, password: string) {
    const result = await api<{ token: string; user: User }>("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ email, password }),
    });
    await storeToken(result.token);
    setUser(result.user);
    setSetupNeeded(false);
  }

  async function setupOwner(name: string, email: string, password: string) {
    await api("/api/setup", { method: "POST", body: JSON.stringify({ name, email, password }) });
    await signIn(email, password);
  }

  async function signOut() {
    try {
      await api("/api/auth/logout", { method: "POST" });
    } catch {
      /* The local session is still cleared. */
    }
    await storeToken(null);
    setUser(null);
  }

  const value: SessionValue = { ready, user, online, setupNeeded, browserPreview, protectedStorage, refreshSetup, signIn, setupOwner, signOut, };
  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}

export function useSession() {
  const value = useContext(SessionContext);
  if (!value) throw new Error("Session missing");
  return value;
}

export async function saveApiBase(next: string) {
  setApiBase(next);
  if (window.workshop) await window.workshop.settingsSet({ apiBase: next });
}
