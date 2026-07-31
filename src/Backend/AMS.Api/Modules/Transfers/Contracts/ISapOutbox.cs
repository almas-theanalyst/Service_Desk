namespace AMS.Api.Modules.Transfers.Contracts;

/// <summary>How much transfer work is waiting on SAP.</summary>
public sealed record SapQueueDepth(int PendingCount, int FailedCount);

/// <summary>One completed transfer waiting to be posted.</summary>
public sealed record PendingSapTransfer(
    int TransferId,
    int AssetId,
    string TransferType,
    string? FromCostCenter,
    string? ToCostCenter,
    DateTime CompletedOnUtc);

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

    /// <summary>
    /// The oldest pending transfers, up to a batch size.
    /// </summary>
    /// <remarks>
    /// Oldest first, and bounded. A drain that reads the whole queue holds a
    /// connection open for as long as SAP is slow, and after an outage the queue
    /// is exactly when it is longest.
    /// </remarks>
    Task<IReadOnlyList<PendingSapTransfer>> ListPendingAsync(int take, CancellationToken cancellationToken);

    /// <summary>Records that one transfer reached SAP.</summary>
    Task MarkSentAsync(int transferId, CancellationToken cancellationToken);

    /// <summary>
    /// Records that one transfer did not reach SAP.
    /// </summary>
    /// <remarks>
    /// Failed rather than left pending, so a record that fails every run stops
    /// being retried forever and starts being visible on the dashboard. Putting
    /// it back is a person's decision.
    /// </remarks>
    Task MarkFailedAsync(int transferId, CancellationToken cancellationToken);
}
