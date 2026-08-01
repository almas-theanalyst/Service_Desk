using System.Globalization;

namespace AssetDiscoveryAgent.Models;

/// <summary>One installed application, in the shape the server binds.</summary>
public sealed record InstalledSoftwareWire(string Name, string? Version, string? Publisher);

/// <summary>
/// A full snapshot, flattened onto the API's <c>AgentInventoryRequest</c>.
/// </summary>
/// <remarks>
/// The collectors build a rich, nested <see cref="AssetInventory"/> — disks,
/// memory sticks, monitors, network adapters — because that is the natural shape
/// of what WMI returns and because the server may one day take more of it. The
/// endpoint takes a flat subset.
/// <para>
/// Posting the nested object directly is what the agent used to do, and it did
/// not fail: <c>System.Text.Json</c> matched <c>hostname</c>, found nothing for
/// any other parameter, and bound them all to null. The server answered 200 and
/// recorded a machine that had reported its name and nothing else — no serial to
/// match on, no specification, no software, no battery. This projection is the
/// difference, and the wire-contract tests are what keep it honest.
/// </para>
/// </remarks>
public sealed record AgentInventoryWire(
    string Hostname,
    string? BiosSerialNumber,
    string? Manufacturer,
    string? Model,
    string? ChassisType,
    string? Processor,
    int? MemoryGb,
    int? StorageGb,
    string? OperatingSystem,
    string? OperatingSystemBuild,
    string? Architecture,
    string? Antivirus,
    string? MacAddress,
    string? IpAddress,
    decimal? BatteryHealthPercent,
    IReadOnlyCollection<InstalledSoftwareWire>? InstalledSoftware);

/// <summary>A live reading, flattened onto the API's <c>AgentHeartbeatRequest</c>.</summary>
public sealed record AgentHeartbeatWire(
    string Hostname,
    string? BiosSerialNumber,
    decimal CpuPercent,
    decimal MemoryPercent,
    decimal SystemDrivePercent,
    int UptimeHours,
    string? LoggedInUser);

/// <summary>Projects what the collectors gathered onto what the endpoints accept.</summary>
public static class AgentWire
{
    /// <summary>Flattens a snapshot for <c>POST /api/agent/inventory</c>.</summary>
    public static AgentInventoryWire ToRequest(this AssetInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);

        NetworkAdapterInfo? adapter = inventory.NetworkAdapters
            .FirstOrDefault(nic => !string.IsNullOrWhiteSpace(nic.MacAddress));

        return new AgentInventoryWire(
            Hostname: inventory.Hostname,
            BiosSerialNumber: Blank(inventory.Hardware.BiosSerialNumber),
            Manufacturer: Blank(inventory.Hardware.Manufacturer),
            Model: Blank(inventory.Hardware.Model),
            ChassisType: Blank(inventory.Hardware.SystemType),
            Processor: Blank(inventory.Hardware.ProcessorName),

            // Whole gigabytes: the register displays them and nobody reads a
            // machine as having 15.87 GB. Rounded rather than truncated, or
            // every 16 GB laptop reports 15.
            MemoryGb: Gigabytes(inventory.Hardware.TotalMemoryGB),
            StorageGb: Gigabytes(inventory.Hardware.TotalStorageGB),

            OperatingSystem: Blank(inventory.Os.Caption),
            OperatingSystemBuild: Blank(inventory.Os.BuildNumber),
            Architecture: Blank(inventory.Os.Architecture),

            // One product. A machine with two registered antivirus products has
            // a problem, but this field is not where somebody finds out.
            Antivirus: inventory.AntivirusProducts.FirstOrDefault(),

            MacAddress: Blank(adapter?.MacAddress),
            IpAddress: adapter?.IpAddresses.FirstOrDefault(),

            // Null rather than zero when there is no battery. Zero would read as
            // a dead cell, which is a replacement somebody would act on.
            BatteryHealthPercent: inventory.Battery?.HealthPercent,

            InstalledSoftware: inventory.Software.Count == 0
                ? null
                : [.. inventory.Software.Select(software => new InstalledSoftwareWire(
                    software.Name,
                    Blank(software.Version),
                    Blank(software.Publisher)))]);
    }

    /// <summary>Flattens a reading for <c>POST /api/agent/heartbeat</c>.</summary>
    public static AgentHeartbeatWire ToRequest(this MonitoringSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return new AgentHeartbeatWire(
            Hostname: snapshot.Hostname,
            BiosSerialNumber: Blank(snapshot.BiosSerialNumber),
            CpuPercent: snapshot.CpuUsagePercent,
            MemoryPercent: snapshot.MemoryUsagePercent,

            // The system drive, not the fullest one. The alert threshold is
            // about the drive Windows is running from — a full data disk is a
            // different conversation from a machine that cannot page.
            SystemDrivePercent: SystemDriveUsedPercent(snapshot),

            // The server stores hours as an integer. Truncating rather than
            // rounding keeps a machine just under the 720-hour reboot threshold
            // from being reported as over it.
            UptimeHours: (int)snapshot.UptimeHours,

            LoggedInUser: Blank(snapshot.LoggedInUser));
    }

    private static decimal SystemDriveUsedPercent(MonitoringSnapshot snapshot)
    {
        string? systemRoot = Path.GetPathRoot(Environment.SystemDirectory);

        DriveUsage? system = snapshot.Drives.FirstOrDefault(drive =>
            systemRoot is not null
            && drive.Drive.StartsWith(systemRoot[..1], StringComparison.OrdinalIgnoreCase));

        // Falls back to the first drive rather than reporting zero. Zero used is
        // an empty disk, which would silently clear a low-disk alert.
        return (system ?? snapshot.Drives.FirstOrDefault())?.UsedPercent ?? 0m;
    }

    private static int? Gigabytes(decimal value) =>
        value > 0 ? (int)Math.Round(value, MidpointRounding.AwayFromZero) : null;

    private static string? Blank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The invariant culture, for anything the agent formats itself.</summary>
    public static CultureInfo Culture => CultureInfo.InvariantCulture;
}
