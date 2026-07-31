using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Transfers.Contracts;
using AMS.Api.Modules.Transfers.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Transfers.Data;

/// <summary>Implements the outbound queue port.</summary>
internal sealed class SapOutbox(AmsDbContext db) : ISapOutbox
{
    public async Task<SapQueueDepth> GetDepthAsync(CancellationToken cancellationToken)
    {
        // One grouped pass rather than two counts. The dashboard polls this, and
        // two round trips for two numbers off the same filtered index is a habit
        // that gets expensive once every screen has a badge.
        var counts = await db.Set<AssetTransferRequest>()
            .AsNoTracking()
            .Where(request => request.SapSyncStatus == SapSyncStatus.Pending
                           || request.SapSyncStatus == SapSyncStatus.Failed)
            .GroupBy(request => request.SapSyncStatus)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new SapQueueDepth(
            counts.FirstOrDefault(row => row.Status == SapSyncStatus.Pending)?.Count ?? 0,
            counts.FirstOrDefault(row => row.Status == SapSyncStatus.Failed)?.Count ?? 0);
    }

    public async Task<bool> RequeueAsync(int transferId, CancellationToken cancellationToken)
    {
        int updated = await db.Set<AssetTransferRequest>()
            .Where(request => request.Id == transferId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(request => request.SapSyncStatus, SapSyncStatus.Pending),
                cancellationToken)
            .ConfigureAwait(false);

        return updated > 0;
    }
}
