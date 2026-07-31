namespace AMS.Api.Modules.Assets.Contracts;

/// <summary>What a discovery agent reports about a machine's specification.</summary>
public sealed record AssetInventorySnapshot(
    string Hostname,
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
    string? IpAddress);

/// <summary>What a reviewer approved turning a discovered machine into.</summary>
public sealed record DiscoveredAssetRegistration(
    string AssetNumber,
    string Hostname,
    string? SerialNumber,
    string? Manufacturer,
    string? Model,
    string? OperatingSystem,
    int AssetCategoryId,
    int? LocationId);

/// <summary>
/// Matches a reporting machine to an asset, and applies what it reported to the
/// specification tables.
/// </summary>
/// <remarks>
/// The Assets module's port for automated inventory. Deliberately narrower than
/// <see cref="IAssetStateWrites"/>: everything reachable here is technical
/// specification. There is no way through this interface to change an asset's
/// holder, status, branch or purchase value, because agent data must never do
/// that — a machine reporting its own hostname is not evidence about who owns it
/// or what it cost.
/// </remarks>
public interface IAssetInventoryWrites
{
    /// <summary>
    /// Finds the asset a reporting machine belongs to: BIOS serial first,
    /// hostname as a fallback.
    /// </summary>
    /// <remarks>
    /// Serial first because it survives a rebuild and a rename; hostname is a
    /// convention people break. Returns null when nothing matches, which is the
    /// signal to queue the machine for review rather than invent a row.
    /// </remarks>
    Task<int?> MatchAsync(string? biosSerialNumber, string hostname, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the reported specification onto the asset's 1:1 detail tables and
    /// records an <c>AgentInventory</c> timeline entry when something changed.
    /// </summary>
    Task ApplyAsync(int assetId, AssetInventorySnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>
    /// Stamps a machine's identity onto an existing asset, so the agent starts
    /// matching it.
    /// </summary>
    /// <remarks>
    /// Only fills what is blank. Overwriting a serial somebody typed with one a
    /// machine reported would let a mislabelled PC quietly rewrite the register.
    /// </remarks>
    Task AdoptIdentityAsync(int assetId, string? serialNumber, string hostname, CancellationToken cancellationToken);

    /// <summary>
    /// Creates an asset from a reviewed discovery, In Stock.
    /// </summary>
    /// <remarks>
    /// Reachable only from an administrator's explicit decision — the intake
    /// path cannot call it. That is the line between "the agent found a machine"
    /// and "the register grew a row nobody entered".
    /// </remarks>
    Task<int> RegisterFromDiscoveryAsync(
        DiscoveredAssetRegistration registration,
        CancellationToken cancellationToken);
}
