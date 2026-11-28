import { isJobBarcode, pushScanKey, type ScanBuffer } from "@workshop/domain";
import { FormEvent, useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Customers } from "@/screens/Customers";
import { Inventory } from "@/screens/Inventory";
import { Jobs } from "@/screens/Jobs";
import { Pos } from "@/screens/Pos";
import { Quotes } from "@/screens/Quotes";
import { Settings } from "@/screens/Settings";
import { Ticket } from "@/screens/Ticket";
import { saveApiBase, useSession } from "@/session";

function useHash() {
  const [hash, setHash] = useState(window.location.hash || "#/jobs");
  useEffect(() => {
    const onChange = () => setHash(window.location.hash || "#/jobs");
    window.addEventListener("hashchange", onChange);
    return () => window.removeEventListener("hashchange", onChange);
  }, []);
  return hash;
}

export function App() {
  const session = useSession();
  const hash = useHash();
  if (!session.ready) return <p className="p-8">Checking the workshop server…</p>;
  if (!session.user) return <Gate />;
  return <Shell hash={hash} />;
}

function Gate() {
  const session = useSession();
  const [mode, setMode] = useState<"sign-in" | "setup">(session.setupNeeded ? "setup" : "sign-in");
  const [error, setError] = useState("");
  const [pending, setPending] = useState(false);
  const [apiBase, setApiBase] = useState("");
  const [savingBase, setSavingBase] = useState(false);

  useEffect(() => {
    setMode(session.setupNeeded ? "setup" : "sign-in");
  }, [session.setupNeeded]);

  useEffect(() => {
    void (async () => {
      if (window.workshop) {
        const settings = await window.workshop.settingsGet();
        setApiBase(settings.apiBase);
        return;
      }
      setApiBase(localStorage.getItem("workshop.apiBase") || (window.location.port === "4782" ? "http://127.0.0.1:4781" : window.location.origin));
    })();
  }, []);

  async function onSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
    setPending(true);
    setError("");
    try {
      if (mode === "setup") {
        await session.setupOwner(String(data.get("name") || ""), String(data.get("email") || ""), String(data.get("password") || ""));
      } else {
        await session.signIn(String(data.get("email") || ""), String(data.get("password") || ""));
      }
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "Sign-in failed.");
    } finally {
      setPending(false);
    }
  }

  async function onSaveServer(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSavingBase(true);
    setError("");
    try {
      await saveApiBase(apiBase.trim());
      window.location.reload();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "The server address was not saved.");
      setSavingBase(false);
    }
  }

  return (
    <main className="mx-auto flex min-h-screen max-w-md flex-col justify-center px-4">
      <p className="text-sm text-[#526070]">TechBench NQ · Townsville</p>
      <h1 className="mb-2 text-3xl font-semibold">{mode === "setup" ? "Create the owner account" : "Sign in to Workshop OS"}</h1>
      <p className="mb-6 text-[#526070]">
        {mode === "setup"
          ? "There is no default password. This account publishes repair terms, changes pricing, and opens reports."
          : "Use the account created for you. Counter, bench, and owner each sign in as themselves."}
      </p>
      {!session.online ? (
        <form className="mb-4 grid gap-2 rounded-md bg-[#fff4e5] p-3" onSubmit={onSaveServer}>
          <p>The workshop server is not connected. Enter its address, then try again.</p>
          <label>Server address<Input value={apiBase} onChange={(event) => setApiBase(event.target.value)} placeholder="http://192.168.1.10:4781" required /></label>
          <Button type="submit" variant="secondary" disabled={savingBase}>{savingBase ? "Saving…" : "Save server address"}</Button>
        </form>
      ) : null}
      <form className="grid gap-3" onSubmit={onSubmit}>
        {mode === "setup" ? <label>Your name<Input name="name" required autoComplete="name" /></label> : null}
        <label>Email<Input name="email" type="email" required autoComplete="username" /></label>
        <label>Password<Input name="password" type="password" required minLength={10} autoComplete={mode === "setup" ? "new-password" : "current-password"} /></label>
        {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
        <Button type="submit" disabled={pending || !session.online}>{pending ? "Working…" : mode === "setup" ? "Create owner and sign in" : "Sign in"}</Button>
      </form>
    </main>
  );
}

function Shell({ hash }: { hash: string }) {
  const session = useSession();
  const path = hash.replace(/^#/, "") || "/jobs";
  const section = path.split("/")[1] || "jobs";
  return (
    <div className="shell">
      <nav className="sidebar" aria-label="Main">
        <div className="px-3 pb-2">
          <strong>Workshop OS</strong>
          <div className="text-sm text-[#c5ceda]">TechBench NQ</div>
        </div>
        <a href="#/jobs/new" aria-current={path.startsWith("/jobs/new") ? "page" : undefined}>New repair</a>
        <a href="#/jobs" aria-current={section === "jobs" && !path.startsWith("/jobs/new") ? "page" : undefined}>Jobs</a>
        <a href="#/quotes" aria-current={section === "quotes" ? "page" : undefined}>Quotes</a>
        <a href="#/customers" aria-current={section === "customers" ? "page" : undefined}>Customers</a>
        <a href="#/inventory" aria-current={section === "inventory" ? "page" : undefined}>Inventory</a>
        <a href="#/pos" aria-current={section === "pos" ? "page" : undefined}>POS</a>
        <a href="#/settings" aria-current={section === "settings" ? "page" : undefined}>Settings</a>
        <div className="mt-auto px-3 pt-4 text-sm">
          <div>{session.user?.name}</div>
          <div className="text-[#c5ceda]">{roleLabel(session.user?.role)}</div>
          <Button variant="ghost" className="mt-2 px-0 text-white" onClick={() => void session.signOut()}>Sign out</Button>
        </div>
      </nav>
      <div className="workspace">
        <Connection />
        <ScanBar />
        <Screen path={path} />
      </div>
    </div>
  );
}

function roleLabel(role?: string) {
  if (role === "owner") return "Owner";
  if (role === "admin") return "Admin";
  if (role === "counter") return "Counter staff";
  if (role === "technician") return "Technician";
  return role ?? "";
}

function Connection() {
  const session = useSession();
  if (!session.online) {
    return (
      <p className="mb-3 rounded-md bg-[#fff4e5] p-3">
        Offline. Showing cached jobs and customers.
        {session.sync.pending > 0
          ? ` ${session.sync.pending} change${session.sync.pending === 1 ? "" : "s"} will sync when the server answers again.`
          : " Notes, tray moves, checks, and timer actions can be queued."}
        {" "}Payments, Square, SMS, quotes, and POS need a live server.
      </p>
    );
  }
  if (session.sync.syncing) {
    return <p className="mb-3 rounded-md bg-[#e8f1ff] p-3">Syncing queued changes with the workshop server…</p>;
  }
  if (session.sync.lastError) {
    return <p className="mb-3 rounded-md bg-[#fff4e5] p-3">Sync paused: {session.sync.lastError} Remaining queued changes stay on this PC until that is fixed.</p>;
  }
  if (session.sync.pending > 0) {
    return <p className="mb-3 rounded-md bg-[#e8f1ff] p-3">{session.sync.pending} queued change{session.sync.pending === 1 ? "" : "s"} waiting to sync.</p>;
  }
  if (session.browserPreview) {
    return <p className="mb-3 rounded-md bg-[#e8f1ff] p-3">Browser preview. This session is not stored with Windows protected storage. Open the installed Workshop OS window on the counter PC for that.</p>;
  }
  if (!session.protectedStorage) {
    return <p className="mb-3 rounded-md bg-[#fff4e5] p-3">Windows protected storage is unavailable, so this sign-in stays in memory until you sign out or close the app.</p>;
  }
  return null;
}

function ScanBar() {
  function go(code: string) {
    const value = code.trim();
    if (!value) return;
    if (isJobBarcode(value)) {
      window.location.hash = `#/jobs/${encodeURIComponent(value)}`;
      return;
    }
    window.dispatchEvent(new CustomEvent("workshop-scan", { detail: value }));
  }

  useEffect(() => {
    let buffer: ScanBuffer = { text: "", lastAt: 0 };
    const onKey = (event: KeyboardEvent) => {
      const target = event.target as HTMLElement | null;
      if (target && (target.tagName === "INPUT" || target.tagName === "TEXTAREA" || target.tagName === "SELECT")) return;
      const result = pushScanKey(buffer, event.key, Date.now());
      buffer = result.buffer;
      if (result.complete) go(result.complete);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  return (
    <form
      className="mb-4 flex gap-2"
      onSubmit={(event) => {
        event.preventDefault();
        const value = String(new FormData(event.currentTarget).get("scan") || "");
        event.currentTarget.reset();
        go(value);
      }}
    >
      <label className="sr-only" htmlFor="scan">Scan or type a job number or SKU</label>
      <Input id="scan" name="scan" placeholder="Scan a job label or part barcode" autoComplete="off" />
      <Button type="submit" variant="secondary">Open</Button>
    </form>
  );
}

function Screen({ path }: { path: string }) {
  const job = path.match(/^\/jobs\/(?!new$|schedule$)([^/]+)$/);
  if (path.startsWith("/jobs/new") || path === "/jobs" || path.startsWith("/jobs/schedule")) return <Jobs path={path} />;
  if (job?.[1]) return <Ticket id={decodeURIComponent(job[1])} />;
  if (path.startsWith("/quotes")) return <Quotes />;
  if (path.startsWith("/customers")) return <Customers path={path} />;
  if (path.startsWith("/inventory")) return <Inventory path={path} />;
  if (path.startsWith("/pos")) return <Pos />;
  if (path.startsWith("/settings")) return <Settings path={path} />;
  return <Jobs path="/jobs" />;
}
