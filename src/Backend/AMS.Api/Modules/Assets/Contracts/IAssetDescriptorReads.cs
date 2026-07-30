namespace AMS.Api.Modules.Assets.Contracts;

/// <summary>
/// The handful of asset fields every other module needs in order to render a
/// row: the number, the name, and where it currently is.
/// </summary>
public sealed record AssetDescriptor(
    int Id,
    string AssetNumber,
    string AssetName,
    string StatusName,
    int? CurrentLocationId,
    int? CurrentEmployeeId,
    string? QrCodeValue);

/// <summary>
/// Resolves asset descriptors in bulk.
/// </summary>
/// <remarks>
/// Every list screen outside the Assets module — allocations, movements,
/// transfers, verification, acknowledgements — holds asset ids and has to show
/// "AST-1001 · Dell Latitude 5440". This is how they ask. Batched by design: the
/// alternative is one query per row, which is invisible on a demo dataset and
/// crippling on a real one.
/// </remarks>
public interface IAssetDescriptorReads
{
    Task<IReadOnlyDictionary<int, AssetDescriptor>> DescribeAsync(
        IReadOnlyCollection<int> assetIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Ids of the assets in a set of branches, ordered by asset number.
    /// </summary>
    /// <remarks>
    /// Exists for the modules that need "everything in scope" rather than a set
    /// of known ids — physical verification has to enumerate what *should* be
    /// checked, which is the whole register, not the rows it already has.
    /// <para>
    /// Takes the branch reach as plain values rather than the caller's context,
    /// so the port stays usable from a background job where there is no caller.
    /// </para>
    /// </remarks>
    Task<IReadOnlyList<int>> ListIdsInBranchesAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        int take,
        CancellationToken cancellationToken);
}
