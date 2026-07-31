using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Features.ScrapAsset;

/// <summary>Why the asset is being written off. Required — a scrap with no reason is unauditable.</summary>
public sealed record ScrapAssetRequest(string Reason);

/// <summary>
/// Writes an asset off.
/// </summary>
/// <remarks>
/// Refuses while somebody still holds it. Scrapping an allocated asset would
/// leave an employee holding something the register says no longer exists, and
/// the allocation would never close.
/// </remarks>
internal static class ScrapAssetEndpoint
{
    public static RouteGroupBuilder MapScrapAsset(this RouteGroupBuilder group)
    {
        group.MapPost("/{assetId:int}/scrap", HandleAsync)
             .RequireCapability(Capabilities.AssetScrap)
             .WithName("ScrapAsset")
             .WithSummary("Write an asset off.");

        return group;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        int assetId,
        [FromBody] ScrapAssetRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return TypedResults.Problem(
                "Say why the asset is being scrapped.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var asset = await db.Set<Asset>()
            .AsNoTracking()
            .Where(row => row.Id == assetId)
            .Select(row => new
            {
                row.Id,
                row.AssetNumber,
                row.CurrentLocationId,
                row.CurrentEmployeeId,
                IsTerminal = row.AssetStatus!.IsTerminal,
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (asset is null || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (asset.CurrentEmployeeId is not null)
        {
            return TypedResults.Problem(
                "This asset is still allocated. Take the return first, then scrap it.",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (asset.IsTerminal)
        {
            return TypedResults.Problem(
                "This asset has already reached a terminal status.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await db.ExecuteInTransactionAsync(async token =>
        {
            await assetWrites.SetStatusAsync(
                assetId,
                "Scrapped",
                new AssetEventEntry("Scrapped", $"Scrapped: {request.Reason}"),
                token).ConfigureAwait(false);

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
