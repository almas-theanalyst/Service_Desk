namespace AMS.Api.Modules.Assets.Contracts;

/// <summary>An entry for the asset's lifecycle timeline.</summary>
/// <param name="EventType">Created, Allocated, Returned, Shipped, Received, PhysicallyVerified, AgentInventory…</param>
/// <param name="Description">What a person reading the timeline should see.</param>
/// <param name="EmployeeId">Employee the event concerns, when there is one.</param>
/// <param name="LocationId">Branch the event concerns, when there is one.</param>
/// <param name="AllocationId">Source record, so the timeline entry can link back.</param>
/// <param name="MovementId">Source record.</param>
/// <param name="ServiceRequestId">Source record.</param>
/// <param name="ContractId">Source record.</param>
public sealed record AssetEventEntry(
    string EventType,
    string Description,
    int? EmployeeId = null,
    int? LocationId = null,
    int? AllocationId = null,
    int? MovementId = null,
    int? ServiceRequestId = null,
    int? ContractId = null);

/// <summary>
/// The Assets module's write port: change an asset's holder, branch or status,
/// and append to its timeline.
/// </summary>
/// <remarks>
/// Allocation, return, movement receipt, transfer completion and physical
/// verification all end with the same two writes — the asset row moves, and the
/// timeline records why. Both have to land in one transaction: a timeline that
/// can disagree with the row it describes is worse than no timeline, because it
/// is believed.
/// <para>
/// Published as a port rather than letting each module update
/// <c>Assets.Asset</c> directly, so the "always append an event" rule lives in
/// one implementation instead of in five callers' good intentions. Callers open
/// the transaction; this only enlists in it.
/// </para>
/// </remarks>
public interface IAssetStateWrites
{
    /// <summary>Sets the current holder. Pass null to clear it on return or scrap.</summary>
    Task SetHolderAsync(int assetId, int? employeeId, AssetEventEntry entry, CancellationToken cancellationToken);

    /// <summary>Sets the current branch, on movement receipt or branch transfer.</summary>
    Task SetLocationAsync(int assetId, int locationId, AssetEventEntry entry, CancellationToken cancellationToken);

    /// <summary>Moves the asset to a status by name, e.g. "Allocated", "In Stock", "Scrapped".</summary>
    Task SetStatusAsync(int assetId, string statusName, AssetEventEntry entry, CancellationToken cancellationToken);

    /// <summary>Appends a timeline entry without changing the asset row.</summary>
    Task AppendEventAsync(int assetId, AssetEventEntry entry, CancellationToken cancellationToken);
}
