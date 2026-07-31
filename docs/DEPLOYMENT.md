# Deployment — on-premises IIS

Three artefacts go out together: the **API**, the **web client** and the
**worker**. They can be deployed independently, but the API and the worker share
a database schema, so a release that changes migrations has an order to it. That
order is the first section below because getting it wrong is the failure that
looks like "some pages are broken".

Ports follow the convention in `docs/ARCHITECTURE.md` §1 — PTS minus 500 — so
this repository and PTS can run on one host:

| Component | Port |
|---|---|
| API | 1600 (http), 1601 (https) |
| Web client | 1500 |
| Worker | none — it is a service, not a listener |

---

## Order of operations

1. **Apply the migration script.** Outside Development the API does *not*
   migrate; it checks and refuses to start if the database is behind. That is
   deliberate — a database one migration behind starts perfectly well and then
   returns 500 from whichever endpoints touch the missing column, while every
   other screen works.

   ```
   dotnet ef migrations script --idempotent ^
     --project src/Backend/AMS.Api ^
     --output artifacts/ams-migrations.sql
   ```

   The script is idempotent, so re-running it against an up-to-date database is
   a no-op. Apply it with `sqlcmd` or SSMS against the `AssetManagement`
   database.

2. **Stop the worker** before the API. It writes through the same `DbContext`,
   and a job running mid-migration is the one thing the idempotent script cannot
   make safe.

3. **Publish the API**, then the web client, then start the worker again.

---

## Prerequisites on the host

| Requirement | Why |
|---|---|
| **ASP.NET Core Hosting Bundle** (matching the target framework) | IIS cannot host the API without it. Install *after* IIS, or re-run it — the installer registers a module that a later IIS install removes. |
| **IIS URL Rewrite module** | The web client's `web.config` needs it. Without it IIS fails the whole site with **500.19** on the `<rewrite>` section rather than ignoring it, so the failure is loud. |
| **SQL Server** reachable from both the API and the worker | Hangfire keeps its job state in the same database (`PrepareSchemaIfNecessary` creates its own tables on first run). |
| **A writable file storage root** | Verification photos and attachments live on disk; the database holds only the path. |

---

## API

Publish:

```
dotnet publish src/Backend/AMS.Api -c Release -o publish/api
```

Host as an IIS site or application with an application pool set to **No Managed
Code** (the process is .NET, not .NET Framework — IIS is only a reverse proxy
here).

### Settings that must be supplied

`appsettings.json` ships with safe defaults for everything that has one. These
have no safe default and the API will not work correctly without them:

| Setting | Notes |
|---|---|
| `ConnectionStrings:AssetManagement` | The shipped value points at LocalDB. |
| `Ams:Jwt:SigningKey` | **Empty in the file and validated at startup** — minimum 32 characters. A short or missing key fails `ValidateOnStart`, so the API refuses to boot rather than issuing tokens anybody can forge. |
| `Ams:AllowedOrigins` | The web client's origin. Defaults to `http://localhost:1500`; a deployment serving the client from a real host name must list that host or every browser call is blocked by CORS. |
| `Ams:FileStorageRoot` | Defaults to `App_Data/uploads`, which is inside the published folder and is therefore **deleted by the next deployment**. Point it somewhere outside the site — a file share or a separate drive. |
| `Ams:TimeZone` | Drives every "day" in the system: expiry countdowns, ageing bands, PV deadlines. Defaults to `Asia/Kolkata`. |

Supply them through `appsettings.Production.json`, environment variables
(`Ams__Jwt__SigningKey`), or IIS configuration editor — not by editing the
checked-in `appsettings.json`.

### SAP

Off by default (`Sap:Enabled: false`). Turning it on requires `Sap:BaseUrl`,
`Sap:Username` and `Sap:Password`. The service paths default to the
`ZAMS_ASSET_SRV` entity sets described in `docs/AssetManagement_Modules.md` §16.

---

## Web client

Build:

```
cd src/Web
npm ci
npm run build
```

Copy the contents of `dist/ams-web/browser/` to the site root. `web.config` is
in that folder already — it is committed under `src/Web/public/` and the build
copies it — so there is nothing extra to remember.

The client calls the API at a relative `/api` path. In development the dev
server proxies that to 1600 (`proxy.conf.json`); in production either

- serve both from one host name and let IIS route `/api` to the API site, or
- serve the client from its own host and add its origin to `Ams:AllowedOrigins`.

The `web.config` excludes `/api` from its rewrite rule so the first option works
without further change.

---

## Worker

Publish and install as a Windows Service. It registers itself under the name
**AMS Worker**; the same build runs as a console application for diagnosis.

```
dotnet publish src/Backend/AMS.Worker -c Release -o publish/worker
sc.exe create "AMS Worker" binPath= "C:\path\to\publish\worker\AMS.Worker.exe"
```

It needs `ConnectionStrings:AssetManagement` and the same `Ams:TimeZone` as the
API — the contract reminder job works in calendar days and must agree with the
screens people read.

### What it runs

| Job | Schedule |
|---|---|
| `notifications:email-drain` | every minute |
| `sap:outbound-drain` | every 5 minutes |
| `discovery:health-alerts` | hourly |
| `sap:asset-pull` | 02:00 |
| `discovery:health-history-purge` | 03:30 |
| `contracts:expiry-reminders` | 06:00 |

**If the worker is not running, queued email is never sent.** Notifications are
written to an outbox by the API and drained here. Nothing else drains it, and
nothing on any screen says the worker is down — the notifications simply
accumulate.

Run **one instance**. The jobs are written to be safe if run twice, but a second
instance doubles the load on SAP for no benefit.

---

## Discovery agent

Runs on each managed PC as a Windows Service, deployed by GPO, Intune or SCCM.
It is the only component that is *not* deployed to a server.

```
dotnet publish src/Agent/AMS.DiscoveryAgent -c Release -r win-x64 --self-contained false -o publish/agent
sc.exe create "AMS Discovery Agent" binPath= "C:\Program Files\AMS\Agent\AMS.DiscoveryAgent.exe" start= auto
```

| Setting | Notes |
|---|---|
| `Agent:ApiBaseUrl` | Where AMS.Api answers. |
| `Agent:ApiKey` | Issued per rollout batch on the Devices screen. **Validated at startup** — minimum 16 characters — so a batch built with the field empty fails on the first machine rather than on all two hundred silently. |
| `Agent:InventoryInterval` | Default 24 hours. |
| `Agent:HeartbeatInterval` | Default 5 minutes. |

The key is per batch rather than per machine because revoking it is the control
that matters, and revoking two hundred individual keys is a thing nobody does in
time.

Unsent inventory queues under
`%ProgramData%\AMS\DiscoveryAgent\queue` — outside the install directory, so
an upgrade that replaces the binaries does not discard a weekend's collection.
Heartbeats are never queued: a replayed reading would land in `AssetHealth` as
though it were current and clear a low-disk alert that is still true.

A machine that matches no asset lands in the review queue on the Devices screen
rather than creating one. Automatic creation from network discovery produces a
register full of plausible duplicates, and a register nobody trusts is the same
as no register.

---

## Verifying a deployment

Worth doing in this order, because each answers a different question:

1. `GET /health/live` — the process started at all.
2. `GET /health/ready` — it reached the database. Two endpoints rather than one
   on purpose: a process that is up but cannot see SQL Server needs a different
   response from one that never started, and a load balancer told only "not
   healthy" restarts the wrong thing.
3. Sign in on the web client — the signing key and CORS are right.
4. **Refresh the page on any inner screen** (`/assets`, `/admin/users`) — this
   is what the rewrite rule exists for and the one thing that looks fine until a
   user does it.
5. Check the Hangfire dashboard or the worker's log for a job having fired — a
   worker that started but cannot reach the database logs and retries rather
   than exiting.
6. Upload a verification photo from the mobile app and confirm the file appears
   under `Ams:FileStorageRoot` — this catches a storage root that is not
   writable by the application pool identity, which nothing else surfaces.
