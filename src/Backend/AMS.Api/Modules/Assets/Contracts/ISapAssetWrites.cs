namespace AMS.Api.Modules.Assets.Contracts;

/// <summary>The fields SAP is the system of record for.</summary>
public sealed record SapAssetUpdate(
    string SapAssetNumber,
    string? SapAssetClass,
    string? SapPlant,
    string? SerialNumber,
    decimal? AcquisitionValue,
    DateTime? CapitalizationDate);

/// <summary>What applying one SAP record did.</summary>
public enum SapApplyOutcome
{
    /// <summary>Matched an asset and updated it.</summary>
    Updated = 0,

    /// <summary>Matched nothing. The record is logged and skipped, never invented.</summary>
    Unmatched = 1,
}

/// <summary>
/// The Assets module's port for the inbound SAP feed.
/// </summary>
/// <remarks>
/// Deliberately as narrow as the agent port and for the same reason. SAP owns
/// the financial columns and nothing else: it has no view on who holds a laptop,
/// what state the business considers it to be in, or which branch it sits in, so
/// there is no way through this interface to change any of those.
/// <para>
/// It never creates an asset either. An asset that exists in SAP but not here is
/// a reconciliation finding a person should look at, not a row this system
/// should conjure from a finance extract.
/// </para>
/// </remarks>
public interface ISapAssetWrites
{
    /// <summary>
    /// Applies one SAP record to the asset carrying that SAP number.
    /// </summary>
    /// <remarks>
    /// Matches on <c>SapAssetNumber</c> first and falls back to the serial
    /// number, because the first pull after go-live is the one that populates
    /// the SAP number in the first place and nothing would ever match without
    /// the fallback.
    /// </remarks>
    Task<SapApplyOutcome> ApplyAsync(SapAssetUpdate update, CancellationToken cancellationToken);

    /// <summary>The SAP number and plant for an asset, for the outbound posting.</summary>
    Task<(string? SapAssetNumber, string? SapPlant)> GetSapIdentityAsync(
        int assetId,
        CancellationToken cancellationToken);
}
