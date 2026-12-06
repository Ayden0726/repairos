# Public QR consent signing

## Goal
Customer phones must open a **public HTTPS** consent page. The workshop LAN API address (`http://192.168.x.x:4781`) is not reachable over mobile data or Starlink CGNAT.

## Configure
1. Publish only `/consent/*` and `/api/public/consent/*` on a public hostname.
2. Keep admin `/api/*` routes and PostgreSQL private.
3. On the Linux server `.env` (or compose), set:

```bash
CUSTOMER_PUBLIC_URL=https://consent.your-public-host
```

Optional legacy alias: `CUSTOMER_BASE_URL` (same meaning for customer links).

For local demos without HTTPS:

```bash
ALLOW_INSECURE_CUSTOMER_LINKS=1
CUSTOMER_PUBLIC_URL=http://your-lan-or-tunnel-host:4781
```

4. Restart the API container / `workshopos restart`.
5. In Windows **Settings → Customer consent**, confirm the portal hint shows the public base URL.
6. Create a consent request and scan the on-screen QR with a phone **not** on workshop Wi‑Fi.

## Verify
- `GET /api/customer-portal` (authenticated) → `publicConfigured: true`
- Consent create JSON includes `signingUrl` starting with your public origin and `localOnly: false` for HTTPS
- Phone loads the TechBench NQ branded signing page with terms, warnings, pricing (when attached), signature pad

## Residential / Starlink CGNAT
Use a tunnel or reverse proxy that terminates HTTPS outside the CGNAT path, for example Cloudflare Tunnel, Tailscale Funnel, or a VPS reverse proxy forwarding only the consent paths.
