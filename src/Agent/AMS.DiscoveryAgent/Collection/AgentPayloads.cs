namespace AMS.DiscoveryAgent.Collection;

/// <summary>One installed application, as the registry lists it.</summary>
/// <remarks>
/// Read from the Uninstall keys, never from <c>Win32_Product</c>. Querying that
/// WMI class triggers an MSI consistency check on every installed package,
/// which can take minutes and has been known to repair — that is, silently
/// reinstall — software on the machine being inventoried. An inventory agent
/// that changes the thing it is inventorying is worse than no agent.
/// </remarks>
public sealed record InstalledSoftwareEntry(string Name, string? Version, string? Publisher);

/// <summary>
/// A full snapshot of one machine.
/// </summary>
/// <remarks>
/// Mirrors <c>AgentInventoryRequest</c> on the server. Declared separately
/// rather than shared: the agent is deployed to hundreds of machines and
/// upgraded on its own schedule, so it has to keep working against a server one
/// version ahead. A shared type would make every server-side field addition a
/// forced agent rollout.
/// </remarks>
public sealed record InventorySnapshot(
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
    IReadOnlyCollection<InstalledSoftwareEntry>? InstalledSoftware);

/// <summary>A live reading. Small, frequent, and never queued.</summary>
public sealed record HeartbeatReading(
    string Hostname,
    string? BiosSerialNumber,
    decimal CpuPercent,
    decimal MemoryPercent,
    decimal SystemDrivePercent,
    int UptimeHours,
    string? LoggedInUser);

/// <summary>Gathers a full inventory snapshot from the machine.</summary>
public interface IInventoryCollector
{
    /// <summary>Reads everything. Slow enough to run daily, not per minute.</summary>
    Task<InventorySnapshot> CollectAsync(CancellationToken cancellationToken);
}

/// <summary>Gathers a live health reading.</summary>
public interface IHeartbeatCollector
{
    /// <summary>Reads current load. Must be cheap — this runs every few minutes.</summary>
    Task<HeartbeatReading> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Battery health, expressed the way the register stores it.
/// </summary>
/// <remarks>
/// Separated from the WMI call so the arithmetic can be tested without a
/// battery. The number drives a replacement decision on a fleet of laptops, and
/// a fleet-wide off-by-one in it is an expensive procurement conversation.
/// </remarks>
public static class BatteryHealth
{
    /// <summary>
    /// Full-charge capacity as a percentage of design capacity, or null when
    /// the machine has no battery or reports nonsense.
    /// </summary>
    public static decimal? Percent(int? fullChargeCapacity, int? designCapacity)
    {
        if (fullChargeCapacity is not > 0 || designCapacity is not > 0)
        {
            // A desktop has no battery, and a machine that reports a design
            // capacity of zero is reporting a driver fault. Null says "not
            // known"; zero would say "this battery is dead", which is a
            // replacement somebody would act on.
            return null;
        }

        decimal percent = 100m * fullChargeCapacity.Value / designCapacity.Value;

        // A new battery routinely reports slightly above its design capacity.
        // Capping keeps "health" a number people can read as a percentage
        // rather than one they have to explain.
        return Math.Round(Math.Min(percent, 100m), 1, MidpointRounding.AwayFromZero);
    }
}
