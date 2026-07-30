using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Allocations.Domain;
using AMS.Api.Modules.Assets.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AMS.Api.Modules.Allocations.Features.ReturnAsset;

/// <summary>The two halves of a return: the employee asks, an administrator confirms receipt.</summary>
/// <remarks>
/// Split deliberately. Between the request and the receipt the asset is still
/// the employee's responsibility, and a single "returned" action would let it
/// vanish from their list while it is still on their desk.
/// </remarks>
internal static class ReturnAssetEndpoint
{
    public static RouteGroupBuilder MapReturnAsset(this RouteGroupBuilder group)
    {
        group.MapPost("/{allocationId:int}/return-request", RequestAsync)
             .RequireCapability(Capabilities.AllocationRequestReturn)
             .WithName("RequestAssetReturn")
             .WithSummary("Employee asks to hand an asset back.");

        group.MapPost("/{allocationId:int}/receive-return", ReceiveAsync)
             .RequireCapability(Capabilities.AllocationApprove)
             .WithName("ReceiveAssetReturn")
             .WithSummary("Administrator confirms the asset is physically back.");

        return group;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RequestAsync(
        int allocationId,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetAllocation? allocation = await db.Set<AssetAllocation>()
            .FirstOrDefaultAsync(candidate => candidate.Id == allocationId, cancellationToken)
            .ConfigureAwait(false);

        if (allocation is null)
        {
            return TypedResults.Problem("Allocation not found.", statusCode: StatusCodes.Status404NotFound);
        }

        // An employee may only hand back their own asset. Administrators with
        // approval rights can act for anyone, which is how a return gets
        // recorded after someone has left.
        bool isOwnAllocation = allocation.EmployeeId == caller.EmployeeId;

        if (!isOwnAllocation && !caller.Has(Capabilities.AllocationApprove))
        {
            return TypedResults.Problem("Allocation not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (allocation.ReturnedOnUtc is not null)
        {
            return TypedResults.Problem(
                "This asset has already been returned.",
                statusCode: StatusCodes.Status409Conflict);
        }

        if (allocation.ReturnRequestedOnUtc is not null)
        {
            // Asking twice is the same end state, so it succeeds quietly rather
            // than telling the employee off for tapping the button again.
            return TypedResults.NoContent();
        }

        allocation.ReturnRequestedOnUtc = clock.UtcNow;

        await assetWrites.AppendEventAsync(
            allocation.AssetId,
            new AssetEventEntry(
                "ReturnRequested",
                "Return requested by the holder",
                EmployeeId: allocation.EmployeeId,
                AllocationId: allocation.Id),
            cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Confirms receipt: closes the allocation, clears the asset's holder,
    /// returns it to stock and records the event — all in one transaction.
    /// </summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> ReceiveAsync(
        int allocationId,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetAllocation? allocation = await db.Set<AssetAllocation>()
            .FirstOrDefaultAsync(candidate => candidate.Id == allocationId, cancellationToken)
            .ConfigureAwait(false);

        if (allocation is null || !caller.CanReachBranch(allocation.LocationId))
        {
            return TypedResults.Problem("Allocation not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (allocation.ReturnedOnUtc is not null)
        {
            return TypedResults.Problem(
                "This asset has already been received.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await using IDbContextTransaction transaction = await db.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        allocation.ReturnedOnUtc = clock.UtcNow;
        allocation.ReceivedByUserId = caller.UserId;

        await assetWrites.SetHolderAsync(
            allocation.AssetId,
            null,
            new AssetEventEntry(
                "Returned",
                "Returned and received",
                EmployeeId: allocation.EmployeeId,
                LocationId: allocation.LocationId,
                AllocationId: allocation.Id),
            cancellationToken).ConfigureAwait(false);

        await assetWrites.SetStatusAsync(
            allocation.AssetId,
            "In Stock",
            new AssetEventEntry("StatusChanged", "Status set to In Stock", AllocationId: allocation.Id),
            cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
