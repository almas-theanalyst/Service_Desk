# AMS — IT Asset Management System

Why this system is shaped the way it is. `.claude/skills/ams-standards/SKILL.md` states the rules; this document explains the reasoning behind them. Where the two disagree, this one wins and the skill file should be corrected.

---

## 1. Scope and locked decisions

AMS tracks every IT asset the organisation owns, from purchase to disposal: who holds it, where it is, what has happened to it, what contract covers it, and what the machine itself reports about its own health.

| Decision | Choice | Locked because |
|---|---|---|
| Database | SQL Server | Schema v2 already exists and is the agreed data model |
| Backend | ASP.NET Core on .NET 10, modular monolith | Matches the sibling PTS repository; one deployable, module boundaries in code |
| Web client | Angular 22 + DevExtreme 26 | Same as PTS — one control library, one theme, one set of habits |
| Mobile | Flutter | Physical verification needs camera, GPS and offline queue on both platforms |
| Ports | API 1600/1601, web dev server 1500 | PTS − 500, so both repos can run side by side |
| Identity | Owned `Identity` schema, not ASP.NET Identity stores | Users, roles and capabilities are business data with their own screens |

### The four roles

SuperAdmin, BranchAdmin, Technician, Employee — but see §3. These are *seed data*, not an enum.

---

## 2. Solution structure

```
src/Backend/AMS.Api/     modules + HTTP host
src/Backend/AMS.Worker/  Hangfire host: reminders, SAP drain, health alerts, purges
src/Web/                 Angular
src/Mobile/ams_mobile/   Flutter
tools/AssetDiscoveryAgent/  .NET Worker Service, one per PC
tests/                   unit, integration
```

Modules implement `IModule` and are discovered by reflection at startup. Adding a module is adding a folder — `Program.cs` has never changed for one and should not start now.

### 2.1 The module map

| Module | Schema | Owns |
|---|---|---|
| Identity | `Identity` | users, roles, capabilities, branch reach, MFA |
| Organization | `Organization` | locations, departments, vendors, employees, application access |
| Assets | `Assets` | the registry, 1:1 spec tables, the event timeline, custom fields |
| Allocations | `Allocations` | issue, return, acknowledgements, customer sites |
| Movements | `Movements` | shipments between branches |
| Transfers | `Transfers` | employee/department/branch/cost-centre transfers |
| ServiceDesk | `ServiceDesk` | tickets, asset issues, new-service requests |
| Contracts | `Contracts` | AMC, licences, leases, reminders |
| Verification | `Verification` | PV cycles and captures |
| Notifications | `Notifications` | in-app alerts, SMTP profiles |
| Reporting | — | read-only views, no tables of its own |
| SapSync | `SapSync` | sync log, inbound pull, outbound drain |
| Discovery | `Discovery` | agent inventory, health, unregistered devices |

### 2.2 Why the boundary is enforced, not just documented

Modules may only see each other's `Contracts/` namespace, and a NetArchTest fails the build otherwise.

This is the rule that gets argued with, so: during this build the boundary was broken twice within twenty minutes — once joining `Assets.Domain` from an Organization query, once the reverse. Both were natural, both were convenient, and both would have permanently tied the two modules' storage together. The cost of the rule is an extra round trip per list page. The cost of not having it is that in six months no module can change its own tables.

Ports are batched (`DescribeAsync(ids)`, never per-row). That is not premature optimisation — a per-row lookup inside a 200-row grid is 200 queries, and it looks fine on seed data.

---

## 3. Access control

### 3.1 A user is not a role

The original schema had `Users.RoleId` — one role each. Real organisations do not work that way: the person who runs the Chennai branch is also a technician, and the regional manager covers four branches.

So:

- `UserRole` — a user holds **many** roles.
- `UserBranch` — a user reaches **many** branches, with one marked primary. `HasAllBranches` is a separate flag rather than "list every branch", because a regional admin should not lose sight of a branch opened next month.
- `RoleCapability` — roles grant capabilities, and this is **editable data**. Taking `allocation.approve` away from BranchAdmin is an administrator's action, not a release.
- `UserCapabilityOverride` — one person needing one extra permission does not become a new role that then accumulates members.

### 3.2 Resolution, and why deny wins

Effective capabilities = union of the user's roles' grants, plus per-user grants, minus per-user denies.

Deny beating grant beating role is the direction a mistake should fail in. If precedence ran the other way, revoking someone's access would silently fail the moment anybody added them to another role — and the failure would be invisible, because nothing errors when a permission is quietly still present.

Resolution happens once, at sign-in, and the result goes into the token as capability claims. The trade is explicit: a role change takes effect at the user's next sign-in, and in exchange every authorisation check is a claim lookup rather than a database round trip.

### 3.3 Branch scope is explicit, not a query filter

Soft delete *is* a global query filter, because "deleted" is a property of the row. Branch reach is not — it is a property of the *caller*. A model-level filter reading ambient request state produces a context whose results depend on who resolved it, including in Hangfire jobs where there is no caller at all. So `.InCallerBranches(caller)` is one visible line per read, and the architecture test asserts every scoped list has it.

---

## 4. Multi-factor authentication

TOTP, because it works offline and needs no SMS gateway contract.

Three decisions worth recording:

**The challenge token has its own audience.** After a correct password, the user gets a token whose audience is `ams-mfa-challenge`, valid for five minutes, useful only at the verify endpoint. The tempting alternative — an access token with `MfaPending = true` — means every endpoint must remember to check the flag, and the first one that forgets is a complete bypass. A distinct audience makes the bearer middleware reject it everywhere by default.

**Enrollment is two steps.** The secret is stored, but MFA is not enabled until the user proves they can produce a code from it. Enabling on generation locks out everyone whose QR scan silently failed.

**`LastLoginOnUtc` is stamped after the second factor, not the first.** Recording it at password acceptance makes the audit trail claim access that was never granted.

Recovery codes are hashed like passwords and marked used rather than deleted, so the trail shows one was spent.

---

## 5. The asset timeline

Two audit trails exist and they answer different questions.

`AssetEvent` is the business-meaningful stream: "Allocated to Arun Prakash". Append-only, never updated, never deleted. It carries name *snapshots* beside the real foreign keys, so an entry still reads correctly after an employee is renamed, while staying joinable.

`AssetFieldAudit` is the field-level trail: `CurrentEmployeeId 3 → 7`. Written by a `SaveChanges` interceptor from EF's change tracker, so it captures edits made anywhere without each feature remembering to log them. Secrets are excluded by name — a change log that records a password hash is a second, unguarded copy of it.

The timeline is for people. The field audit is for disputes.

### 5.1 Why writes go through a port

Allocation, return, movement receipt, transfer completion, physical verification and agent inventory all end the same way: the asset row moves and the timeline records why. Both writes must land together.

`IAssetStateWrites` exists so that rule lives in one implementation instead of in six callers' good intentions. It enlists in the caller's transaction and never calls `SaveChanges` — the caller owns the boundary, because an approval also writes the approval row and the allocation row, and all of it commits or none of it.

---

## 6. Concurrency

Three mechanisms, each for a different failure.

**`rowversion`** on anything two people edit — catch `DbUpdateConcurrencyException`, prompt reload.

**Filtered unique indexes** for rules that must survive a race. `UX_AssetAllocation_OneActivePerAsset` is the important one: two admins allocating the same spare laptop at the same instant both pass a read-then-write check, and only the database can stop the second. The loser surfaces as SQL error 2601 and is translated into a readable conflict.

**A sequence** for request numbers. Counting rows and adding one is a read-then-write race that produces duplicate ticket numbers and rejects an innocent user for a reason they cannot act on.

---

## 7. Time

Everything stored is UTC; Schema v2 defaults every `datetime2` to `SYSUTCDATETIME()`.

But most of the questions this system answers are about *days*: "expires in 13 days", "not verified this cycle", "no heartbeat for 7 days", "1–3 years old". A day is a local-calendar concept, and deriving it from a UTC timestamp is off by one for half of every day, in a way that only shows up near midnight and gets dismissed as a fluke.

`IClock` therefore exposes both `UtcNow` and `Today`, and `Today` resolves through the configured IANA zone. `InvariantGlobalization` stays off because without ICU that zone cannot be resolved at all.

---

## 8. SAP S/4HANA

SAP is the system of record for financial fields. Those columns are read-only in the UI; the inbound pull upserts on `SapAssetNumber`.

Outbound work is **queued, never inline**. A transfer that has already happened physically must not fail because SAP is unreachable, and an operator must never wait on a remote system to finish an action that is already true in the world. `SapSyncStatus = 'Pending'` is drained by the worker with retry and a circuit breaker.

Because the inbound sync writes rows the API never sees, anything the API validates *and* SAP can write needs a check constraint as well as application validation.

### 8.1 The wire format is the risk

SAP Gateway speaks OData v2, and three of its conventions have a wrong reading that produces a plausible number rather than an error:

- Dates arrive as `/Date(1698883200000)/` — epoch milliseconds in a string, sometimes with a trailing offset. The offset is a display hint; the epoch part is already UTC, and applying the offset as well double-shifts the value. Everything is read as `DateTimeKind.Utc`, because `Unspecified` passes every test on a UTC build agent and shifts every capitalisation date in production.
- Decimals arrive **quoted**, deliberately: an amount that round-trips through a JSON number has been through a binary float. Parsing is pinned to the invariant culture — under a comma-decimal locale `"1234.56"` reads as 123456, silently, with nothing thrown.
- Every payload is wrapped in `d`, and a collection again in `results`. An empty set and a single entity are shaped differently, and neither is an error.

A present-but-unreadable date is an exception, never a null. A gateway that started sending ISO 8601 is a change worth failing the run over, not one that should quietly blank a column.

### 8.2 Delta, watermark, and direction of travel

The inbound pull asks for what changed since a watermark held per sync type in `SapSync.SapSyncWatermark`, and moves it **only forwards**, only as far as the newest record it actually applied. A watermark that followed whatever the last page contained would walk backwards on a back-dated correction and re-read the same window every night from then on.

The next window is asked for with `ge`, not `gt`: re-reading the boundary record is free because the apply is an upsert, while missing a second record that shares a timestamp is a gap nobody notices until an audit. A run that fails leaves the watermark alone, so the retry covers the same window rather than skipping it. Each page saves as it completes — a run that dies on page forty has still done thirty-nine pages of real work.

An asset present in SAP but not in the register is **logged and skipped**, never created. That is a reconciliation finding for a person, not a row to conjure from a finance extract. Matching is on `SapAssetNumber`, falling back to serial number for assets that have none — the go-live case, where nothing would ever match without it.

### 8.3 Posting outbound

SAP rejects any modifying request without a CSRF token, so the drain fetches one immediately before each post. It is not cached: the token is bound to the session cookie issued with it, and a stale token fails in exactly the same way as a missing one.

Records are marked one at a time, as they go. Batching the marks means a crash half way through leaves records that reached SAP still flagged pending, and the next run posts them again — a double posting in a finance system is considerably worse than a retry that finds nothing to do. A record that SAP refuses is marked **Failed**, not left pending: failing forever in silence is how a queue stops being looked at.

Retry, timeout and the circuit breaker sit on the HTTP handler pipeline rather than in the calling code, so every call gets them and no call has to remember. The integration ships **disabled**; turning it on is a deliberate act in one configuration section.

---

## 9. The discovery agent

A .NET Worker Service on each PC posts a full inventory daily and a health heartbeat every few minutes, authenticated by an API key whose hash — never the key — is stored.

**Agent data is advisory.** It updates technical specifications and health. It never changes ownership, status or financial fields, and it never creates an asset. An unmatched machine goes to `DiscoveredDevices` for a human to review. Automatic creation from network discovery produces a registry full of plausible duplicates that nobody trusts, and an untrusted registry is the same as no registry.

Software inventory comes from the registry uninstall keys, never `Win32_Product` — querying that class triggers an MSI repair on every installed product.

### 9.4 What the worker runs

Hangfire, with job state in the AssetManagement database rather than a separate Redis: one thing to back up, one thing to restore, and these jobs are far too low-volume for SQL Server storage to be the bottleneck.

| Job | Cadence | Why that cadence |
| --- | --- | --- |
| Email outbox drain | every minute | An email about an approval is worth little an hour after the approval |
| SAP transfer drain | every 5 minutes | Immediate enough to feel live, rare enough not to hammer SAP |
| Device health alerts | hourly | A disk filling up is a problem measured in days |
| SAP asset pull | 02:00 daily | Financial fields change on a finance department's cadence |
| Health history purge | 03:30 daily | After the pull, well away from any working hour |

Every job is a thin wrapper: it resolves a service published by the module that owns the data and calls it. The scheduling lives in the worker; the rules live in the module. A job that reached into another module's `Domain` directly would be the boundary broken by the one caller the architecture test does not scan — `AMS.Worker` is a different assembly.

`AssetHealthHistory` is the only table that grows without bound — every machine writes a row every few minutes — so it is the only thing anything deletes. Ninety days answers "was it like this last quarter" and keeps a database restore from becoming the slow part of a disaster recovery.

Email is queued and drained for the same reason the SAP push is: an approval that already happened must not fail because a mail server is down, and nobody should wait on SMTP to learn whether their allocation went through. The row is also the record that the system tried — a send that happens inline and fails leaves nothing behind but a log line, and "did they ever get told?" is the question that actually gets asked. Five attempts covers a mail server restarting; past that the message is marked Failed, because a bad address retried forever fills the log with one failure and hides every other.

Heartbeats are not queued when offline. Stale metrics are worthless; a CPU reading from four hours ago is not information.

### 9.1 Resolving the queue

A discovered machine leaves the queue three ways, all of them a person's decision: **ignored**, **linked** to an asset that already exists, or **registered** as a new one.

Linking stamps the serial and hostname onto the asset, because that is what stops the machine reappearing tomorrow — the agent matches on those fields, and until they are on the asset the match keeps failing. It only fills blanks: a serial somebody read off the chassis is evidence, one a machine reported is a claim, and letting the claim win means a mislabelled PC quietly rewrites the register.

Registering goes through `IAssetInventoryWrites.RegisterFromDiscoveryAsync`, reachable only from an administrator's explicit review. The intake path cannot call it. The new asset is **In Stock and unheld** — what a machine reports says nothing about who owns it, and guessing would put a holder on the record nobody approved.

Agent keys are revocable, and revoking keeps the row. Every machine carrying a leaked rollout key stops reporting the moment it is revoked, which beats reinstalling across the estate; the row stays so the audit shows the key existed and when it stopped.

### 9.2 One set of health thresholds

`HealthAlertEvaluator` holds the numbers — 90% disk, 85% memory, 30 days without a reboot, 7 days silent — and lives in `Discovery/Contracts` rather than `Discovery/Domain` because the reports read them too, and a published rule is the only kind another module may depend on.

A screen and an alerting job that disagree about what "low disk" means teach people to distrust both. The thresholds are constants rather than configuration because they get tuned in the first week of a rollout and then never again, and a stored flag would need every row rewritten to change one number.

### 9.3 The software catalogue

The catalogue records what was **bought**; the agents report what is **installed**. They are joined by name at report time with no foreign key between them, and that gap is the point: a title can be installed long before anybody catalogues it, and a compliance report assembled from one table can only ever agree with itself.

Uncatalogued titles therefore appear in the compliance report flagged `IsUnlicensed`, and over-installation shows as a negative seat count rather than a figure clamped at zero — the negative number is exactly how many licences somebody has to buy.

Catalogue entries deactivate rather than delete. A licence held last year is part of the answer to "were we compliant in March", and removing the row removes the evidence, not the obligation.

---

## 10. Angular

Standalone components, signals, zoneless, `OnPush`. The API client is generated from OpenAPI — a hand-written HTTP service is a second copy of the contract that drifts.

**DevExtreme only** for interactive controls. The reason is not preference: a codebase that mixes native inputs with a control library ends up with two focus models, two validation stories and two sets of accessibility bugs, and the mix is invisible in review because both render fine.

Route guards check capabilities, mirroring the server. The client hides what the server would refuse. It does not enforce anything — every guard has a server-side counterpart, and the server is the one that matters.

---

## 11. Testing

Ordered by what fails expensively: capability resolution, branch scoping, the transactional paths, concurrency and idempotency, MFA, module boundaries.

Every endpoint is tested on both halves. A suite of happy paths tells you the code runs, not that it is right — and in this system the interesting behaviour is almost entirely in the refusals: the asset that is already allocated, the transfer that is not approved yet, the branch the caller cannot see, the recovery code that was already spent.

Not-found and not-permitted deliberately return the same response, and the tests assert that they stay indistinguishable.

### 11.1 The coverage gate

`tools/Check-Coverage.ps1` runs both suites and fails below **90% line coverage** — currently 94.6%.

The threshold is not in `coverage.runsettings`, and that is deliberate: the XPlat collector accepts a `Threshold` element and then ignores it. A run at 91% passes a bar set to 99 without a word, which is worse than no gate at all because it reads as a guarantee in the build log. The script parses the report and sets the exit code.

It merges the two reports by file and line rather than summing them. Both suites measure the same assembly, so adding them counts every source line twice — once as covered by the suite that exercises it and once as uncovered by the suite that does not, which reads as roughly half the real figure.

Excluded: generated EF migrations, which every run already proves by creating a database from them, and the two `Program.cs` files, which are host wiring. 90 rather than 100 because a number that can only be reached by testing generated code gets reached by testing generated code, and a suite padded with assertions nobody believes is worse than a smaller one everybody does.

The reports are the exception to "test through the API and trust EF": they are hand-written SQL, so a column rename elsewhere breaks them at runtime rather than at build time. Every report therefore has an integration test that asserts a real figure against seeded rows, and the shared helper puts the response body into the failure message — "expected 200, got 500" without the server's complaint turns a typo into a bisect.

Each branch-scoped report is also tested from a user with **no** branches at all. An empty list has to render as a predicate matching nothing; read as an absent filter instead, it hands one branch's administrator the whole organisation.

---

## 12. Build order

1. **Foundation** — Identity, Organization, Assets, QR tagging.
2. **Lifecycle** — Allocations, acknowledgements, Movements, Transfers, timeline wired through the write port.
3. **Operations** — ServiceDesk, Notifications, Verification and the mobile capture flow.
4. **Integration** — Contracts and the reminder job, custom fields, SAP sync, exception reports and the dashboard.
5. **Fleet** — discovery agent endpoints, rollout, licence compliance and health alerting.
