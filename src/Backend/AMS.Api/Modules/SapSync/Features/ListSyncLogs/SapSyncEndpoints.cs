using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.SapSync.Domain;
using AMS.Api.Modules.Transfers.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.SapSync.Features.ListSyncLogs;

/// <summary>One line of the sync log.</summary>
public sealed record SyncLogRow(
    long Id,
    string Direction,
    string SyncType,
    string Outcome,
    string Message,
    int RecordsProcessed,
    int RecordsFailed,
    DateTime StartedOnUtc,
    int AttemptCount);

/// <summary>How much is waiting to go to SAP, and how much has failed.</summary>
public sealed record SyncSummary(int PendingCount, int FailedCount, DateTime? LastSuccessfulOnUtc);

/// <summary>The sync log, its summary, and re-queueing a failure.</summary>
internal static class SapSyncEndpoints
{
    public static RouteGroupBuilder MapSapSync(this RouteGroupBuilder group)
    {
        group.MapGet("/logs", ListAsync)
             .RequireCapability(Capabilities.SapManage)
             .WithName("ListSapSyncLogs")
             .WithSummary("Recent synchronisation attempts, newest first.");

        group.MapGet("/summary", SummaryAsync)
             .RequireCapability(Capabilities.SapManage)
             .WithName("GetSapSyncSummary")
             .WithSummary("Outstanding and failed counts for the dashboard.");

        group.MapPost("/logs/{logId:long}/retry", RetryAsync)
             .RequireCapability(Capabilities.SapManage)
             .WithName("RetrySapSync")
             .WithSummary("Put a failed transfer back in the outbound queue.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<SyncLogRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken,
        [FromQuery] bool failedOnly = false,
        [FromQuery] int take = 100)
    {
        IQueryable<SapSyncLog> query = db.Set<SapSyncLog>().AsNoTracking();

        if (failedOnly)
        {
            query = query.Where(log => log.Outcome != SyncOutcome.Success);
        }

        List<SyncLogRow> rows = await query
            .OrderByDescending(log => log.StartedOnUtc)
            .Take(Math.Clamp(take, 1, 500))
            .Select(log => new SyncLogRow(
                log.Id,
                log.Direction.ToString(),
                log.SyncType,
                log.Outcome.ToString(),
                log.Message,
                log.RecordsProcessed,
                log.RecordsFailed,
                log.StartedOnUtc,
                log.AttemptCount))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<SyncLogRow>>(rows);
    }

    private static async Task<Ok<SyncSummary>> SummaryAsync(
        AmsDbContext db,
        ISapOutbox queue,
        CancellationToken cancellationToken)
    {
        // Through the Transfers port: SapSyncStatus is a column on the transfer
        // row and belongs to that module, however much this screen is about it.
        SapQueueDepth depth = await queue.GetDepthAsync(cancellationToken).ConfigureAwait(false);

        DateTime? lastSuccess = await db.Set<SapSyncLog>()
            .Where(log => log.Outcome == SyncOutcome.Success)
            .OrderByDescending(log => log.StartedOnUtc)
            .Select(log => (DateTime?)log.StartedOnUtc)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(new SyncSummary(depth.PendingCount, depth.FailedCount, lastSuccess));
    }

    /// <summary>
    /// Puts a failed transfer back in the queue.
    /// </summary>
    /// <remarks>
    /// Re-queues rather than posting inline. The retry has to go through the
    /// same drain as everything else, or a retried row bypasses the batching and
    /// circuit breaker that exist precisely because SAP is the thing that falls
    /// over.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> RetryAsync(
        long logId,
        AmsDbContext db,
        ISapOutbox queue,
        IClock clock,
        CancellationToken cancellationToken)
    {
        SapSyncLog? log = await db.Set<SapSyncLog>()
            .FirstOrDefaultAsync(candidate => candidate.Id == logId, cancellationToken)
            .ConfigureAwait(false);

        if (log is null)
        {
            return TypedResults.Problem("Sync log entry not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (log.Outcome == SyncOutcome.Success)
        {
            return TypedResults.Problem(
                "That attempt succeeded. There is nothing to retry.",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (!int.TryParse(log.SourceReference, out int transferId))
        {
            return TypedResults.Problem(
                "That failure is not tied to a single record, so it cannot be retried on its own.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        bool requeued = await queue.RequeueAsync(transferId, cancellationToken).ConfigureAwait(false);

        if (!requeued)
        {
            return TypedResults.Problem(
                "The transfer this failure refers to no longer exists.",
                statusCode: StatusCodes.Status404NotFound);
        }

        log.AttemptCount++;
        log.CompletedOnUtc = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
