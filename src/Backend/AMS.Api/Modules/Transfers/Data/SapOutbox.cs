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

    public async Task<IReadOnlyList<PendingSapTransfer>> ListPendingAsync(
        int take,
        CancellationToken cancellationToken)
    {
        List<PendingSapTransfer> pending = await db.Set<AssetTransferRequest>()
            .AsNoTracking()
            .Where(request => request.SapSyncStatus == SapSyncStatus.Pending
                           && request.CompletedOnUtc != null)
            .OrderBy(request => request.CompletedOnUtc)
            .Take(take)
            .Select(request => new PendingSapTransfer(
                request.Id,
                request.AssetId,
                request.TransferType.ToString(),
                request.FromCostCenter,
                request.ToCostCenter,
                request.CompletedOnUtc!.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return pending;
    }

    public Task MarkSentAsync(int transferId, CancellationToken cancellationToken) =>
        SetStatusAsync(transferId, SapSyncStatus.Sent, cancellationToken);

    public Task MarkFailedAsync(int transferId, CancellationToken cancellationToken) =>
        SetStatusAsync(transferId, SapSyncStatus.Failed, cancellationToken);

    private async Task SetStatusAsync(
        int transferId,
        SapSyncStatus status,
        CancellationToken cancellationToken) =>
        await db.Set<AssetTransferRequest>()
            .Where(request => request.Id == transferId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(request => request.SapSyncStatus, status),
                cancellationToken)
            .ConfigureAwait(false);
}
