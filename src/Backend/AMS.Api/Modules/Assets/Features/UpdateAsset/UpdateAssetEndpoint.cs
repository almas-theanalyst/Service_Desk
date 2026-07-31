using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Features.UpdateAsset;

/// <summary>
/// Editable asset fields.
/// </summary>
/// <remarks>
/// Notably absent: holder, status and branch. Those move through allocation,
/// scrap and movement respectively, each of which writes a timeline entry. A
/// general-purpose update that could set them would be a way to move an asset
/// with no record of why.
/// </remarks>
public sealed record UpdateAssetRequest(
    string AssetName,
    string? SerialNumber,
    int AssetCategoryId,
    DateOnly? AcquisitionDate,
    DateOnly? CalibrationStartDate,
    DateOnly? CalibrationEndDate,
    string? Remarks,
    byte[]? RowVersion);

/// <summary>Editing an asset's descriptive fields.</summary>
internal static class UpdateAssetEndpoint
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapUpdateAsset(this RouteGroupBuilder group)
    {
        group.MapPut("/{assetId:int}", HandleAsync)
             .RequireCapability(Capabilities.AssetEdit)
             .WithName("UpdateAsset")
             .WithSummary("Edit an asset's descriptive fields.");

        return group;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        int assetId,
        [FromBody] UpdateAssetRequest request,
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.AssetName))
        {
            return TypedResults.Problem("An asset needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.CalibrationEndDate is { } end && request.CalibrationStartDate is { } start && end < start)
        {
            return TypedResults.Problem(
                "Calibration cannot end before it starts.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        Asset? asset = await db.Set<Asset>()
            .FirstOrDefaultAsync(candidate => candidate.Id == assetId, cancellationToken)
            .ConfigureAwait(false);

        if (asset is null || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (asset.SapAssetNumber is not null)
        {
            // SAP is the system of record for anything it syncs. Letting the UI
            // edit those fields means the next inbound pull silently reverts the
            // change and nobody learns why.
            return TypedResults.Problem(
                "This asset is mastered in SAP. Change it there — the next sync will bring the change across.",
                statusCode: StatusCodes.Status409Conflict);
        }

        bool categoryExists = await db.Set<AssetCategory>()
            .AnyAsync(category => category.Id == request.AssetCategoryId, cancellationToken)
            .ConfigureAwait(false);

        if (!categoryExists)
        {
            return TypedResults.Problem("That category does not exist.", statusCode: StatusCodes.Status404NotFound);
        }

        if (request.RowVersion is { Length: > 0 })
        {
            // The client's copy of the row version. Without it two people editing
            // the same asset both succeed and the second silently wins.
            db.Entry(asset).Property(row => row.RowVersion).OriginalValue = request.RowVersion;
        }

        asset.AssetName = request.AssetName.Trim();
        asset.SerialNumber = request.SerialNumber;
        asset.AssetCategoryId = request.AssetCategoryId;
        asset.AcquisitionDate = request.AcquisitionDate;
        asset.CalibrationStartDate = request.CalibrationStartDate;
        asset.CalibrationEndDate = request.CalibrationEndDate;
        asset.Remarks = request.Remarks;

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Problem(
                "Somebody else changed this asset while you were editing it. Reload and try again.",
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                "That serial number is already recorded against another asset.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }
}
