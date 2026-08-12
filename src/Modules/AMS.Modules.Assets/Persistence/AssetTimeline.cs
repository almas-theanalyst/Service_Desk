using AMS.Modules.Assets.Domain;
using AMS.Modules.Assets.PublicApi;

namespace AMS.Modules.Assets.Persistence;

/// <summary>
/// Writes <c>Assets.AssetEvent</c> on behalf of whichever module is making the
/// change. See <see cref="IAssetTimeline"/> for why this exists.
/// </summary>
public sealed class AssetTimeline(AssetsDbContext db) : IAssetTimeline
{
    public Task AppendAsync(AssetTimelineEntry entry, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entry);

        db.AssetEvents.Add(new AssetEvent
        {
            AssetId = entry.AssetId,
            EventType = entry.EventType,
            Description = entry.Description,
            EventOnUtc = entry.EventOnUtc,
            PerformedBy = entry.PerformedBy,
            EmployeeId = entry.EmployeeId,
            EmployeeNameSnapshot = entry.EmployeeNameSnapshot,
            LocationId = entry.LocationId,
            LocationNameSnapshot = entry.LocationNameSnapshot,
            AllocationId = entry.AllocationId,
            MovementId = entry.MovementId,
            ServiceRequestId = entry.ServiceRequestId,
            ContractId = entry.ContractId,
            HandoverId = entry.HandoverId,
            VerificationId = entry.VerificationId,
        });

        // NO SaveChanges. The calling handler's transaction commits this
        // alongside the change it describes (01 rule 4a). Saving here would
        // make the timeline able to survive a rolled-back change, which is the
        // failure the design calls worse than having no timeline at all.
        return Task.CompletedTask;
    }
}
