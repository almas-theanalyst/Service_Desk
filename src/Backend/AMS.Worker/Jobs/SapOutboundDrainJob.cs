using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Transfers.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Worker.Jobs;

/// <summary>
/// Pushes completed transfers to SAP.
/// </summary>
/// <remarks>
/// The reason this is a job and not part of the completion endpoint: a transfer
/// that has already happened physically must not fail because SAP is
/// unreachable, and an operator must never wait on a remote system to confirm
/// something that is already true in the world. The endpoint marks the row
/// Pending; this drains it.
/// <para>
/// Failures are marked, not retried in a tight loop. A row that fails for a
/// real reason — a cost centre SAP does not know — will fail identically on
/// every attempt, and hammering it buries the one row that needs a human in a
/// log full of identical errors.
/// </para>
/// </remarks>
internal sealed class SapOutboundDrainJob(
    AmsDbContext db,
    IClock clock,
    ILogger<SapOutboundDrainJob> logger) : IRecurringJob
{
    /// <summary>Rows per run. Bounded so one bad batch cannot hold the job open indefinitely.</summary>
    private const int BatchSize = 100;

    /// <summary>Stable Hangfire identifier. Changing it orphans the existing registration.</summary>
    public const string Id = "sap:outbound-drain";

    /// <summary>Every five minutes. Frequent enough to feel immediate, rare enough not to hammer SAP.</summary>
    public const string Cron = "*/5 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        List<AssetTransferRequest> pending = await db.Set<AssetTransferRequest>()
            .Where(request => request.SapSyncStatus == SapSyncStatus.Pending)
            .OrderBy(request => request.CompletedOnUtc)
            .Take(BatchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (pending.Count == 0)
        {
            return;
        }

        foreach (AssetTransferRequest request in pending)
        {
            // The SAP client lands here (ARCHITECTURE §8). Until it does, rows
            // stay Pending rather than being marked Sent — claiming a push that
            // did not happen would make the failure invisible, and the whole
            // point of the status column is that an unsynced transfer is
            // visible on the SAP dashboard.
            logger.LogInformation(
                "Transfer {TransferId} is queued for SAP (completed {CompletedOn})",
                request.Id,
                request.CompletedOnUtc);
        }

        logger.LogInformation(
            "{Count} transfers awaiting SAP push at {CheckedOn}",
            pending.Count,
            clock.UtcNow);
    }
}
