using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Data;

/// <summary>Implements the Assets module's holding-count port.</summary>
/// <remarks>
/// Two grouped counts rather than a correlated subquery per row: the caller
/// renders a list, and a per-row subquery turns one query into as many as there
/// are branches.
/// </remarks>
internal sealed class AssetHoldingReads(AmsDbContext db) : IAssetHoldingReads
{
    public async Task<IReadOnlyDictionary<int, int>> CountByLocationAsync(CancellationToken cancellationToken) =>
        await db.Set<Asset>()
            .AsNoTracking()
            .Where(asset => asset.CurrentLocationId != null)
            .GroupBy(asset => asset.CurrentLocationId!.Value)
            .Select(group => new { LocationId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.LocationId, row => row.Count, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<int, int>> CountByEmployeeAsync(CancellationToken cancellationToken) =>
        await db.Set<Asset>()
            .AsNoTracking()
            .Where(asset => asset.CurrentEmployeeId != null)
            .GroupBy(asset => asset.CurrentEmployeeId!.Value)
            .Select(group => new { EmployeeId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.EmployeeId, row => row.Count, cancellationToken)
            .ConfigureAwait(false);
}
