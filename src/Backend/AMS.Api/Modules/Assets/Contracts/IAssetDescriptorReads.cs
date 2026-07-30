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
    int? CurrentEmployeeId);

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
}
