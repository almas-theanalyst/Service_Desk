using AMS.Api.Modules.SapSync.Contracts;
using AMS.Api.Modules.SapSync.Data;
using AMS.Api.Modules.SapSync.Domain;
using Microsoft.Extensions.Options;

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
    ISapTransferDrain drain,
    IOptions<SapOptions> options,
    ILogger<SapOutboundDrainJob> logger) : IRecurringJob
{
    /// <summary>Stable Hangfire identifier. Changing it orphans the existing registration.</summary>
    public const string Id = "sap:outbound-drain";

    /// <summary>Every five minutes. Frequent enough to feel immediate, rare enough not to hammer SAP.</summary>
    public const string Cron = "*/5 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            // Rows stay Pending. Marking them Sent because the integration is
            // switched off would claim a push that never happened, and the whole
            // point of the status column is that an unsynced transfer is visible.
            return;
        }

        SapDrainResult result = await drain.RunAsync(cancellationToken).ConfigureAwait(false);

        if (result.Sent > 0 || result.Failed > 0)
        {
            logger.LogInformation(
                "SAP drain posted {Sent} transfers and failed {Failed}.",
                result.Sent,
                result.Failed);
        }
    }
}
