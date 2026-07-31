using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Features.ListLookups;

/// <summary>A category an asset can be filed under.</summary>
public sealed record AssetCategoryRow(int Id, string CategoryName, int? ParentCategoryId);

/// <summary>A status an asset can be in.</summary>
public sealed record AssetStatusRow(int Id, string StatusName, bool IsTerminal);

/// <summary>
/// The two lists every asset form needs.
/// </summary>
/// <remarks>
/// Both tables were seeded from the start and neither was readable, so a client
/// could not offer a category without hard-coding one — which the web app did,
/// from a list that had drifted from the database it was meant to mirror.
/// <para>
/// Reads only. Categories and statuses are reference data: adding one re-slices
/// every report grouped by it, so that is a deployment rather than something a
/// user does between two assets.
/// </para>
/// </remarks>
internal static class AssetLookupEndpoints
{
    public static RouteGroupBuilder MapAssetLookups(this RouteGroupBuilder group)
    {
        group.MapGet("/categories", ListCategoriesAsync)
             .RequireCapability(Capabilities.AssetView)
             .WithName("ListAssetCategories")
             .WithSummary("Active asset categories.");

        group.MapGet("/statuses", ListStatusesAsync)
             .RequireCapability(Capabilities.AssetView)
             .WithName("ListAssetStatuses")
             .WithSummary("Asset statuses, with which of them are terminal.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<AssetCategoryRow>>> ListCategoriesAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<AssetCategoryRow> rows = await db.Set<AssetCategory>()
            .AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.CategoryName)
            .Select(category => new AssetCategoryRow(
                category.Id,
                category.CategoryName,
                category.ParentCategoryId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<AssetCategoryRow>>(rows);
    }

    private static async Task<Ok<IReadOnlyCollection<AssetStatusRow>>> ListStatusesAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        // Terminal is exposed because a client needs it to decide what to offer:
        // there is no action to take on a scrapped asset, and a form that lets
        // somebody pick one produces a request the server will refuse.
        List<AssetStatusRow> rows = await db.Set<AssetStatus>()
            .AsNoTracking()
            .OrderBy(status => status.StatusName)
            .Select(status => new AssetStatusRow(status.Id, status.StatusName, status.IsTerminal))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<AssetStatusRow>>(rows);
    }
}
