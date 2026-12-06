# Install Workshop OS

## Shop layout

| Role | Machine | What to install |
| --- | --- | --- |
| Server (one) | Linux box, NAS, Pi, or WSL | One-command Docker install |
| Optional single-PC | Windows counter | `start-server-windows.ps1` (Node + PGlite) |
| Staff PCs | Windows 11 x64 | `WorkshopOS-Setup-x.y.z.exe` from Releases |

API port: **4781**. LAN discovery (UDP): **4782** (Workshop OS 3.1.1+).

---

## Linux server (recommended)

### Fresh install — one command

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/get-workshopos.sh | bash
```

What it does:

1. Installs `curl`, Git, and Docker Compose v2 if missing  
2. Clones into `~/workshopos`  
3. Writes `.env` with a random Postgres password  
4. Runs `docker compose up -d --build` (DB volumes preserved; never `down -v`)  
5. Verifies `http://127.0.0.1:4781/health` JSON (`ok`, `service`, `version`, `databaseOk`)  

Options:

```bash
bash get-workshopos.sh --dir /opt/workshopos --port 4781
bash get-workshopos.sh --update
bash get-workshopos.sh --update --version 3.1.1
bash get-workshopos.sh --skip-deps
```

### Manage with `workshopos`

From the install directory:

```bash
cd ~/workshopos
./scripts/workshopos status
./scripts/workshopos version
./scripts/workshopos info
./scripts/workshopos doctor
./scripts/workshopos update
./scripts/workshopos update --version 3.1.1
./scripts/workshopos restart
./scripts/workshopos logs
./scripts/workshopos backup
./scripts/workshopos restore backups/workshopos-YYYYMMDD-HHMMSS.sql
```

`doctor` checks Docker, Compose, health JSON, VERSION.json, ports **4781** / **4782**, disk space, and `.env` presence (secrets are never printed).

### Update an existing install

```bash
cd ~/workshopos
./scripts/workshopos update
# or
./scripts/get-workshopos.sh --update
# or
./scripts/restart-workshopos.sh --update
```

### Manual Docker

```bash
git clone https://github.com/Ayden0726/repairos.git ~/workshopos
cd ~/workshopos
cp .env.example .env
# set POSTGRES_PASSWORD (and matching DATABASE_URL)
docker compose up -d --build
curl http://127.0.0.1:4781/health
```

Firewall: allow **TCP 4781** and **UDP 4782** from the shop LAN only. Never run `docker compose down -v` on a live shop — that deletes the database.

### Raspberry Pi waiting board (Ubuntu)

On a Pi that should boot straight into the shop waiting board:

```bash
curl -fsSL https://raw.githubusercontent.com/Ayden0726/repairos/main/scripts/install-waiting-board-pi.sh | bash
```

Enter `http://SERVER:4781/board`, then `sudo reboot`. The Pi shows a **WB-XXXX** code — enter it under **Waiting board** in the Windows client to unlock wait times. Full notes: [WAITING_BOARD.md](WAITING_BOARD.md).

---

## Windows single-PC server

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\start-server-windows.ps1
```

Installs Node.js LTS via winget when needed, then `npm install` + `npm run dev` (PGlite under `./data/pglite`).

---

## Windows client

### From GitHub Releases (shop PCs)

1. Open https://github.com/Ayden0726/repairos/releases  
2. Download `WorkshopOS-Setup-<version>.exe` for the named release you want  
3. Install → open → Use this PC / Find on Wi-Fi (UDP **4782**) / enter server URL → setup or sign in  

### Build yourself (maintainer PC)

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

Needs Visual Studio 2022 + .NET 8; Inno Setup 6 optional for the Setup.exe.

---

## First connection

1. API must answer on `/health`  
2. Client → **Use this PC**, Find on Wi-Fi, or `http://<server>:4781`  
3. Empty server → owner setup wizard (**no default password**)  
4. Other PCs only sign in  

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| curl\|bash fails mid-way | Re-run; use `--skip-deps` if Docker is already installed |
| Docker permission denied | `sudo usermod -aG docker $USER && newgrp docker` |
| Nothing on 4781 | `./scripts/workshopos logs` or `docker compose --env-file .env logs -f api` |
| Client cannot Find on Wi-Fi | Allow UDP **4782**; check `./scripts/workshopos doctor` |
| Client cannot sign in | Wrong server URL, or server not running |
| Leftover local accounts | Erase on connect screen, or `node scripts/reset-owner.mjs` |
