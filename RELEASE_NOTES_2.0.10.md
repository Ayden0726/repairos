# 2.0.10 — Board Pair

- **Waiting board pairing:** Pi/TV opens `/board` and shows `WB-XXXX`. Enter the code under **Waiting board** in the client to unlock the display.
- **Wait times:** paired board shows Ready now / Due today / ~N days / Parts ETA / On the bench for each open job (no prices).
- **API:** `POST /api/board/pair`, `GET /api/board/displays`, `POST /api/board/displays/:id/revoke`, cookie session at `/api/board/session`.

API / client version `2.0.10`.
