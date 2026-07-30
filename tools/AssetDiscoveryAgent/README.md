# Asset Discovery Agent

.NET 10 Worker Service (`net10.0-windows`) that runs on every company laptop/PC, discovers
full hardware + software inventory via WMI, and posts it to the **AssetManagement** system.
Also sends a lightweight health heartbeat (CPU, RAM, disk, uptime, logged-in user) every
few minutes.

> Deploy only on company-owned/managed devices with appropriate policy consent.

Part of the AMS solution (`src/Backend/AMS.slnx`), so the repository-wide gates in
`Directory.Build.props` apply here too: warnings are errors, nullable reference types are
on, package versions come from `Directory.Packages.props`, and `BannedSymbols.txt` is
enforced. Two consequences are visible throughout the code:

- **No ambient clock.** `DateTime.UtcNow` is banned; the agent injects `IClock`
  (`Time/IClock.cs`). The inventory cadence — "has a day passed since the last full
  scan?" — is the only real scheduling decision the agent makes, and it is now testable
  without waiting a day. `Time/SystemClock.cs` carries the single narrow `RS0030`
  suppression that funnels every timestamp through one line.
- **No `double`.** Every capacity, size and percentage is `decimal`. Battery health, CPU
  load, memory pressure and free-disk percentages are compared against alert thresholds
  server-side, and a binary-floating-point reading lands on the wrong side of an exact
  boundary such as "free disk below 10%".

## What it collects

| Area | Details | Maps to DB |
|------|---------|-----------|
| System | Hostname, domain, logged-in user, manufacturer, model, Laptop/Desktop type | Assets.Hostname, HardwareDetails.Make/Model |
| BIOS | Serial number (the **matching key**), BIOS version | Assets.SerialNumber |
| CPU | Name, cores, logical cores, max clock | HardwareDetails.Processor |
| Memory | Total GB + per-stick manufacturer/capacity/speed | HardwareDetails.MemoryGB |
| Disks | Model, serial, size, SSD/HDD | HardwareDetails.StorageGB |
| Monitors | Manufacturer, model, serial (EDID via WmiMonitorID) | HardwareDetails.Monitor/MonitorSerialNo |
| Network | MAC + IP per enabled adapter | (reference/troubleshooting) |
| OS | Caption, version, build, architecture, install date, last boot | SoftwareDetails.OS |
| Software | Installed apps from registry Uninstall keys (name, version, publisher) | Software compliance reports |
| Antivirus | Registered AV products (SecurityCenter2) | SoftwareDetails.Antivirus |
| Battery | Design vs full-charge capacity → health % | Custom field `battery_health` |
| Heartbeat | CPU %, RAM %, per-drive usage, uptime hours | Live monitoring dashboard |

## Run locally (console mode)

```bash
dotnet run
```

Runs the same loop in a console window — ideal for testing before service install.

## Deploy as Windows Service

```powershell
dotnet publish -c Release -r win-x64 -o "C:\Program Files\AssetDiscoveryAgent"
# edit appsettings.json (ApiBaseUrl + ApiKey), then as Administrator:
.\install.ps1
```

The service runs as LocalSystem (required for WMI + HKLM registry), auto-starts,
and auto-restarts on failure. Roll out via GPO/Intune/SCCM for fleet deployment.

## Configuration (appsettings.json)

| Key | Default | Meaning |
|-----|---------|---------|
| Agent:ApiBaseUrl | — | AssetManagement server URL |
| Agent:ApiKey | — | Sent as `X-Api-Key`; issue per org, validate server-side |
| Agent:HeartbeatIntervalMinutes | 5 | Metrics frequency |
| Agent:InventoryIntervalHours | 24 | Full scan frequency |

Offline resilience: failed inventory posts are queued to `offline-queue\` and flushed
on the next successful connection (newest 20 kept). Heartbeats are not queued.

## Server side — endpoints to add to your ASP.NET app

```csharp
[ApiController]
[Route("api/agent")]
public class AgentController : ControllerBase
{
    // Validate X-Api-Key in a filter/middleware before these run.

    [HttpPost("inventory")]
    public async Task<IActionResult> Inventory([FromBody] AssetInventory dto)
    {
        // 1. Match asset: Assets.SerialNumber == dto.Hardware.BiosSerialNumber
        //    (fallback: Hostname). If no match -> create as "Discovered, unregistered"
        //    for admin review; never auto-create silently into the live register.
        // 2. Upsert AssetHardwareDetails (Make, Model, Processor, MemoryGB, StorageGB,
        //    Monitor + MonitorSerialNo from first external monitor).
        // 3. Upsert AssetSoftwareDetails (OS, Antivirus joined list).
        // 4. Store software list (add an AssetInstalledSoftware table or JSON blob).
        // 5. Update battery_health custom field via AssetCustomValues if laptop.
        // 6. Write AssetFieldAudits for changed values; AssetEvents 'AgentInventory'.
        return Ok();
    }

    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat([FromBody] MonitoringSnapshot dto)
    {
        // Update a lightweight AssetHealth table (last seen, CPU, RAM, disk, user).
        // "Last seen > X days ago" becomes an exception report: possibly missing device.
        return Ok();
    }
}
```

Suggested extra tables:

```sql
CREATE TABLE AssetInstalledSoftware (
    Id INT IDENTITY PRIMARY KEY,
    AssetId INT NOT NULL REFERENCES Assets(Id) ON DELETE CASCADE,
    Name NVARCHAR(300) NOT NULL,
    Version NVARCHAR(100) NULL,
    Publisher NVARCHAR(200) NULL,
    FirstSeenOn DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
    LastSeenOn  DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
);
CREATE INDEX IX_AIS_Asset ON AssetInstalledSoftware(AssetId);

CREATE TABLE AssetHealth (
    AssetId INT PRIMARY KEY REFERENCES Assets(Id) ON DELETE CASCADE,
    LastSeenOn DATETIME2 NOT NULL,
    LoggedInUser NVARCHAR(150) NULL,
    CpuUsagePercent DECIMAL(5,1) NULL,
    MemoryUsagePercent DECIMAL(5,1) NULL,
    LowestDiskFreePercent DECIMAL(5,1) NULL,
    UptimeHours DECIMAL(8,1) NULL
);
```

## Notes

- **Never** query `Win32_Product` for installed software — it re-triggers MSI
  reconfiguration on every scan. This agent reads the registry Uninstall keys instead.
- Monitor EDID data requires an attached external monitor; laptops' built-in panels
  often report nothing — that's normal.
- Battery health = FullChargedCapacity / DesignedCapacity; some vendors don't expose
  `BatteryStaticData`, in which case Battery is null.
