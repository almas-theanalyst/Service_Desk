using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Movements.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AMS.Api.Modules.Movements.Features.ListMovements;

/// <summary>One row of the movements register.</summary>
public sealed record MovementListItem(
    int Id,
    string AssetNumber,
    string AssetName,
    string MovementType,
    string FromLocationName,
    string ToLocationName,
    string? Courier,
    string? TrackingNumber,
    string Status,
    DateTime ShippedOnUtc);

/// <summary>Shipments in and out, and confirming arrival.</summary>
internal static class MovementEndpoints
{
    public static RouteGroupBuilder MapMovements(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireCapability(Capabilities.MovementView)
             .WithName("ListMovements")
             .WithSummary("Shipments involving the caller's branches.");

        group.MapPost("/{movementId:int}/receive", ReceiveAsync)
             .RequireCapability(Capabilities.MovementReceive)
             .WithName("ReceiveMovement")
             .WithSummary("Confirm a shipment has arrived.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<MovementListItem>>> ListAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        ILocationLookup locations,
        CancellationToken cancellationToken)
    {
        // Both ends, not just the destination: the sending branch needs to see
        // what it has shipped, and InCallerBranches alone would only show one side.
        List<AssetMovement> movements = await db.Set<AssetMovement>()
            .AsNoTracking()
            .Where(movement => caller.HasAllBranches
                            || caller.BranchIds.Contains(movement.FromLocationId)
                            || caller.BranchIds.Contains(movement.ToLocationId))
            .OrderByDescending(movement => movement.ShippedOnUtc)
            .Take(500)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([.. movements.Select(movement => movement.AssetId)], cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> names = await locations
            .GetNamesAsync(
                [.. movements.SelectMany(movement => new[] { movement.FromLocationId, movement.ToLocationId })],
                cancellationToken)
            .ConfigureAwait(false);

        MovementListItem[] rows =
        [
            .. movements.Select(movement => new MovementListItem(
                movement.Id,
                descriptors.GetValueOrDefault(movement.AssetId)?.AssetNumber ?? "—",
                descriptors.GetValueOrDefault(movement.AssetId)?.AssetName ?? "—",
                movement.MovementType.ToString(),
                names.GetValueOrDefault(movement.FromLocationId) ?? "—",
                names.GetValueOrDefault(movement.ToLocationId) ?? "—",
                movement.CourierName,
                movement.TrackingNumber,
                movement.Status.ToString(),
                movement.ShippedOnUtc))
        ];

        return TypedResults.Ok<IReadOnlyCollection<MovementListItem>>(rows);
    }

    /// <summary>
    /// Confirms arrival: the shipment closes and only now does the asset's
    /// branch change, with the event recorded in the same transaction.
    /// </summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> ReceiveAsync(
        int movementId,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        ILocationLookup locations,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetMovement? movement = await db.Set<AssetMovement>()
            .FirstOrDefaultAsync(candidate => candidate.Id == movementId, cancellationToken)
            .ConfigureAwait(false);

        if (movement is null || !caller.CanReachBranch(movement.ToLocationId))
        {
            return TypedResults.Problem("Shipment not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (movement.Status != MovementStatus.InTransit)
        {
            return TypedResults.Problem(
                $"This shipment is already {movement.Status.ToString().ToLowerInvariant()}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        IReadOnlyDictionary<int, string> names = await locations
            .GetNamesAsync([movement.ToLocationId], cancellationToken)
            .ConfigureAwait(false);

        await using IDbContextTransaction transaction = await db.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        movement.Status = MovementStatus.Received;
        movement.ReceivedOnUtc = clock.UtcNow;
        movement.ReceivedByUserId = caller.UserId;

        await assetWrites.SetLocationAsync(
            movement.AssetId,
            movement.ToLocationId,
            new AssetEventEntry(
                "Received",
                $"Received at {names.GetValueOrDefault(movement.ToLocationId) ?? "destination"}",
                LocationId: movement.ToLocationId,
                MovementId: movement.Id),
            cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
