using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Data;

/// <summary>Implements the asset descriptor port.</summary>
internal sealed class AssetDescriptorReads(AmsDbContext db) : IAssetDescriptorReads
{
    public async Task<IReadOnlyDictionary<int, AssetDescriptor>> DescribeAsync(
        IReadOnlyCollection<int> assetIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assetIds);

        if (assetIds.Count == 0)
        {
            return new Dictionary<int, AssetDescriptor>();
        }

        int[] ids = [.. assetIds.Distinct()];

        return await db.Set<Asset>()
            .AsNoTracking()
            .Where(asset => ids.Contains(asset.Id))
            .Select(asset => new AssetDescriptor(
                asset.Id,
                asset.AssetNumber,
                asset.AssetName,
                asset.AssetStatus!.StatusName,
                asset.CurrentLocationId,
                asset.CurrentEmployeeId,
                asset.QrCodeValue))
            .ToDictionaryAsync(descriptor => descriptor.Id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<int>> ListIdsInBranchesAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        int take,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(branchIds);

        IQueryable<Asset> query = db.Set<Asset>().AsNoTracking();

        if (!allBranches)
        {
            int[] ids = [.. branchIds];

            query = query.Where(asset => asset.CurrentLocationId == null
                                      || ids.Contains(asset.CurrentLocationId.Value));
        }

        return await query
            .OrderBy(asset => asset.AssetNumber)
            .Select(asset => asset.Id)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
