# AssetManagement — Module & Feature Breakdown

Developer reference for the IT Asset Management application, mapped to the `AssetManagement` database (Schema v2). Each module lists its features, the tables it owns, and the roles that use it.

**Roles:** SuperAdmin (SA) · BranchAdmin (BA) · Technician (TE) · Employee (EM)

---

## Module Overview

| # | Module | Purpose | Primary Tables | Roles |
|---|--------|---------|----------------|-------|
| 1 | Authentication & Users | Login, roles, account security | Users, Roles | All |
| 2 | Organization Master | Locations, departments, vendors, employees | Locations, Departments, Vendors, Employees | SA, BA |
| 3 | Asset Master | Asset registry + hardware/software/purchase details | Assets, AssetHardwareDetails, AssetSoftwareDetails, AssetPurchaseDetails | SA, BA |
| 4 | Custom Fields Engine | Metadata-driven fields per asset category | CustomFieldDefinitions, CustomFieldOptions, AssetCustomValues | SA (define), BA (fill) |
| 5 | Allocation & Returns | Assign assets to employees, approval flow, returns | AssetAllocations, AssetAllocationApprovals, AssetReturnImages | SA, BA, EM |
| 6 | Movements & Logistics | Transfers, shipments, handover to HO | AssetMovements | SA, BA |
| 7 | Service Desk | Support tickets, asset issues, new-service requests | ServiceRequests + detail/item/attachment/history tables | All |
| 8 | Contracts & AMC | Contract lifecycle, renewals, expiry reminders | Contracts, ContractAssets, ContractDocuments, ContractReminder* | SA |
| 9 | Audit & History | Immutable asset event stream + field-level audit | AssetEvents, AssetFieldAudits | SA, BA (read) |
| 10 | Application Access | Track which apps each employee can use | Applications, EmployeeApplications | SA, BA |
| 11 | Notifications & Email | In-app alerts, SMTP profiles | Notifications, EmailSettings | All / SA |
| 12 | Reports & Dashboards | Ageing, exception reports, management KPIs | 9 reporting views | SA, BA |
| 13 | QR Tagging & Identification | Generate, print, scan QR/barcode labels | Assets (QRCodeValue, BarcodeValue) | SA, BA, TE |
| 14 | Physical Verification (Mobile) | QR + GPS + photo asset audits by cycle | PhysicalVerificationCycles, PhysicalVerifications | SA, BA, TE |
| 15 | Transfer Requests & Approvals | Emp/Dept/Branch/CostCenter transfers with approval | AssetTransferRequests | SA, BA |
| 16 | SAP S/4HANA Integration | Master data sync, assignments, PV status | SapSyncLogs, Assets SAP fields | System/SA |
| 17 | Acknowledgement & Site Mapping | Digital consent + signature; installation-asset sites | AssetAcknowledgements, AssetSiteMappings, CustomerSites | BA, EM |
| 18 | Discovery Agent & Device Monitoring | Auto hardware/software discovery + live health from each PC | AssetHealth, AssetHealthHistory, AssetInstalledSoftware, SoftwareCatalog, DiscoveredDevices, AgentApiKeys | System/SA |

---

## 1. Authentication & Users

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Login | Username + password authentication | Verify against `PasswordHash` (PBKDF2/bcrypt). Never store plaintext. |
| Role-based access | SuperAdmin / BranchAdmin / Technician / Employee | `Users.RoleId` → `Roles`. Enforce via policy-based authorization. |
| Forced password change | First login / admin reset | `MustChangePassword` bit. |
| Account lockout | Lock after repeated failures | `IsLocked` bit; track attempts app-side. |
| Employee linkage | One login per employee (optional) | `UQ_Users_Employee` enforces 1:1. |
| Last login tracking | Security visibility | Update `LastLoginOn` on success. |

## 2. Organization Master

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Location/branch CRUD | Branches with unique codes, HO flag | `Locations.IsHeadOffice` drives handover logic. |
| Department CRUD | Active/inactive departments | Unique name constraint. |
| Vendor CRUD | Suppliers for purchases and contracts | Referenced by AssetPurchaseDetails and Contracts. |
| Employee directory | Codes, contact info, dept, location | `EmployeeCode` unique. Import via Excel is a common ask. |
| Reporting hierarchy | Manager per employee | Self-FK `ReportingManagerId` (replaces old BranchManagers table). |

## 3. Asset Master

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Asset CRUD | Register assets with unique AssetNumber | Soft delete via `IsDeleted`; never hard-delete. |
| Category & status | FK-driven, admin-managed lookups | Category hierarchy supported (ParentCategoryId). |
| Hardware details | Make, model, CPU, RAM (numeric GB), storage | 1:1 table, PK = AssetId. |
| Software details | OS, Office, AutoCAD, antivirus | License keys stored encrypted (VARBINARY). |
| Purchase & warranty | Vendor, PO, invoice, cost, warranty dates | Check constraint: warranty end ≥ start. |
| Asset ageing | Auto-computed from AcquisitionDate | Computed column `AgeInDays`; bands in `vw_AssetAgeing`. Read-only in EF (`HasComputedColumnSql`). |
| Physical verification | Record last check date/person | `LastPhysicalCheckOn/By`; log an `AssetEvents` row too. |
| ERP reference | External ERP asset number | Separate column, not mixed with AssetNumber. |
| SAP master fields | SAP asset no, asset class, plant, cost center, capitalization date | Synced from SAP S/4HANA (see Module 16); `UX_Assets_SAPNo` unique. |
| Calibration tracking | Start/end dates for calibrated instruments | Check constraint end ≥ start; expiry surfaces in `vw_ExpiryDue`. |
| QR/Barcode value | Unique tag value per asset | `UX_Assets_QRCode` filtered unique index (see Module 13). |
| Concurrency | Prevent lost updates | `RowVer` rowversion; map `.IsRowVersion()`. |

## 4. Custom Fields Engine

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Field definitions | Admin defines fields per category | Types: Text, Number, Percentage, Date, Boolean, Dropdown. |
| Validation rules | Required, min/max, regex, default | **Enforced in app layer** — SQL stores the rules only. |
| Dropdown options | Managed option lists per field | Retire via `IsActive`, don't delete in-use options. |
| Dynamic asset form | Render fields for the asset's category | Load defs by `AssetCategoryId`, order by `DisplayOrder`. |
| Typed storage | Fast numeric/date queries | Fill `ValueNumber` / `ValueDate` / `OptionId` by FieldType, plus canonical `Value` text. |
| Reporting | Readable values | `vw_AssetCustomValues` resolves options and formats. |

## 5. Allocation & Returns

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Allocation approval flow | BA requests → approval → allocation | `AssetAllocationApprovals` status machine: Pending → BranchApproved → Approved/Rejected/Cancelled. |
| Allocate asset | One open allocation per asset | Filtered unique index `UX_Alloc_OneActivePerAsset` guarantees it — handle the unique violation gracefully. |
| Return request (EM) | Employee initiates return | Sets `ReturnRequestedOn`. |
| Return receive (BA) | Admin confirms receipt | Sets `ReturnedOn`, `ReceivedByUserId`; sync `Assets.CurrentEmployeeId`/status in same transaction. |
| Return condition images | Photo evidence on return | `AssetReturnImages` tied to the AllocationId. |
| Expected return date | For temporary issues | `ExpectedReturnDate`; overdue list = active allocations past this date. |
| Consent & digital signature | Employee signs undertaking; manager approves | `AssetAcknowledgements` per allocation (Module 17); block "Completed" allocation state until ack done if policy requires. |
| Status | Derived, never contradictory | Computed `AllocationStatus`: Active / ReturnRequested / Returned. |
| Event logging | Every step recorded | Write `AssetEvents` (Allocated, ReturnRequested, Returned). |

## 6. Movements & Logistics

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Branch transfer | Move asset between locations | `MovementType = 'Transfer'`. |
| Shipment tracking | Courier, tracking no, challan, invoice | Same table; from ≠ to enforced by check constraint. |
| Handover to HO | Branch returns asset to head office | `MovementType = 'HandoverToHO'`; document upload path. |
| Receive at destination | Confirm receipt, remarks | Status: InTransit → Received/Cancelled; update `Assets.CurrentLocationId` on receive. |
| Event logging | Shipped/Received into AssetEvents | Link via `MovementId`. |

## 7. Service Desk (unified pipeline)

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Support tickets | Hardware/software/network issues | `RequestKind = 'SupportTicket'`; auto-number e.g. TKT-2026-000123. |
| Asset issue reporting | Employee reports fault on own asset | `RequestKind = 'AssetIssue'`; `AssetId` FK (or `ManualAssetText`). |
| New service requests | New joiner / new asset / access needs | `RequestKind = 'NewService'` + `NewServiceRequestDetails` (email, ERP, DMS, VPN flags) + `NewServiceRequestItems` (category + quantity line items). |
| Raise on behalf | Request for another employee | `OnBehalfOfEmployeeId`. |
| Category/subcategory | Admin-managed | RequestCategories → RequestSubCategories. |
| Priority & SLA | Low/Medium/High/Critical | Check constraint; SLA timers app-side using `CreatedOn`. |
| Assignment | To technician and/or team | `AssignedToUserId`, `AssignedTeamId`. |
| Status workflow | Open → Assigned → InProgress → OnHold → Resolved → Closed/Rejected | `RequestStatuses.IsClosedState` drives open-queue filters. |
| Attachments | Requester + resolution files | `RequestAttachments.AttachmentType`. |
| Full history | Every status/assignee change logged | Insert `RequestHistories` on every transition. |
| Dashboard | Open queue with age in hours | `vw_OpenRequests`. |

## 8. Contracts & AMC

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Contract CRUD | AMC, licenses, leases, support | Unique ContractNumber; soft delete. |
| Link assets | Many assets per contract | `ContractAssets` with duplicate-link prevention. |
| Documents | Agreements, invoices | `ContractDocuments`; store files outside DB, path only. |
| Expiry reminders | 60/30/15/7-day emails (configurable) | Background job (HostedService/Hangfire) scans `IX_Contracts_EndDate`; log to `ContractReminderLogs`. |
| Auto-renew tracking | Renewal count, auto-renew flag | Increment `RenewalCount` on renew action. |
| Encrypted license keys | Keys never stored readable | `LicenseKeyEncrypted` VARBINARY; decrypt in app with Key Vault/DPAPI key. |

## 9. Audit & History

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Asset event timeline | Immutable lifecycle stream | `AssetEvents`: Created, Allocated, Returned, Shipped, Received, Repaired, Scrapped, PhysicallyVerified, ContractLinked… Append-only — no UPDATE/DELETE. |
| Snapshots + FKs | History survives renames, stays joinable | Name snapshot columns beside real FKs. |
| Source linking | Jump from event to its record | AllocationId / MovementId / ServiceRequestId / ContractId. |
| Field-level audit | Old/new value per column change | `AssetFieldAudits`; write from EF `SaveChanges` interceptor comparing ChangeTracker entries. |
| Timeline UI | Per-asset chronological view | `IX_AE_Asset (AssetId, EventOn DESC)` supports it directly. |

## 10. Application Access

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Application master | List of internal apps | Unique names. |
| Grant access | Per employee, with app login id | Filtered unique index: one *active* grant per app per employee. |
| Revoke access | Historical trail preserved | Set `RevokedOn` — never delete rows. |
| Offboarding view | All access for a leaving employee | Query grants where `RevokedOn IS NULL`. |

## 11. Notifications & Email

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| In-app notifications | Per-user alerts with deep links | `IX_Notif_UserUnread` for badge counts; mark-read endpoint. |
| SMTP profiles | Multiple sender configs, one default | `EmailSettings`; password encrypted VARBINARY. |
| Trigger points | Allocation, returns, ticket updates, contract expiry | Fire from domain services; keep email sending async (queue). |

## 12. Reports & Dashboards

| Feature | Description | Source |
|---------|-------------|--------|
| Asset ageing report | Age bands: <1y, 1–3y, 3–5y, 5+y + warranty flag | `vw_AssetAgeing` |
| Active allocation register | Who holds what, where | `vw_ActiveAllocations` |
| Open request queue | Kind, priority, assignee, age in hours | `vw_OpenRequests` |
| Custom field report | Category-specific specs across assets | `vw_AssetCustomValues` |
| **Exception: PV pending** | Assets not verified in the active cycle | `vw_PV_PendingAssets` |
| **Exception: unmapped assets** | Active assets with no employee mapping | `vw_UnmappedAssets` |
| **Exception: expiry due** | Warranty, calibration, AMC/contract due ≤ 60 days | `vw_ExpiryDue` |
| **Exception: missing/scrap/repair** | From PV condition + asset status | `PhysicalVerifications.WorkingCondition`, `AssetStatuses` |
| Employee / branch / cost-center listing | Slice assets any dimension | Queries over `Assets` FKs |
| Asset value analytics | Value by location, department, cost center | `vw_AssetValue` |
| **Management dashboard** | Total, verified, pending PV, missing, mapped/unmapped, under repair, disposed, agents reporting today, stale agents, unregistered devices | `vw_DashboardSummary` (single row of KPIs) |
| **Agent: stale devices** | Not reporting in 7+ days — possible missing device | `vw_StaleAgents` |
| **Agent: health alerts** | Low disk, high memory, long uptime | `vw_DeviceHealthAlerts` |
| **Agent: licence compliance** | Over-deployed or blacklisted software | `vw_SoftwareCompliance` |
| **Agent: unregistered devices** | Discovered machines awaiting admin review | `DiscoveredDevices` where Status = 'Pending' |
| PV completion report | Generated at end of a cycle | Aggregate `PhysicalVerifications` by cycle; export PDF/Excel |
| Duplicate detection | Same serial/QR entered twice | Prevented by unique indexes; report any legacy dupes pre-migration |
| Idle assets | In Stock beyond N days | `Assets` status + last `AssetEvents` date |

## 13. QR Tagging & Identification

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| QR generation | Unique QR per asset | Encode `QRCodeValue` (recommend the AssetNumber or a GUID); QRCoder/ZXing library. |
| Label printing | Print & affix physical labels | Batch label PDF (Avery-style layout) per location. |
| Scan to view | Instant asset details on scan | Mobile scan → lookup by `QRCodeValue` (unique index = O(1)). |
| Barcode support | Alternate/legacy barcode | `BarcodeValue` column. |
| Re-tagging | Damaged label replacement | Regenerate value, log old→new in `AssetFieldAudits`. |

## 14. Physical Verification (Mobile App)

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Verification cycles | Create annual/quarterly PV campaigns | `PhysicalVerificationCycles`; one Active at a time recommended. |
| QR scan verification | Scan → auto-populate asset, holder, department | Store raw `ScannedQRValue`; mismatch vs `Assets.QRCodeValue` = flag. |
| GPS capture | Auto lat/long + branch + timestamp | `GpsLatitude/GpsLongitude` DECIMAL(9,6); anti-fraud evidence. |
| Photo capture | Camera photo of the asset | `PhotoPath`; store file in blob/disk, path in DB. |
| Condition recording | Good / Repair / Scrap / Missing | Check constraint; one record per asset per cycle (`UQ_PV`). |
| Status update during PV | Condition can update asset status | Set `StatusUpdatedToId` + update `Assets.AssetStatusId` + `AssetEvents` (PhysicallyVerified) in one transaction. |
| Serial verification | Confirm physical serial matches | `SerialVerified` bit. |
| Verifier auto-record | Logged-in user + timestamp | `VerifiedByUserId`, `VerifiedOn` default. |
| PV completion report | Report after cycle completion | Aggregate verified/pending/missing; sync summary to SAP. |
| Offline mode (mobile) | Scan without connectivity | Queue records locally, sync later; handle `UQ_PV` conflict on upload. |

## 15. Transfer Requests & Approvals

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Four transfer types | Employee↔Employee, Dept↔Dept, Branch↔Branch, CostCenter↔CostCenter | `TransferType` check constraint; fill only relevant From/To pairs. |
| Approval workflow | Request → Approve/Reject → Complete | Status machine in `AssetTransferRequests`; approver from role/hierarchy. |
| Mapping update on completion | Employee/dept/location/cost center updated | On Complete: update `Assets` columns, close/open `AssetAllocations` if employee transfer, write `AssetEvents` — one transaction. |
| Physical movement link | Branch transfers spawn a shipment | `MovementId` FK → `AssetMovements`. |
| SAP synchronization | Push transfer to SAP | `SapSyncStatus` per request; retry Failed via background job. |

## 16. SAP S/4HANA Integration

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Read asset master (inbound) | Asset no, description, class, serial, plant, cost center, location, purchase value, capitalization date, PO, vendor, calibration & warranty dates | Scheduled pull via SAP OData/BAPI → upsert `Assets` + `AssetPurchaseDetails`, match on `SAPAssetNumber`; set `LastSapSyncOn`. |
| Update assignments (outbound) | Push employee mapping changes | On allocation/return events. |
| Sync transfers (outbound) | Push completed transfer requests | Driven by `SapSyncStatus = 'Pending'`. |
| Update PV status (outbound) | Push verification results per cycle | Batch after cycle completion. |
| Attach documents | Verification photos, consent forms to SAP | Via SAP DMS/GOS attachment APIs. |
| No duplicate entry | SAP is master for financial fields | Make SAP-owned fields read-only in the app UI. |
| Sync audit | Every attempt logged | `SapSyncLogs` (direction, status, message); dashboard for Failed; idempotent retries. |

## 17. Acknowledgement & Site Mapping

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Consent form generation | Undertaking PDF per allocation | Generate from template, store path in `AssetAcknowledgements`. |
| Digital signature | Employee signs on mobile/web | Signature image capture; status → PendingManagerApproval. |
| Manager approval | Reporting manager confirms | `ManagerUserId` from `Employees.ReportingManagerId`; status → Completed. |
| Customer site master | Project/installation sites with GPS | `CustomerSites`. |
| Installation asset mapping | Asset ↔ customer site, one active site per asset | `AssetSiteMappings` + filtered unique index; removal sets `RemovedOn`. |
| Repair/replacement from site | Raise service request against installed asset | Reuse Module 7 (`ServiceRequests` with `AssetId`). |

## 18. Discovery Agent & Device Monitoring

Client component: **AssetDiscoveryAgent** — .NET 8 Worker Service on each laptop/PC
(console app for testing, Windows Service in production, deployed via GPO/Intune/SCCM).

| Feature | Description | Notes for Dev |
|---------|-------------|---------------|
| Auto hardware discovery | Make, model, chassis type, BIOS serial, CPU, RAM, disks, monitors, MAC/IP | WMI queries; daily full scan. Upsert into `AssetHardwareDetails`. |
| Auto software discovery | Installed apps: name, version, publisher | Registry Uninstall keys — **never `Win32_Product`** (triggers MSI repair). Upsert `AssetInstalledSoftware` on `UQ_AIS`; mark absent rows `IsRemoved = 1`. |
| OS & antivirus detection | OS caption/build/arch, registered AV products | Upsert `AssetSoftwareDetails`. |
| Battery health | Full-charge ÷ design capacity as % | Writes the `battery_health` custom field via `AssetCustomValues`. |
| Asset matching | Agent payload → existing asset | Match on `Assets.SerialNumber` = BIOS serial, fallback `Hostname`. |
| Unregistered device queue | No match = admin review, not silent creation | `DiscoveredDevices` (Pending → Linked/Registered/Ignored) with raw JSON kept for review. |
| Live health heartbeat | CPU %, RAM %, per-drive free, uptime, logged-in user | Every ~5 min → overwrite `AssetHealth`; optional trend rows in `AssetHealthHistory` (purge >90 days). |
| Stale agent detection | Not reporting in 7+ days = possibly missing | `vw_StaleAgents`; feeds the missing-asset exception report. |
| Health alerts | Low disk, high memory, no reboot in 30+ days | `vw_DeviceHealthAlerts`; can auto-raise a `ServiceRequests` ticket. |
| Licence compliance | Installs vs licensed seats; blacklisted software | `SoftwareCatalog` + `vw_SoftwareCompliance`; link to the licence `Contract`. |
| Agent authentication | `X-Api-Key` header per rollout batch | `AgentApiKeys` stores **hash only** + prefix for identification; validate in middleware, update `LastUsedOn`. |
| Offline resilience | No connectivity = no data loss | Agent queues failed inventory posts to disk, flushes on reconnect; heartbeats are not queued (stale metrics are worthless). |
| Change auditing | Hardware/software changes recorded | Diff on upsert → `AssetFieldAudits` rows + `AssetEvents` ('AgentInventory'). Detects silent RAM/disk swaps. |

**Endpoints:** `POST /api/agent/inventory` (full snapshot), `POST /api/agent/heartbeat` (metrics).
Both behind API-key middleware. Deploy only on company-managed devices under IT/monitoring policy.

---

## Cross-Cutting Rules (apply in every module)

1. **UTC everywhere** — all datetime2 defaults are `SYSUTCDATETIME()`; convert to local time in the UI only.
2. **Soft delete** — Assets and Contracts use `IsDeleted`; add global query filters in EF Core (`HasQueryFilter(x => !x.IsDeleted)`).
3. **Optimistic concurrency** — every `RowVer` column maps with `.IsRowVersion()`; catch `DbUpdateConcurrencyException` and prompt reload.
4. **Computed columns are read-only** — `AgeInDays`, `AllocationStatus` need `.HasComputedColumnSql(...)`.
5. **Transactions for multi-table writes** — allocation, return, movement-receive, and scrap each touch Assets + child table + AssetEvents; wrap in one transaction.
6. **Secrets** — password hashing (ASP.NET Identity hasher or bcrypt) and VARBINARY encryption for SMTP/license/OS keys via a key outside the DB.
7. **Numbering service** — TKT-/SRQ-/asset numbers generated by a sequence or dedicated service to avoid duplicates under concurrency.
8. **Agent data is advisory** — discovery results update technical specs and health, but never change ownership, status, or financial fields on their own; anything unmatched goes to the `DiscoveredDevices` review queue.

## Suggested Build Order

Phase 1: Auth & Users → Organization Master (incl. Cost Centers, Plants) → Asset Master + QR Tagging.
Phase 2: Allocation & Returns + Acknowledgements → Movements → Transfer Requests → Audit events wired in.
Phase 3: Service Desk → Notifications → Physical Verification mobile flow.
Phase 4: Contracts & reminders job → Custom Fields Engine → SAP Integration → Exception Reports & Dashboard.
Phase 5: Discovery Agent endpoints + agent rollout → licence compliance & health alerting.
