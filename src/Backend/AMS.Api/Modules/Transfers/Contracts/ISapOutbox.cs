namespace AMS.Api.Modules.Transfers.Contracts;

/// <summary>How much transfer work is waiting on SAP.</summary>
public sealed record SapQueueDepth(int PendingCount, int FailedCount);

/// <summary>
/// The transfer module's SAP outbox, as the SAP module sees it.
/// </summary>
/// <remarks>
/// Transfers owns <c>SapSyncStatus</c> — it is a column on the transfer, set
/// when a transfer completes. The SAP module reports on that queue and can put a
/// failed record back into it, but it does not own the transfer row and cannot
/// reach into it directly.
/// <para>
/// Keeping this an interface is what stops the SAP module from growing opinions
/// about transfers. Everything it can do to one is on this type.
/// </para>
/// </remarks>
public interface ISapOutbox
{
    /// <summary>Counts for the sync dashboard.</summary>
    Task<SapQueueDepth> GetDepthAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns a transfer to the pending queue. False when no such transfer
    /// exists — the caller turns that into a 404 rather than failing silently.
    /// </summary>
    Task<bool> RequeueAsync(int transferId, CancellationToken cancellationToken);
}
