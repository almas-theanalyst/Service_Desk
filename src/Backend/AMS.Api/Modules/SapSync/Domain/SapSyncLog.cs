namespace AMS.Api.Modules.SapSync.Domain;

/// <summary>Which way the data was moving.</summary>
public enum SyncDirection
{
    /// <summary>SAP to AMS — the asset master pull.</summary>
    Inbound = 0,

    /// <summary>AMS to SAP — assignments, transfers, verification results.</summary>
    Outbound = 1,
}

/// <summary>How an attempt ended.</summary>
public enum SyncOutcome
{
    Success = 0,
    Failed = 1,
    Partial = 2,
}

/// <summary>
/// One synchronisation attempt.
/// </summary>
/// <remarks>
/// Every attempt is logged, successful or not. The failures are the point: an
/// integration that only records what worked cannot answer "why is that asset
/// still not in SAP", which is the only question anybody asks about it.
/// </remarks>
public sealed class SapSyncLog
{
    public long Id { get; set; }

    public SyncDirection Direction { get; set; }

    /// <summary>What was being synchronised — "Asset master pull", "Transfer sync".</summary>
    public string SyncType { get; set; } = string.Empty;

    public SyncOutcome Outcome { get; set; }

    /// <summary>Human-readable result. For a failure this is what somebody will act on.</summary>
    public string Message { get; set; } = string.Empty;

    public int RecordsProcessed { get; set; }

    public int RecordsFailed { get; set; }

    /// <summary>The entity this attempt concerned, when it was about one — a transfer id, an asset id.</summary>
    public string? SourceReference { get; set; }

    public DateTime StartedOnUtc { get; set; }

    public DateTime? CompletedOnUtc { get; set; }

    /// <summary>Attempts so far. A retry updates this row rather than adding another.</summary>
    public int AttemptCount { get; set; }
}
