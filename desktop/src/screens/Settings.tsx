import { DRAFT_REPAIR_TERMS, formatAud } from "@workshop/domain";
import { FormEvent, useEffect, useState } from "react";
import { api } from "@/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { dollarsToCents, formatDate } from "@/format";
import { saveApiBase, useSession } from "@/session";

type Preset = {
  id: string;
  device_model: string;
  repair_type: string;
  part_grade?: string;
  labour_cents: number;
  estimated_minutes: number;
};

type SettingsPayload = {
  shop: { name: string; address: string; phone: string; email: string; abn: string };
  pricing: { shopMarkupBps?: number; gstRegistered?: boolean; gstRateBps?: number; defaultLabourCents: number };
  diagnostic: { feeCents: number; policy: string };
  notices: { refurbishedPractice: boolean; dataLoss: string; refurbished: string };
  terms: { draft: { body: string } | null; published: { version: number; published_at: string }[] };
  square: { mode: string; liveTerminalEnabled: boolean; accountVerifiedAt: string | null; terminalTestedAt: string | null };
  presets?: Preset[];
  integrations?: {
    sms: { provider: string; apiUrl: string; from: string; accountSid: string; configured: boolean; hint: string };
    imei: { provider: string; apiUrl: string; configured: boolean; hint: string };
  };
  user: { role: string };
};

export function Settings({ path }: { path: string }) {
  const tab = path.split("/")[2] || "shop";
  const session = useSession();
  const owner = session.user?.role === "owner";
  return (
    <section>
      <h1 className="mb-3 text-2xl font-semibold">Settings</h1>
      <div className="mb-4 flex flex-wrap gap-2">
        {[
          ["shop", "Shop"],
          ["pricing", "Pricing"],
          ["services", "Services"],
          ["integrations", "API keys"],
          ["terms", "Repair terms"],
          ["people", "People"],
          ["board", "Waiting board"],
          ["square", "Square"],
          ["printers", "Printers"],
          ["backup", "Backup"],
          ...(owner ? [["reports", "Reports"]] : []),
        ].map(([id, label]) => (
          <Button key={id} variant={tab === id ? "default" : "secondary"} onClick={() => (window.location.hash = `#/settings/${id}`)}>{label}</Button>
        ))}
      </div>
      {tab === "pricing" ? <Pricing /> : null}
      {tab === "services" ? <Services /> : null}
      {tab === "integrations" ? <Integrations /> : null}
      {tab === "terms" ? <Terms /> : null}
      {tab === "people" ? <People /> : null}
      {tab === "board" ? <WaitingBoardPair /> : null}
      {tab === "square" ? <Square /> : null}
      {tab === "printers" ? <Printers /> : null}
      {tab === "backup" ? <Backup /> : null}
      {tab === "reports" && owner ? <Reports /> : null}
      {tab === "shop" ? <Shop /> : null}
    </section>
  );
}

function useSettings() {
  const [data, setData] = useState<SettingsPayload | null>(null);
  const [error, setError] = useState("");
  function load() {
    void api<SettingsPayload>("/api/settings").then(setData).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Settings failed."));
  }
  useEffect(() => { load(); }, []);
  return { data, error, load, setError };
}

function Shop() {
  const session = useSession();
  const { data, error, load, setError } = useSettings();
  const [base, setBase] = useState("");
  useEffect(() => {
    void (window.workshop
      ? window.workshop.settingsGet().then((settings) => setBase(settings.apiBase))
      : setBase(localStorage.getItem("workshop.apiBase") || (window.location.port === "4782" ? "http://127.0.0.1:4781" : window.location.origin)));
  }, []);
  if (!data) return <p>{error || "Loading…"}</p>;
  return (
    <form className="card grid max-w-xl gap-3" onSubmit={(event) => {
      event.preventDefault();
      const form = new FormData(event.currentTarget);
      void saveApiBase(base);
      void api("/api/settings/shop", { method: "PUT", body: JSON.stringify({ name: String(form.get("name")), address: String(form.get("address")), phone: String(form.get("phone")), email: String(form.get("email")), abn: String(form.get("abn")) }) }).then(load).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Not saved."));
    }}>
      <h2 className="font-semibold">Shop</h2>
      <label>Server address<Input value={base} onChange={(event) => setBase(event.target.value)} /></label>
      <label>Name<Input name="name" defaultValue={data.shop.name} /></label>
      <label>Address<Input name="address" defaultValue={data.shop.address} /></label>
      <label>Phone<Input name="phone" defaultValue={data.shop.phone} /></label>
      <label>Email<Input name="email" defaultValue={data.shop.email} /></label>
      <label>ABN<Input name="abn" defaultValue={data.shop.abn} /></label>
      {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
      <Button type="submit" disabled={!session.online}>Save</Button>
    </form>
  );
}

function Pricing() {
  const session = useSession();
  const { data, error, load, setError } = useSettings();
  if (!data) return <p>{error || "Loading…"}</p>;
  const owner = session.user?.role === "owner";
  return (
    <div className="grid max-w-xl gap-4">
      <form className="card grid gap-3" onSubmit={(event) => {
        event.preventDefault();
        const form = new FormData(event.currentTarget);
        void api("/api/settings/pricing", { method: "PUT", body: JSON.stringify({ shopMarkupBps: Math.round(Number(form.get("markup")) * 100), gstRegistered: form.get("gst") === "on", gstRateBps: 1000, defaultLabourCents: dollarsToCents(String(form.get("labour"))) }) }).then(load).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Pricing was not saved."));
      }}>
        <h2 className="font-semibold">Pricing</h2>
        <p>The shop starts at a 10% parts markup. Priority is a manual selling price, then the part markup, then the category markup, then this shop default. Issued quotes keep their prices.</p>
        <label>Shop markup percent<Input name="markup" defaultValue={String((data.pricing.shopMarkupBps ?? 1000) / 100)} disabled={!owner} /></label>
        <label>Default labour, dollars<Input name="labour" defaultValue={(data.pricing.defaultLabourCents / 100).toFixed(2)} disabled={!owner} /></label>
        <label className="flex items-center gap-2"><input name="gst" type="checkbox" defaultChecked={data.pricing.gstRegistered !== false} disabled={!owner} /> GST registered. Prices shown to customers include GST.</label>
        {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
        <Button type="submit" disabled={!owner || !session.online}>Save pricing</Button>
      </form>
      <form className="card grid gap-3" onSubmit={(event) => {
        event.preventDefault();
        const form = new FormData(event.currentTarget);
        void api("/api/settings/diagnostic", { method: "PUT", body: JSON.stringify({ feeCents: dollarsToCents(String(form.get("fee"))), policy: String(form.get("policy")) }) }).then(load);
      }}>
        <h2 className="font-semibold">Diagnostic fee</h2>
        <p>Current fee {formatAud(data.diagnostic.feeCents)}. Policy: {data.diagnostic.policy === "apply_to_repair" ? "apply the amount actually paid toward the approved repair" : "keep separate"}.</p>
        <Input name="fee" defaultValue={(data.diagnostic.feeCents / 100).toFixed(2)} />
        <select name="policy" className="h-11 rounded-md border border-[#c5ceda] px-3" defaultValue={data.diagnostic.policy}>
          <option value="apply_to_repair">Apply a paid diagnostic fee to the approved repair</option>
          <option value="keep_separate">Keep the diagnostic fee separate</option>
        </select>
        <Button type="submit" disabled={!owner || !session.online}>Save diagnostic policy</Button>
      </form>
    </div>
  );
}

function Services() {
  const session = useSession();
  const { data, error, load, setError } = useSettings();
  const [message, setMessage] = useState("");
  if (!data) return <p>{error || "Loading…"}</p>;
  const canEdit = session.user?.role === "owner" || session.user?.role === "admin";
  const presets = data.presets ?? [];
  return (
    <div className="grid max-w-xl gap-4">
      <form
        className="card grid gap-3"
        onSubmit={(event) => {
          event.preventDefault();
          const form = new FormData(event.currentTarget);
          void api("/api/presets", {
            method: "POST",
            body: JSON.stringify({
              deviceModel: String(form.get("model")),
              repairType: String(form.get("repair")),
              partGrade: String(form.get("grade") || ""),
              labourCents: dollarsToCents(String(form.get("labour"))),
              estimatedMinutes: Number(form.get("minutes") || 45),
            }),
          })
            .then(() => {
              setMessage("Service saved.");
              event.currentTarget.reset();
              load();
            })
            .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Not saved."));
        }}
      >
        <h2 className="font-semibold">Repair services &amp; prices</h2>
        <p className="text-sm text-[#526070]">These labour prices appear when quoting and on the POS repair list.</p>
        <label>Device model<Input name="model" required placeholder="iPhone 13" disabled={!canEdit} /></label>
        <label>Repair type<Input name="repair" required placeholder="Screen replacement" disabled={!canEdit} /></label>
        <label>Part grade (optional)<Input name="grade" placeholder="Soft OLED" disabled={!canEdit} /></label>
        <label>Labour $<Input name="labour" required placeholder="129.00" disabled={!canEdit} /></label>
        <label>Minutes<Input name="minutes" defaultValue="45" disabled={!canEdit} /></label>
        {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
        {message ? <p>{message}</p> : null}
        <Button type="submit" disabled={!canEdit || !session.online}>Add service</Button>
      </form>
      <div className="card grid gap-2">
        <h2 className="font-semibold">Current services</h2>
        {presets.length === 0 ? <p>No services yet.</p> : null}
        {presets.map((preset) => (
          <div key={preset.id} className="flex items-center justify-between gap-2">
            <span>
              {preset.device_model} · {preset.repair_type}
              {preset.part_grade ? ` · ${preset.part_grade}` : ""} · {formatAud(preset.labour_cents)} · {preset.estimated_minutes} min
            </span>
            <Button
              size="sm"
              variant="secondary"
              disabled={!canEdit || !session.online}
              onClick={() =>
                void api(`/api/presets/${preset.id}`, { method: "DELETE" })
                  .then(() => {
                    setMessage("Service removed.");
                    load();
                  })
                  .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Not deleted."))
              }
            >
              Delete
            </Button>
          </div>
        ))}
      </div>
    </div>
  );
}

function Integrations() {
  const session = useSession();
  const { data, error, load, setError } = useSettings();
  const [message, setMessage] = useState("");
  if (!data) return <p>{error || "Loading…"}</p>;
  const canEdit = session.user?.role === "owner" || session.user?.role === "admin";
  const sms = data.integrations?.sms;
  const imei = data.integrations?.imei;
  return (
    <div className="grid max-w-xl gap-4">
      <p className="text-sm text-[#526070]">
        Paste provider keys here to unlock SMS quotes/ready messages and IMEI lookup. Keys stay on the workshop server.
      </p>
      <form
        className="card grid gap-3"
        onSubmit={(event) => {
          event.preventDefault();
          const form = new FormData(event.currentTarget);
          const apiKey = String(form.get("smsKey") || "");
          void api("/api/settings/integrations/sms", {
            method: "PUT",
            body: JSON.stringify({
              provider: String(form.get("provider") || "generic"),
              apiUrl: String(form.get("smsUrl") || ""),
              from: String(form.get("smsFrom") || ""),
              accountSid: String(form.get("sid") || ""),
              apiKey: apiKey || undefined,
            }),
          })
            .then(() => {
              setMessage("SMS keys saved.");
              load();
            })
            .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Not saved."));
        }}
      >
        <h2 className="font-semibold">SMS provider</h2>
        <p className="text-sm text-[#526070]">
          {sms?.configured ? `Key on file (${sms.hint}). Leave blank to keep it.` : "No key yet — messages are simulated."}
        </p>
        <label>
          Provider
          <select name="provider" className="h-11 rounded-md border border-[#c5ceda] px-3" defaultValue={sms?.provider || "generic"} disabled={!canEdit}>
            <option value="generic">Generic HTTP (Bearer JSON POST)</option>
            <option value="twilio">Twilio</option>
          </select>
        </label>
        <label>API URL<Input name="smsUrl" defaultValue={sms?.apiUrl || ""} disabled={!canEdit} /></label>
        <label>From / sender<Input name="smsFrom" defaultValue={sms?.from || ""} disabled={!canEdit} /></label>
        <label>Twilio Account SID<Input name="sid" defaultValue={sms?.accountSid || ""} disabled={!canEdit} /></label>
        <label>API key / Auth token<Input name="smsKey" type="password" placeholder="Leave blank to keep" disabled={!canEdit} /></label>
        <Button type="submit" disabled={!canEdit || !session.online}>Save SMS keys</Button>
      </form>
      <form
        className="card grid gap-3"
        onSubmit={(event) => {
          event.preventDefault();
          const form = new FormData(event.currentTarget);
          const apiKey = String(form.get("imeiKey") || "");
          void api("/api/settings/integrations/imei", {
            method: "PUT",
            body: JSON.stringify({
              apiUrl: String(form.get("imeiUrl") || ""),
              apiKey: apiKey || undefined,
            }),
          })
            .then(() => {
              setMessage("IMEI keys saved.");
              load();
            })
            .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Not saved."));
        }}
      >
        <h2 className="font-semibold">IMEI lookup</h2>
        <p className="text-sm text-[#526070]">
          {imei?.configured ? `Key on file (${imei.hint}). Leave blank to keep it.` : "Add a GET API that accepts ?imei= or {imei} in the path."}
        </p>
        <label>API URL<Input name="imeiUrl" defaultValue={imei?.apiUrl || ""} disabled={!canEdit} /></label>
        <label>API key<Input name="imeiKey" type="password" placeholder="Leave blank to keep" disabled={!canEdit} /></label>
        {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
        {message ? <p>{message}</p> : null}
        <Button type="submit" disabled={!canEdit || !session.online}>Save IMEI keys</Button>
      </form>
    </div>
  );
}

function Terms() {
  const session = useSession();
  const { data, error, load } = useSettings();
  const [body, setBody] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  useEffect(() => { if (data?.terms.draft?.body) setBody(data.terms.draft.body); else setBody(DRAFT_REPAIR_TERMS); }, [data]);
  if (!session.user || session.user.role !== "owner") return <p>Only the owner can draft and publish repair terms.</p>;
  if (!data) return <p>{error || "Loading…"}</p>;
  return (
    <div className="grid max-w-3xl gap-3">
      <p>This draft is for Queensland legal review. Publishing asks you to confirm that review. The prescribed refurbished-goods notice stays separate and cannot be edited.</p>
      <section className="card">
        <h2 className="font-semibold">Repair notice — data</h2>
        <p>{data.notices.dataLoss}</p>
        <h2 className="mt-3 font-semibold">Repair notice — refurbished goods</h2>
        <p>{data.notices.refurbished}</p>
      </section>
      <textarea className="min-h-64 rounded-md border border-[#c5ceda] p-3" value={body} onChange={(event) => setBody(event.target.value)} />
      <div className="flex gap-2">
        <Button variant="secondary" onClick={() => void api("/api/terms/draft", { method: "PUT", body: JSON.stringify({ body }) }).then(load)}>Save draft</Button>
        <Button disabled={!confirmed || !session.online} onClick={() => void api("/api/terms/publish", { method: "POST", body: JSON.stringify({ legalReviewConfirmed: true }) }).then(load)}>Publish for customer use</Button>
      </div>
      <label className="flex items-center gap-2"><input type="checkbox" checked={confirmed} onChange={(event) => setConfirmed(event.target.checked)} /> I confirm this version has had Queensland legal review and may be shown to customers.</label>
      <h2 className="font-semibold">Published versions</h2>
      {data.terms.published.map((version) => <p key={version.version}>Version {version.version} · {formatDate(version.published_at)}</p>)}
      {data.terms.published.length === 0 ? <p>Nothing is published yet. Customers cannot be given terms until you publish.</p> : null}
    </div>
  );
}

function WaitingBoardPair() {
  const session = useSession();
  const [code, setCode] = useState("");
  const [name, setName] = useState("Front TV");
  const [displays, setDisplays] = useState<{ id: string; code: string; name: string; paired: boolean }[]>([]);
  const [jobs, setJobs] = useState<{ number: string; device: string; waitLabel: string; status: string }[]>([]);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const boardUrl = `${typeof window !== "undefined" ? (localStorage.getItem("workshop.apiBase") || window.location.origin.replace(/:\d+$/, ":4781")) : ""}/board`;

  function load() {
    void api<{ displays: typeof displays }>("/api/board/displays")
      .then((result) => setDisplays(result.displays))
      .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Displays could not be loaded."));
    void api<{ jobs: typeof jobs; shopName?: string }>("/api/board")
      .then((result) => setJobs(result.jobs))
      .catch(() => undefined);
  }
  useEffect(() => { load(); }, []);

  return (
    <div className="max-w-xl grid gap-3">
      <p className="text-sm text-[#526070]">
        Open <code>{boardUrl}</code> on the Pi. It shows a <strong>WB-XXXX</strong> code — enter it here to unlock wait times.
      </p>
      {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
      {message ? <p className="text-[#2a5f9e]">{message}</p> : null}
      <form
        className="card grid gap-2"
        onSubmit={(event) => {
          event.preventDefault();
          void api("/api/board/pair", { method: "POST", body: JSON.stringify({ code: code.trim().toUpperCase(), name: name.trim() || undefined }) })
            .then(() => {
              setMessage("Board paired. The Pi unlocks in a few seconds.");
              setCode("");
              load();
            })
            .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Pairing failed."));
        }}
      >
        <h2 className="font-semibold">Pair waiting board</h2>
        <Input value={code} onChange={(e) => setCode(e.target.value)} placeholder="WB-XXXX" required />
        <Input value={name} onChange={(e) => setName(e.target.value)} placeholder="Front TV" />
        <Button type="submit" disabled={!session.online}>Pair board</Button>
      </form>
      {displays.map((display) => (
        <div key={display.id} className="card flex flex-wrap items-center justify-between gap-2">
          <span>{display.paired ? `${display.name} · paired · ${display.code}` : `${display.code} · waiting for pair`}</span>
          <Button
            size="sm"
            variant="secondary"
            disabled={!session.online}
            onClick={() => void api(`/api/board/displays/${display.id}/revoke`, { method: "POST", body: "{}" }).then(load)}
          >
            Unpair
          </Button>
        </div>
      ))}
      <div className="card grid gap-1">
        <strong>Open jobs (preview)</strong>
        {jobs.length === 0 ? <p className="text-sm text-[#526070]">No open jobs.</p> : null}
        {jobs.map((job) => (
          <p key={job.number} className="text-sm">{job.number} · {job.device} · <span className="text-[#2a5f9e]">{job.waitLabel}</span></p>
        ))}
      </div>
    </div>
  );
}

function People() {
  const session = useSession();
  const [users, setUsers] = useState<{ id: string; name: string; email: string; role: string; active: number }[]>([]);
  const [roles, setRoles] = useState<{ role: string; summary: string; permissions: string[] }[]>([]);
  const [error, setError] = useState("");
  function load() {
    void api<{ users: typeof users }>("/api/users").then((result) => setUsers(result.users)).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "People could not be loaded."));
    void api<{ roles: typeof roles }>("/api/roles").then((result) => setRoles(result.roles)).catch(() => undefined);
  }
  useEffect(() => { load(); }, []);
  return (
    <div className="max-w-xl">
      {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
      <div className="card mb-3 grid gap-1 text-sm text-[#526070]">
        <strong className="text-[#0b1016]">Roles &amp; permissions</strong>
        {roles.length === 0 ? (
          <p>Owner · full shop. Admin · people, pricing, Square. Counter · till + quotes. Technician · bench + quotes.</p>
        ) : (
          roles.map((role) => (
            <p key={role.role}><span className="font-medium text-[#0b1016]">{role.role}</span> — {role.summary}</p>
          ))
        )}
      </div>
      {users.map((user) => (
        <div key={user.id} className="card mb-2 grid gap-2">
          <p>{user.name} · {user.email} · {user.role} · {user.active ? "Active" : "Inactive"}</p>
          {user.role !== "owner" ? (
            <div className="flex flex-wrap items-center gap-2">
              <select
                className="h-10 rounded-md border border-[#c5ceda] px-2"
                defaultValue={user.role}
                id={`role-${user.id}`}
              >
                <option value="counter">Counter</option>
                <option value="technician">Technician</option>
                <option value="admin">Admin</option>
              </select>
              <Button
                size="sm"
                variant="secondary"
                disabled={!session.online}
                onClick={() => {
                  const select = document.getElementById(`role-${user.id}`) as HTMLSelectElement | null;
                  const role = select?.value || user.role;
                  void api(`/api/users/${user.id}/role`, { method: "PUT", body: JSON.stringify({ role }) })
                    .then(load)
                    .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Role was not updated."));
                }}
              >
                Set role
              </Button>
              {user.active ? (
                <Button size="sm" variant="secondary" disabled={!session.online || user.id === session.user?.id} onClick={() => void api(`/api/users/${user.id}/deactivate`, { method: "POST" }).then(load)}>Deactivate</Button>
              ) : (
                <Button size="sm" variant="secondary" disabled={!session.online} onClick={() => void api(`/api/users/${user.id}/activate`, { method: "POST" }).then(load)}>Activate</Button>
              )}
            </div>
          ) : null}
        </div>
      ))}
      <form className="card grid gap-2" onSubmit={(event: FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        void api("/api/users", { method: "POST", body: JSON.stringify({ name: String(data.get("name")), email: String(data.get("email")), password: String(data.get("password")), role: String(data.get("role")) }) }).then(() => { event.currentTarget.reset(); load(); }).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Account was not created."));
      }}>
        <h2 className="font-semibold">New account</h2>
        <Input name="name" placeholder="Name" required />
        <Input name="email" type="email" placeholder="Email" required />
        <Input name="password" type="password" minLength={10} placeholder="Temporary password, at least 10 characters" required />
        <select name="role" className="h-11 rounded-md border border-[#c5ceda] px-3" defaultValue="counter">
          <option value="admin">Admin</option>
          <option value="counter">Counter staff</option>
          <option value="technician">Technician</option>
        </select>
        <Button type="submit" disabled={!session.online}>Create account</Button>
      </form>
    </div>
  );
}

function Square() {
  const session = useSession();
  const canEdit = session.user?.role === "owner" || session.user?.role === "admin";
  const [status, setStatus] = useState<{
    mode: string;
    liveTerminalEnabled: boolean;
    configured: boolean;
    hint: string;
    locationId: string;
    environment: string;
    accountVerifiedAt: string | null;
    terminalTestedAt: string | null;
    devices: { id: string; name: string; status: string; deviceCode: string | null; sandbox: boolean }[];
  } | null>(null);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  function load() {
    void api<NonNullable<typeof status>>("/api/square/status")
      .then(setStatus)
      .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Square status failed."));
  }
  useEffect(() => { load(); }, []);
  if (!status) return <p>{error || "Loading…"}</p>;
  return (
    <div className="grid max-w-xl gap-4">
      <form
        className="card grid gap-3"
        onSubmit={(event) => {
          event.preventDefault();
          const form = new FormData(event.currentTarget);
          const accessToken = String(form.get("token") || "");
          void api("/api/settings/integrations/square", {
            method: "PUT",
            body: JSON.stringify({
              accessToken: accessToken || undefined,
              locationId: String(form.get("location") || ""),
              environment: String(form.get("environment") || "sandbox"),
            }),
          })
            .then(() => {
              setMessage("Square keys saved.");
              load();
            })
            .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Not saved."));
        }}
      >
        <h2 className="font-semibold">Square Terminal</h2>
        <p>Mode: {status.mode}. Live Terminal: {status.liveTerminalEnabled ? "on" : "off"}.</p>
        <p className="text-sm text-[#526070]">
          {status.configured ? `Token on file (${status.hint}). Leave blank to keep it.` : "No token yet — Pair still creates a sandbox practice Terminal."}
        </p>
        <p className="text-sm text-[#526070]">
          Verified: {status.accountVerifiedAt ? formatDate(status.accountVerifiedAt) : "not yet"} · Physical test: {status.terminalTestedAt ? formatDate(status.terminalTestedAt) : "not yet"}
        </p>
        <label>
          Environment
          <select name="environment" className="h-11 rounded-md border border-[#c5ceda] px-3" defaultValue={status.environment || "sandbox"} disabled={!canEdit}>
            <option value="sandbox">Sandbox</option>
            <option value="production">Production</option>
          </select>
        </label>
        <label>Location ID<Input name="location" defaultValue={status.locationId || ""} disabled={!canEdit} /></label>
        <label>Access token<Input name="token" type="password" placeholder="Leave blank to keep" disabled={!canEdit} /></label>
        <Button type="submit" disabled={!canEdit || !session.online}>Save Square keys</Button>
      </form>
      <div className="card grid gap-3">
        <h2 className="font-semibold">Pair a Terminal</h2>
        <p className="text-sm text-[#526070]">Square creates a short code. Enter it on the Terminal, then refresh pairing.</p>
        {message ? <p>{message}</p> : null}
        {error ? <p className="text-[#9b2c2c]">{error}</p> : null}
        <Button
          variant="secondary"
          disabled={!canEdit || !session.online}
          onClick={() =>
            void api<{ code: string; message?: string; sandbox: boolean }>("/api/square/pair", {
              method: "POST",
              body: JSON.stringify({ name: "Front counter" }),
            }).then((result) => {
              setMessage(result.message || `Code ${result.code}`);
              load();
            }).catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Pairing failed."))
          }
        >
          Pair a Terminal
        </Button>
        <Button
          variant="secondary"
          disabled={!canEdit || !session.online}
          onClick={() =>
            void api("/api/square/pair/refresh", { method: "POST", body: "{}" })
              .then(() => {
                setMessage("Pairing refreshed.");
                load();
              })
              .catch((caught: unknown) => setError(caught instanceof Error ? caught.message : "Refresh failed."))
          }
        >
          Refresh pairing
        </Button>
        <Button
          variant="secondary"
          disabled={!canEdit || !session.online}
          onClick={() =>
            void api<{ verified: boolean; reason?: string }>("/api/square/verify", { method: "POST" }).then((result) => {
              setMessage(result.verified ? "Square accepted the server token." : result.reason || "Not verified.");
              load();
            })
          }
        >
          Verify account access
        </Button>
        {session.user?.role === "owner" ? (
          <Button
            disabled={!session.online}
            onClick={() =>
              void api("/api/square/terminal-tested", { method: "POST" })
                .then(() => {
                  setMessage("Physical Terminal test recorded.");
                  load();
                })
                .catch((caught: unknown) => setMessage(caught instanceof Error ? caught.message : "Not recorded."))
            }
          >
            Record a physical Terminal test
          </Button>
        ) : null}
        <div className="grid gap-1 text-sm">
          {status.devices.length === 0 ? <p>No Terminals paired yet.</p> : null}
          {status.devices.map((device) => (
            <p key={device.id}>
              {device.name} · {device.status}
              {device.deviceCode ? ` · code ${device.deviceCode}` : ""}
              {device.sandbox ? " · sandbox" : ""}
            </p>
          ))}
        </div>
      </div>
    </div>
  );
}

function Printers() {
  const [printers, setPrinters] = useState<{ name: string; isDefault: boolean }[]>([]);
  const [a4, setA4] = useState("");
  const [label, setLabel] = useState("");
  const [message, setMessage] = useState("");
  useEffect(() => {
    if (!window.workshop) return;
    void window.workshop.settingsGet().then((settings) => { setA4(settings.a4Printer); setLabel(settings.labelPrinter); });
    void window.workshop.printers().then(setPrinters);
  }, []);
  if (!window.workshop) return <p className="card">Printer selection is saved on each Windows PC inside the Workshop OS window. This browser preview can open PDFs, and the installed app prints them through the driver you choose.</p>;
  return (
    <form className="card grid max-w-xl gap-3" onSubmit={(event) => { event.preventDefault(); void window.workshop?.settingsSet({ a4Printer: a4, labelPrinter: label }).then(() => setMessage("Saved for this PC.")); }}>
      <h2 className="font-semibold">Printers on this PC</h2>
      <p>A4 quotes and invoices use one printer. Brother QL-800 job, bin, part, and accessory labels use the other. Refurbished stock uses a 29 × 90 mm label on that same label printer. Measure the printed label before relying on it.</p>
      <label>A4 printer<select className="h-11 w-full rounded-md border px-3" value={a4} onChange={(event) => setA4(event.target.value)}><option value="">Ask each time</option>{printers.map((printer) => <option key={printer.name} value={printer.name}>{printer.name}</option>)}</select></label>
      <label>Label printer<select className="h-11 w-full rounded-md border px-3" value={label} onChange={(event) => setLabel(event.target.value)}><option value="">Ask each time</option>{printers.map((printer) => <option key={printer.name} value={printer.name}>{printer.name}</option>)}</select></label>
      {message ? <p>{message}</p> : null}
      <Button type="submit">Save printers</Button>
    </form>
  );
}

function Backup() {
  const session = useSession();
  const [message, setMessage] = useState("");
  if (session.user?.role !== "owner") return <p>Only the owner can back up the workshop records.</p>;
  return (
    <div className="card max-w-xl grid gap-3">
      <h2 className="font-semibold">Backup</h2>
      <p>This writes a checksummed copy of customers, jobs, quotes, invoices, payments, stock, signatures, and terms. Run a restore test before you rely on it. The test loads the copy into a throwaway database and does not replace the live one. Attachment files stay in the server data folder and are not inside this JSON copy.</p>
      <form className="grid gap-2" onSubmit={(event: FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        void api("/api/settings/retention", { method: "PUT", body: JSON.stringify({ photoDays: Number(data.get("photos")), jobDays: Number(data.get("jobs")), financialDays: Number(data.get("financial")) }) }).then(() => setMessage("Retention saved. Records tied to an open dispute are kept."));
      }}>
        <h3 className="font-semibold">Retention</h3>
        <label>Intake photos, days<Input name="photos" type="number" min={1} defaultValue={365} /></label>
        <label>Job details, days<Input name="jobs" type="number" min={1} defaultValue={2555} /></label>
        <label>Financial records, days<Input name="financial" type="number" min={1} defaultValue={2555} /></label>
        <Button type="submit" variant="secondary" disabled={!session.online}>Save retention</Button>
      </form>
      <Button disabled={!session.online} onClick={() => void api<{ id: string }>("/api/admin/backup", { method: "POST" }).then(async (backup) => { const check = await api<{ ok: boolean; jobs: number }>("/api/admin/restore-test", { method: "POST", body: JSON.stringify({ backupId: backup.id }) }); setMessage(check.ok ? `Backup ${backup.id} restored in a test database with ${check.jobs} jobs.` : "The test restore did not match."); })}>Back up and test the restore</Button>
      {message ? <p>{message}</p> : null}
    </div>
  );
}

function Reports() {
  const [report, setReport] = useState<{ revenueCents: number; partCostCents: number; grossProfitCents: number; estimatedSeconds: number; actualSeconds: number; labourTreatment: string; jobs: { jobNumber: string; revenueCents: number; partCostCents: number; grossProfitCents: number }[] } | null>(null);
  const [tasks, setTasks] = useState<{ id: string; number: string; review_on: string; tray: string | null }[]>([]);
  const [expenses, setExpenses] = useState<{ id: string; category: string; spent_on: string; amount_cents: number; note: string }[]>([]);
  useEffect(() => {
    void api<NonNullable<typeof report>>("/api/reports/profit").then(setReport);
    void api<{ tasks: typeof tasks }>("/api/uncollected/reviews").then((result) => setTasks(result.tasks));
    void api<{ expenses: typeof expenses }>("/api/expenses").then((result) => setExpenses(result.expenses));
  }, []);
  return (
    <div className="grid gap-3">
      <section className="card">
        <h2 className="font-semibold">Job profit</h2>
        {report ? (
          <>
            <p>Revenue {formatAud(report.revenueCents)} · Fitted part cost {formatAud(report.partCostCents)} · Gross profit {formatAud(report.grossProfitCents)}</p>
            <p>Estimated bench time {Math.round(report.estimatedSeconds / 60)} min · Actual {Math.round(report.actualSeconds / 60)} min</p>
            <p>{report.labourTreatment}</p>
            {report.jobs.map((job) => <p key={job.jobNumber}>{job.jobNumber} · revenue {formatAud(job.revenueCents)} · parts {formatAud(job.partCostCents)} · profit {formatAud(job.grossProfitCents)}</p>)}
          </>
        ) : <p>Loading the report…</p>}
      </section>
      <section className="card">
        <h2 className="font-semibold">Six-month reviews</h2>
        <p>Reaching the review date creates a task for the owner. It does not sell, recycle, or move the device into stock.</p>
        {tasks.length === 0 ? <p>No review is due.</p> : null}
        {tasks.map((task) => <p key={task.id}>{task.number} · review {formatDate(task.review_on)} · tray {task.tray || "none"}</p>)}
      </section>
      <ExpenseForm expenses={expenses} onChange={() => void api<{ expenses: typeof expenses }>("/api/expenses").then((result) => setExpenses(result.expenses))} />
    </div>
  );
}

function ExpenseForm({ expenses, onChange }: { expenses: { id: string; category: string; spent_on: string; amount_cents: number; note: string }[]; onChange: () => void }) {
  return (
    <section className="card">
      <h2 className="font-semibold">Business expenses</h2>
      <p>Expenses are not included in job gross profit.</p>
      {expenses.map((expense) => <p key={expense.id}>{formatDate(expense.spent_on)} · {expense.category} · {formatAud(expense.amount_cents)} · {expense.note}</p>)}
      <form className="mt-2 grid gap-2 md:grid-cols-2" onSubmit={(event) => {
        event.preventDefault();
        const data = new FormData(event.currentTarget);
        void api("/api/expenses", { method: "POST", body: JSON.stringify({ category: String(data.get("category")), spentOn: String(data.get("date")), amountCents: dollarsToCents(String(data.get("amount"))), note: String(data.get("note") || "") }) }).then(() => { event.currentTarget.reset(); onChange(); });
      }}>
        <Input name="category" placeholder="Category" required />
        <Input name="date" type="date" required />
        <Input name="amount" placeholder="Amount" required />
        <Input name="note" placeholder="Note or receipt reference" />
        <Button type="submit">Record expense</Button>
      </form>
    </section>
  );
}
