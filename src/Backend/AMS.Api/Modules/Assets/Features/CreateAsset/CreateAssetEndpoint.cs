using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Features.CreateAsset;

/// <summary>A new asset, with whatever specification is known at registration.</summary>
public sealed record CreateAssetRequest(
    string AssetNumber,
    string AssetName,
    int AssetCategoryId,
    int? CurrentLocationId,
    string? SerialNumber,
    DateOnly? AcquisitionDate,
    string? Make,
    string? Model,
    string? Processor,
    int? MemoryGb,
    int? StorageGb,
    string? OperatingSystem,
    int? VendorId,
    string? PurchaseOrderNumber,
    decimal? PurchaseCost,
    DateOnly? WarrantyStartDate,
    DateOnly? WarrantyEndDate,
    string? Remarks,
    IReadOnlyDictionary<string, string?>? CustomValues);

/// <summary>What the caller needs to navigate to the asset it just created.</summary>
public sealed record CreatedAsset(int Id, string AssetNumber);

/// <summary>
/// Registers an asset.
/// </summary>
/// <remarks>
/// The registry row, its optional specification tables, any custom values and
/// the <c>Created</c> timeline entry all commit together. An asset that exists
/// with no record of having been created is an asset whose history starts with a
/// gap, and the timeline is the thing people trust when the register and reality
/// disagree.
/// </remarks>
internal static class CreateAssetEndpoint
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapCreateAsset(this RouteGroupBuilder group)
    {
        group.MapPost("/", HandleAsync)
             .RequireCapability(Capabilities.AssetEdit)
             .WithName("CreateAsset")
             .WithSummary("Register a new asset.");

        return group;
    }

    private static async Task<Results<Created<CreatedAsset>, ProblemHttpResult>> HandleAsync(
        [FromBody] CreateAssetRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        IAssetCustomValueWrites customValues,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.AssetNumber) || string.IsNullOrWhiteSpace(request.AssetName))
        {
            return TypedResults.Problem(
                "An asset needs a number and a name.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!caller.CanReachBranch(request.CurrentLocationId))
        {
            // Creating into a branch the caller cannot see would let a scoped
            // administrator put rows somewhere they can never look at again.
            return TypedResults.Problem(
                "That branch is not one you can create assets in.",
                statusCode: StatusCodes.Status404NotFound);
        }

        if (request.WarrantyEndDate is { } end && request.WarrantyStartDate is { } start && end < start)
        {
            return TypedResults.Problem(
                "Warranty cannot end before it starts.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        bool categoryExists = await db.Set<AssetCategory>()
            .AnyAsync(category => category.Id == request.AssetCategoryId, cancellationToken)
            .ConfigureAwait(false);

        if (!categoryExists)
        {
            return TypedResults.Problem("That category does not exist.", statusCode: StatusCodes.Status404NotFound);
        }

        AssetStatus? inStock = await db.Set<AssetStatus>()
            .FirstOrDefaultAsync(status => status.StatusName == "In Stock", cancellationToken)
            .ConfigureAwait(false);

        if (inStock is null)
        {
            return TypedResults.Problem(
                "The 'In Stock' status is not configured.",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        Asset asset = new()
        {
            AssetNumber = request.AssetNumber.Trim(),
            AssetName = request.AssetName.Trim(),
            SerialNumber = request.SerialNumber,
            AssetCategoryId = request.AssetCategoryId,
            // Always In Stock at registration. An asset cannot be born allocated
            // — that has to go through the approval flow, or the allocation
            // register and the asset disagree from the first day.
            AssetStatusId = inStock.Id,
            CurrentLocationId = request.CurrentLocationId,
            AcquisitionDate = request.AcquisitionDate,
            Remarks = request.Remarks,
        };

        try
        {
            await db.ExecuteInTransactionAsync(async token =>
            {
                db.Add(asset);
                await db.SaveChangesAsync(token).ConfigureAwait(false);

                AddSpecification(db, asset.Id, request);

                await assetWrites.AppendEventAsync(
                    asset.Id,
                    new AssetEventEntry(
                        "Created",
                        $"Registered as {asset.AssetNumber}",
                        LocationId: request.CurrentLocationId),
                    token).ConfigureAwait(false);

                if (request.CustomValues is { Count: > 0 })
                {
                    IReadOnlyCollection<CustomValueRejection> rejections = await customValues
                        .UpsertAsync(asset.Id, request.CustomValues, ignoreUnknownFields: false, token)
                        .ConfigureAwait(false);

                    if (rejections.Count > 0)
                    {
                        // Thrown so the transaction unwinds — a half-registered
                        // asset with rejected custom values is worse than none.
                        throw new CustomValueRejectedException(
                            string.Join(" ", rejections.Select(rejection => rejection.Message)));
                    }
                }

                return true;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (CustomValueRejectedException exception)
        {
            return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"Asset number {request.AssetNumber} is already in use.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/assets/{asset.Id}",
            new CreatedAsset(asset.Id, asset.AssetNumber));
    }

    /// <summary>Writes the 1:1 detail rows, but only where the caller supplied something.</summary>
    private static void AddSpecification(AmsDbContext db, int assetId, CreateAssetRequest request)
    {
        if (request.Make is not null || request.Model is not null || request.Processor is not null
            || request.MemoryGb is not null || request.StorageGb is not null)
        {
            db.Add(new AssetHardwareDetail
            {
                AssetId = assetId,
                Make = request.Make,
                Model = request.Model,
                Processor = request.Processor,
                MemoryGb = request.MemoryGb,
                StorageGb = request.StorageGb,
            });
        }

        if (request.OperatingSystem is not null)
        {
            db.Add(new AssetSoftwareDetail
            {
                AssetId = assetId,
                OperatingSystem = request.OperatingSystem,
            });
        }

        if (request.VendorId is not null || request.PurchaseCost is not null
            || request.PurchaseOrderNumber is not null || request.WarrantyEndDate is not null)
        {
            db.Add(new AssetPurchaseDetail
            {
                AssetId = assetId,
                VendorId = request.VendorId,
                PurchaseOrderNumber = request.PurchaseOrderNumber,
                PurchaseCost = request.PurchaseCost,
                WarrantyStartDate = request.WarrantyStartDate,
                WarrantyEndDate = request.WarrantyEndDate,
            });
        }
    }
}

/// <summary>Unwinds registration when a custom value fails validation.</summary>
/// <remarks>
/// An exception rather than a result, because it has to escape a transaction
/// callback. Caught immediately by the endpoint and turned into a 400 — it never
/// reaches a client as a 500.
/// </remarks>
internal sealed class CustomValueRejectedException(string message) : Exception(message);
