using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Movements.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Movements.Features.CreateMovement;

/// <summary>A shipment to despatch.</summary>
public sealed record CreateMovementRequest(
    int AssetId,
    int ToLocationId,
    MovementType MovementType,
    string? CourierName,
    string? TrackingNumber,
    string? ChallanNumber,
    string? Remarks);

/// <summary>The shipment just created.</summary>
public sealed record CreatedMovement(int Id, int AssetId, int FromLocationId, int ToLocationId);

/// <summary>
/// Despatching an asset to another branch.
/// </summary>
/// <remarks>
/// Sets the asset to In Transit and records that it was shipped, but does
/// <em>not</em> change its branch — that happens on receipt. An asset that has
/// left but not arrived is at neither end, and marking it as arrived on
/// despatch makes it findable somewhere it is not.
/// </remarks>
internal static class CreateMovementEndpoint
{
    public static RouteGroupBuilder MapCreateMovement(this RouteGroupBuilder group)
    {
        group.MapPost("/", HandleAsync)
             .RequireCapability(Capabilities.MovementCreate)
             .WithName("CreateMovement")
             .WithSummary("Despatch an asset to another branch.");

        return group;
    }

    private static async Task<Results<Created<CreatedMovement>, ProblemHttpResult>> HandleAsync(
        [FromBody] CreateMovementRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IAssetStateWrites assetWrites,
        ILocationLookup locations,
        IClock clock,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([request.AssetId], cancellationToken)
            .ConfigureAwait(false);

        if (!descriptors.TryGetValue(request.AssetId, out AssetDescriptor? asset))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (asset.CurrentLocationId is not { } fromLocationId)
        {
            return TypedResults.Problem(
                "That asset is not at a branch, so there is nowhere to ship it from.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        // The sending branch is the one that has to authorise the despatch. A
        // destination administrator pulling assets to themselves is not a
        // transfer, it is a helpful-sounding theft.
        if (!caller.CanReachBranch(fromLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (fromLocationId == request.ToLocationId)
        {
            return TypedResults.Problem(
                "An asset cannot be shipped to the branch it is already at.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        IReadOnlyDictionary<int, string> branchNames = await locations
            .GetNamesAsync([fromLocationId, request.ToLocationId], cancellationToken)
            .ConfigureAwait(false);

        if (!branchNames.ContainsKey(request.ToLocationId))
        {
            return TypedResults.Problem("Destination branch not found.", statusCode: StatusCodes.Status404NotFound);
        }

        bool alreadyMoving = await db.Set<AssetMovement>()
            .AnyAsync(
                movement => movement.AssetId == request.AssetId && movement.Status == MovementStatus.InTransit,
                cancellationToken)
            .ConfigureAwait(false);

        if (alreadyMoving)
        {
            return TypedResults.Problem(
                "That asset is already in transit. Receive it before shipping it again.",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (asset.CurrentEmployeeId is not null)
        {
            return TypedResults.Problem(
                "That asset is allocated. Take the return before shipping it.",
                statusCode: StatusCodes.Status409Conflict);
        }

        AssetMovement movement = new()
        {
            AssetId = request.AssetId,
            MovementType = request.MovementType,
            FromLocationId = fromLocationId,
            ToLocationId = request.ToLocationId,
            Status = MovementStatus.InTransit,
            CourierName = request.CourierName,
            TrackingNumber = request.TrackingNumber,
            ChallanNumber = request.ChallanNumber,
            Remarks = request.Remarks,
            ShippedOnUtc = clock.UtcNow,
        };

        await db.ExecuteInTransactionAsync(async token =>
        {
            db.Add(movement);
            await db.SaveChangesAsync(token).ConfigureAwait(false);

            await assetWrites.SetStatusAsync(
                request.AssetId,
                "In Transit",
                new AssetEventEntry(
                    "Shipped",
                    $"Shipped to {branchNames.GetValueOrDefault(request.ToLocationId) ?? "destination"}",
                    LocationId: fromLocationId,
                    MovementId: movement.Id),
                token).ConfigureAwait(false);

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.Created(
            $"/api/movements/{movement.Id}",
            new CreatedMovement(movement.Id, movement.AssetId, fromLocationId, movement.ToLocationId));
    }
}
