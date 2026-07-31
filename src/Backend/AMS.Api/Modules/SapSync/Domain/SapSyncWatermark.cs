namespace AMS.Api.Modules.SapSync.Domain;

/// <summary>
/// How far the inbound pull has read, per sync type.
/// </summary>
/// <remarks>
/// A delta pull needs somewhere durable to remember what it has already seen.
/// Deriving it from the newest row in the register instead would break the first
/// time SAP back-dates a change, and re-reading everything each run turns a
/// nightly job into a nightly outage.
/// <para>
/// It is stored one row per sync type rather than as a single timestamp so that
/// adding a second inbound feed later does not mean two feeds fighting over one
/// value.
/// </para>
/// </remarks>
public sealed class SapSyncWatermark
{
    public int Id { get; set; }

    /// <summary>The feed this watermark belongs to, e.g. <c>AssetPull</c>.</summary>
    public string SyncType { get; set; } = string.Empty;

    /// <summary>
    /// The <c>LastChangedOn</c> of the newest record successfully applied.
    /// </summary>
    /// <remarks>
    /// The next pull asks for <c>ge</c> this value, not <c>gt</c>. Re-reading
    /// the boundary record is cheap because the apply is an upsert; missing a
    /// second record that shares the same timestamp is a silent gap that nobody
    /// notices until an audit.
    /// </remarks>
    public DateTime LastChangedOnUtc { get; set; }

    public DateTime UpdatedOnUtc { get; set; }
}
