using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Features.ListAssets;

/// <summary>One row of the asset register.</summary>
public sealed record AssetListItem(
    int Id,
    string AssetNumber,
    string AssetName,
    string CategoryName,
    string? LocationName,
    string? HolderName,
    string StatusName,
    string? SerialNumber);

/// <summary>A page of the register plus the total, so the grid can size its scrollbar.</summary>
public sealed record AssetListPage(IReadOnlyCollection<AssetListItem> Items, int TotalCount);

/// <summary>
/// The asset register, narrowed to the caller's branches.
/// </summary>
/// <remarks>
/// Paged at the database rather than in memory: the register is the one screen
/// that grows without bound, and the difference only shows up once it has.
/// Soft-deleted rows are excluded by the global query filter, not by a Where
/// clause here — a filter that has to be remembered is one that will be
/// forgotten.
/// <para>
/// Branch and holder names come from the Organization module's lookup ports
/// rather than a join. Two extra round trips per page, against being unable to
/// change either module without the other.
/// </para>
/// </remarks>
internal static class ListAssetsEndpoint
{
    /// <summary>Cap on page size. A caller asking for everything gets the largest sane page, not a timeout.</summary>
    private const int MaxPageSize = 200;

    public static RouteGroupBuilder MapListAssets(this RouteGroupBuilder group)
    {
        group.MapGet("/", HandleAsync)
             .RequireCapability(Capabilities.AssetView)
             .WithName("ListAssets")
             .WithSummary("Assets within the caller's branches.");

        return group;
    }

    private static async Task<Ok<AssetListPage>> HandleAsync(
        AmsDbContext db,
        IUserContext caller,
        ILocationLookup locations,
        IEmployeeLookup employees,
        CancellationToken cancellationToken,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int skip = 0,
        [FromQuery] int take = 50)
    {
        IQueryable<Asset> query = db.Set<Asset>()
            .AsNoTracking()
            .InCallerBranches(caller, asset => asset.CurrentLocationId);

        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(asset => asset.AssetStatus!.StatusName == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(asset =>
                asset.AssetNumber.Contains(search)
                || asset.AssetName.Contains(search)
                || (asset.SerialNumber != null && asset.SerialNumber.Contains(search)));
        }

        int total = await query.CountAsync(cancellationToken).ConfigureAwait(false);

        var page = await query
            .OrderBy(asset => asset.AssetNumber)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, MaxPageSize))
            .Select(asset => new
            {
                asset.Id,
                asset.AssetNumber,
                asset.AssetName,
                CategoryName = asset.AssetCategory!.CategoryName,
                StatusName = asset.AssetStatus!.StatusName,
                asset.SerialNumber,
                asset.CurrentLocationId,
                asset.CurrentEmployeeId,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> locationNames = await locations
            .GetNamesAsync([.. page.Select(row => row.CurrentLocationId).OfType<int>()], cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> holderNames = await employees
            .GetNamesAsync([.. page.Select(row => row.CurrentEmployeeId).OfType<int>()], cancellationToken)
            .ConfigureAwait(false);

        AssetListItem[] items =
        [
            .. page.Select(row => new AssetListItem(
                row.Id,
                row.AssetNumber,
                row.AssetName,
                row.CategoryName,
                row.CurrentLocationId is { } locationId ? locationNames.GetValueOrDefault(locationId) : null,
                row.CurrentEmployeeId is { } employeeId ? holderNames.GetValueOrDefault(employeeId) : null,
                row.StatusName,
                row.SerialNumber))
        ];

        return TypedResults.Ok(new AssetListPage(items, total));
    }
}
