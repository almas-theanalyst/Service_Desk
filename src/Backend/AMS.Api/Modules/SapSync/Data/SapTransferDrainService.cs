using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.SapSync.Contracts;
using AMS.Api.Modules.SapSync.Domain;
using AMS.Api.Modules.Transfers.Contracts;
using Microsoft.Extensions.Options;

namespace AMS.Api.Modules.SapSync.Data;

/// <summary>
/// Posts completed transfers to SAP.
/// </summary>
/// <remarks>
/// One record at a time, each marked as it goes. Batching the marks would mean a
/// crash half way through leaves records that reached SAP still flagged pending,
/// and the next run posts them again — a double posting in a finance system is
/// considerably worse than a retry that finds nothing to do.
/// </remarks>
internal sealed class SapTransferDrainService(
    SapClient client,
    ISapOutbox outbox,
    ISapAssetWrites assets,
    AmsDbContext db,
    IClock clock,
    IOptions<SapOptions> options,
    ILogger<SapTransferDrainService> logger) : ISapTransferDrain
{
    public const string SyncType = "TransferPush";

    private readonly SapOptions settings = options.Value;

    public async Task<SapDrainResult> RunAsync(CancellationToken cancellationToken)
    {
        DateTime startedOn = clock.UtcNow;

        IReadOnlyList<PendingSapTransfer> pending = await outbox
            .ListPendingAsync(settings.DrainBatchSize, cancellationToken)
            .ConfigureAwait(false);

        int sent = 0;
        int failed = 0;

        foreach (PendingSapTransfer transfer in pending)
        {
            (string? sapAssetNumber, string? plant) = await assets
                .GetSapIdentityAsync(transfer.AssetId, cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(sapAssetNumber))
            {
                // Nothing to post against. Marked failed rather than retried
                // forever: the fix is for somebody to reconcile the asset with
                // SAP, and a queue that hides that never gets reconciled.
                await outbox.MarkFailedAsync(transfer.TransferId, cancellationToken).ConfigureAwait(false);
                await WriteLogAsync(
                    SyncOutcome.Failed,
                    $"Transfer {transfer.TransferId} has no SAP asset number.",
                    transfer.TransferId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    0,
                    1,
                    startedOn,
                    cancellationToken).ConfigureAwait(false);

                failed++;

                continue;
            }

            try
            {
                await client.PostTransferAsync(
                    new SapTransferPosting(
                        sapAssetNumber,
                        transfer.TransferType,
                        transfer.FromCostCenter,
                        transfer.ToCostCenter,
                        plant,
                        plant,
                        transfer.CompletedOnUtc,
                        $"AMS-TR-{transfer.TransferId}"),
                    cancellationToken).ConfigureAwait(false);

                await outbox.MarkSentAsync(transfer.TransferId, cancellationToken).ConfigureAwait(false);

                sent++;
            }
            catch (SapException exception)
            {
                logger.LogError(
                    exception,
                    "Posting transfer {TransferId} to SAP failed.",
                    transfer.TransferId);

                await outbox.MarkFailedAsync(transfer.TransferId, cancellationToken).ConfigureAwait(false);
                await WriteLogAsync(
                    SyncOutcome.Failed,
                    exception.Message,
                    transfer.TransferId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    0,
                    1,
                    startedOn,
                    cancellationToken).ConfigureAwait(false);

                failed++;
            }
        }

        if (sent > 0)
        {
            await WriteLogAsync(
                failed == 0 ? SyncOutcome.Success : SyncOutcome.Partial,
                $"Posted {sent} transfers to SAP; {failed} failed.",
                sourceReference: null,
                sent,
                failed,
                startedOn,
                cancellationToken).ConfigureAwait(false);
        }

        return new SapDrainResult(sent, failed);
    }

    private async Task WriteLogAsync(
        SyncOutcome outcome,
        string message,
        string? sourceReference,
        int processed,
        int failed,
        DateTime startedOn,
        CancellationToken cancellationToken)
    {
        db.Add(new SapSyncLog
        {
            Direction = SyncDirection.Outbound,
            SyncType = SyncType,
            Outcome = outcome,
            Message = message.Length > 2000 ? message[..2000] : message,
            SourceReference = sourceReference,
            RecordsProcessed = processed,
            RecordsFailed = failed,
            StartedOnUtc = startedOn,
            CompletedOnUtc = clock.UtcNow,
            AttemptCount = 1,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
