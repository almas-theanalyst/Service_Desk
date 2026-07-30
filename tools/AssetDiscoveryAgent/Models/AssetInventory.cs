using System.Text.Json.Serialization;

namespace AssetDiscoveryAgent.Models;

/// <summary>
/// Full inventory snapshot sent to the AssetManagement API.
/// </summary>
/// <remarks>
/// Every size, capacity and percentage on these models is <see cref="decimal"/>, not
/// <c>double</c>. Battery health, CPU load, memory pressure and free-disk percentages
/// are all compared against alert thresholds server-side, and binary floating point
/// puts a reading of exactly 20% on either side of a "below 20%" rule depending on how
/// it was accumulated. Sizes in GB follow for consistency — a value that is sometimes
/// decimal and sometimes double is the one that gets converted in the wrong direction.
/// <para>
/// <see cref="JsonObjectCreationHandlingAttribute"/> lets the offline queue round-trip
/// through the get-only collections: payloads written to disk while the server is
/// unreachable are deserialized back into these types on the next connection.
/// </para>
/// </remarks>
[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
public sealed class AssetInventory
{
    /// <summary>Machine name; the fallback match key when the BIOS serial is unusable.</summary>
    public string Hostname { get; set; } = "";

    /// <summary>Active Directory domain or workgroup.</summary>
    public string? Domain { get; set; }

    /// <summary>Interactive user at collection time, <c>DOMAIN\user</c>.</summary>
    public string? LoggedInUser { get; set; }

    /// <summary>When the snapshot was taken, UTC. Set from <see cref="Time.IClock"/>, never the ambient clock.</summary>
    public DateTime CollectedAtUtc { get; set; }

    /// <summary>Agent build, so a fleet-wide rollout can be tracked from the server side.</summary>
    public string AgentVersion { get; set; } = "1.0.0";

    /// <summary>Chassis, CPU, memory and storage totals.</summary>
    public HardwareInfo Hardware { get; set; } = new();

    /// <summary>Operating system identification.</summary>
    public OsInfo Os { get; set; } = new();

    /// <summary>Physical disks.</summary>
    public IList<DiskInfo> Disks { get; } = [];

    /// <summary>Installed memory modules.</summary>
    public IList<MemoryStickInfo> MemorySticks { get; } = [];

    /// <summary>Attached monitors, read from EDID.</summary>
    public IList<MonitorInfo> Monitors { get; } = [];

    /// <summary>IP-enabled network adapters.</summary>
    public IList<NetworkAdapterInfo> NetworkAdapters { get; } = [];

    /// <summary>Installed applications, from the registry uninstall keys.</summary>
    public IList<InstalledSoftware> Software { get; } = [];

    /// <summary>Registered antivirus product names.</summary>
    public IList<string> AntivirusProducts { get; } = [];

    /// <summary>Battery capacity and health; null on desktops and where the vendor hides it.</summary>
    public BatteryInfo? Battery { get; set; }
}

/// <summary>Chassis, CPU, memory and storage totals.</summary>
public sealed class HardwareInfo
{
    /// <summary>Maps to <c>AssetHardwareDetails.Make</c>.</summary>
    public string? Manufacturer { get; set; }

    /// <summary>Maps to <c>AssetHardwareDetails.Model</c>.</summary>
    public string? Model { get; set; }

    /// <summary>Primary match key against <c>Assets.SerialNumber</c>.</summary>
    public string? BiosSerialNumber { get; set; }

    /// <summary>SMBIOS firmware version.</summary>
    public string? BiosVersion { get; set; }

    /// <summary>Laptop / Desktop / Server, derived from the chassis type.</summary>
    public string? SystemType { get; set; }

    /// <summary>Maps to <c>AssetHardwareDetails.Processor</c>.</summary>
    public string? ProcessorName { get; set; }

    /// <summary>Physical cores.</summary>
    public int ProcessorCores { get; set; }

    /// <summary>Logical processors, including SMT threads.</summary>
    public int ProcessorLogicalCores { get; set; }

    /// <summary>Rated maximum clock in MHz.</summary>
    public int ProcessorMaxClockMHz { get; set; }

    /// <summary>Maps to <c>AssetHardwareDetails.MemoryGB</c>; detects a silent RAM swap.</summary>
    public decimal TotalMemoryGB { get; set; }

    /// <summary>Maps to <c>AssetHardwareDetails.StorageGB</c>; detects a silent disk swap.</summary>
    public decimal TotalStorageGB { get; set; }
}

/// <summary>Operating system identification.</summary>
public sealed class OsInfo
{
    /// <summary>Maps to <c>AssetSoftwareDetails.OS</c>, e.g. "Microsoft Windows 11 Pro".</summary>
    public string? Caption { get; set; }

    /// <summary>Version string, e.g. "10.0.26200".</summary>
    public string? Version { get; set; }

    /// <summary>Build number on its own, for patch-level reporting.</summary>
    public string? BuildNumber { get; set; }

    /// <summary>"64-bit" / "32-bit".</summary>
    public string? Architecture { get; set; }

    /// <summary>OS install date, converted to UTC.</summary>
    public DateTime? InstallDate { get; set; }

    /// <summary>Last boot, converted to UTC; feeds the "no reboot in 30+ days" alert.</summary>
    public DateTime? LastBootUpTime { get; set; }
}

/// <summary>One physical disk.</summary>
public sealed class DiskInfo
{
    /// <summary>Drive model as reported by the controller.</summary>
    public string? Model { get; set; }

    /// <summary>Drive serial, where the controller exposes it.</summary>
    public string? SerialNumber { get; set; }

    /// <summary>SSD / HDD / SCM when detectable.</summary>
    public string? MediaType { get; set; }

    /// <summary>Capacity in GB.</summary>
    public decimal SizeGB { get; set; }
}

/// <summary>One installed memory module.</summary>
public sealed class MemoryStickInfo
{
    /// <summary>Module manufacturer.</summary>
    public string? Manufacturer { get; set; }

    /// <summary>Vendor part number.</summary>
    public string? PartNumber { get; set; }

    /// <summary>Module capacity in GB.</summary>
    public decimal CapacityGB { get; set; }

    /// <summary>Rated speed in MHz.</summary>
    public int SpeedMHz { get; set; }
}

/// <summary>One attached monitor, decoded from EDID.</summary>
public sealed class MonitorInfo
{
    /// <summary>Maps to <c>AssetHardwareDetails.Monitor</c>.</summary>
    public string? Manufacturer { get; set; }

    /// <summary>EDID friendly name.</summary>
    public string? ModelName { get; set; }

    /// <summary>Maps to <c>AssetHardwareDetails.MonitorSerialNo</c>.</summary>
    public string? SerialNumber { get; set; }
}

/// <summary>One IP-enabled network adapter.</summary>
[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
public sealed class NetworkAdapterInfo
{
    /// <summary>Adapter description as Windows reports it.</summary>
    public string? Description { get; set; }

    /// <summary>MAC address.</summary>
    public string? MacAddress { get; set; }

    /// <summary>Bound IPv4/IPv6 addresses.</summary>
    public IList<string> IpAddresses { get; } = [];
}

/// <summary>One installed application, from a registry uninstall key.</summary>
public sealed class InstalledSoftware
{
    /// <summary>Display name; half of the licence-compliance match key.</summary>
    public string Name { get; set; } = "";

    /// <summary>Display version; the other half of the match key.</summary>
    public string? Version { get; set; }

    /// <summary>Publisher, used to separate same-named products.</summary>
    public string? Publisher { get; set; }

    /// <summary>Install date exactly as the registry holds it (usually <c>yyyyMMdd</c>), left for the server to parse.</summary>
    public string? InstallDate { get; set; }
}

/// <summary>Battery capacity and derived health.</summary>
public sealed class BatteryInfo
{
    /// <summary>Design capacity in mWh.</summary>
    public int? DesignCapacity { get; set; }

    /// <summary>Current full-charge capacity in mWh.</summary>
    public int? FullChargeCapacity { get; set; }

    /// <summary>FullCharge / Design * 100 — feeds the <c>battery_health</c> custom field.</summary>
    public decimal? HealthPercent { get; set; }

    /// <summary>Cell chemistry, e.g. "Li-Ion".</summary>
    public string? Chemistry { get; set; }
}

/// <summary>Lightweight heartbeat with live metrics, sent every cycle.</summary>
[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
public sealed class MonitoringSnapshot
{
    /// <summary>Machine name; the fallback match key.</summary>
    public string Hostname { get; set; } = "";

    /// <summary>Match key carried over from the last full inventory.</summary>
    public string? BiosSerialNumber { get; set; }

    /// <summary>Interactive user at heartbeat time.</summary>
    public string? LoggedInUser { get; set; }

    /// <summary>When the metrics were sampled, UTC.</summary>
    public DateTime CollectedAtUtc { get; set; }

    /// <summary>Average CPU load across sockets, 0–100.</summary>
    public decimal CpuUsagePercent { get; set; }

    /// <summary>Committed physical memory, 0–100.</summary>
    public decimal MemoryUsagePercent { get; set; }

    /// <summary>Physical memory in use, GB.</summary>
    public decimal MemoryUsedGB { get; set; }

    /// <summary>Total visible physical memory, GB.</summary>
    public decimal MemoryTotalGB { get; set; }

    /// <summary>Per-fixed-drive usage; drives the low-disk alert.</summary>
    public IList<DriveUsage> Drives { get; } = [];

    /// <summary>Hours since last boot; drives the "no reboot in 30+ days" alert.</summary>
    public decimal UptimeHours { get; set; }
}

/// <summary>Free and used space on one fixed drive.</summary>
public sealed class DriveUsage
{
    /// <summary>Drive root, e.g. <c>C:\</c>.</summary>
    public string Drive { get; set; } = "";

    /// <summary>Total capacity in GB.</summary>
    public decimal TotalGB { get; set; }

    /// <summary>Free space in GB.</summary>
    public decimal FreeGB { get; set; }

    /// <summary>Used percentage, 0–100.</summary>
    public decimal UsedPercent { get; set; }
}
