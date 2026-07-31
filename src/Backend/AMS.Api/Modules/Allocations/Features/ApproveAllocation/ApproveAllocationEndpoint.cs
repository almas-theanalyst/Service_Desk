using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Allocations.Domain;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Identity.Contracts;
using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AMS.Api.Modules.Allocations.Features.ApproveAllocation;

/// <summary>Who the asset should go to, and until when if the issue is temporary.</summary>
public sealed record RequestAllocationRequest(int AssetId, int EmployeeId, DateOnly? ExpectedReturnDate);

/// <summary>A decision on a pending request. Remarks are required to reject.</summary>
public sealed record AllocationDecisionRequest(string? Remarks);

/// <summary>Requesting an allocation, and approving or rejecting one.</summary>
internal static class ApproveAllocationEndpoint
{
    /// <summary>SQL Server's error number for a unique index violation.</summary>
    private const int UniqueIndexViolation = 2601;

    /// <summary>And the one for a unique constraint violation, which the same conflict can surface as.</summary>
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapApproveAllocation(this RouteGroupBuilder group)
    {
        group.MapPost("/requests", RequestAsync)
             .RequireCapability(Capabilities.AllocationView)
             .WithName("RequestAllocation")
             .WithSummary("Raise an allocation request for approval.");

        group.MapPost("/requests/{approvalId:int}/approve", ApproveAsync)
             .RequireCapability(Capabilities.AllocationApprove)
             .WithName("ApproveAllocation")
             .WithSummary("Approve a request and issue the asset.");

        group.MapPost("/requests/{approvalId:int}/reject", RejectAsync)
             .RequireCapability(Capabilities.AllocationApprove)
             .WithName("RejectAllocation")
             .WithSummary("Reject a pending allocation request.");

        return group;
    }

    private static async Task<Results<Created, ProblemHttpResult>> RequestAsync(
        [FromBody] RequestAllocationRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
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

        if (!caller.CanReachBranch(asset.CurrentLocationId))
        {
            // Same answer as "not found" on purpose: whether an asset exists at
            // a branch the caller cannot see is itself information.
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (asset.CurrentEmployeeId is not null)
        {
            return TypedResults.Problem(
                $"{asset.AssetNumber} is already allocated. It has to come back before it can be issued again.",
                statusCode: StatusCodes.Status409Conflict);
        }

        db.Add(new AssetAllocationApproval
        {
            AssetId = request.AssetId,
            EmployeeId = request.EmployeeId,
            LocationId = asset.CurrentLocationId,
            Status = AllocationApprovalStatus.Pending,
            RequestedByUserId = caller.UserId ?? 0,
            RequestedOnUtc = clock.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Created($"/api/allocations/requests/{request.AssetId}");
    }

    /// <summary>
    /// Approves a request and issues the asset.
    /// </summary>
    /// <remarks>
    /// Four writes in one transaction: the approval is decided, the allocation
    /// row is created, the asset's holder and status change, and the timeline
    /// records it. Any subset of those committing on its own leaves the register
    /// disagreeing with the asset, which is the failure mode this module exists
    /// to prevent.
    /// <para>
    /// The "one open allocation per asset" rule is enforced by a filtered unique
    /// index, so two approvers acting at the same instant do not both succeed.
    /// The loser lands here as a unique violation and is turned into a readable
    /// conflict rather than a 500.
    /// </para>
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> ApproveAsync(
        int approvalId,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        IAssetDescriptorReads assetReads,
        IEmployeeLookup employees,
        INotificationWriter notifications,
        IUserDirectory users,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetAllocationApproval? approval = await db.Set<AssetAllocationApproval>()
            .FirstOrDefaultAsync(candidate => candidate.Id == approvalId, cancellationToken)
            .ConfigureAwait(false);

        if (approval is null)
        {
            return TypedResults.Problem("Request not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (!caller.CanReachBranch(approval.LocationId))
        {
            return TypedResults.Problem("Request not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (approval.Status is not (AllocationApprovalStatus.Pending or AllocationApprovalStatus.BranchApproved))
        {
            return TypedResults.Problem(
                $"This request has already been {approval.Status.ToString().ToLowerInvariant()}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        IReadOnlyDictionary<int, string> names = await employees
            .GetNamesAsync([approval.EmployeeId], cancellationToken)
            .ConfigureAwait(false);

        string employeeName = names.GetValueOrDefault(approval.EmployeeId) ?? "an employee";

        IReadOnlyDictionary<int, AssetDescriptor> approvedAsset = await assetReads
            .DescribeAsync([approval.AssetId], cancellationToken)
            .ConfigureAwait(false);

        string assetLabel = approvedAsset.GetValueOrDefault(approval.AssetId) is { } descriptor
            ? $"{descriptor.AssetNumber} ({descriptor.AssetName})"
            : "An asset";

        try
        {
            await db.ExecuteInTransactionAsync(async token =>
            {
                AssetAllocation allocation = new()
                {
                    AssetId = approval.AssetId,
                    EmployeeId = approval.EmployeeId,
                    LocationId = approval.LocationId,
                    AllocatedOnUtc = clock.UtcNow,
                };

                db.Add(allocation);
                await db.SaveChangesAsync(token).ConfigureAwait(false);

                approval.Status = AllocationApprovalStatus.Approved;
                approval.DecidedByUserId = caller.UserId;
                approval.DecidedOnUtc = clock.UtcNow;
                approval.AllocationId = allocation.Id;

                await assetWrites.SetHolderAsync(
                    approval.AssetId,
                    approval.EmployeeId,
                    new AssetEventEntry(
                        "Allocated",
                        $"Allocated to {employeeName}",
                        EmployeeId: approval.EmployeeId,
                        LocationId: approval.LocationId,
                        AllocationId: allocation.Id),
                    token).ConfigureAwait(false);

                await assetWrites.SetStatusAsync(
                    approval.AssetId,
                    "Allocated",
                    new AssetEventEntry("StatusChanged", "Status set to Allocated", AllocationId: allocation.Id),
                    token).ConfigureAwait(false);

                // Raised inside the same transaction. An approval that committed
                // while its notification failed leaves somebody holding an asset
                // nobody told them about. Employees without a login simply get
                // no notification — that is normal, not an error.
                IReadOnlyDictionary<int, int> recipients = await users
                    .GetUserIdsByEmployeeAsync([approval.EmployeeId], token)
                    .ConfigureAwait(false);

                if (recipients.TryGetValue(approval.EmployeeId, out int recipient))
                {
                    await notifications.WriteAsync(
                        [new NotificationEntry(
                            recipient,
                            $"{assetLabel} has been allocated to you.",
                            $"/assets/{approval.AssetId}")],
                        token).ConfigureAwait(false);
                }

                return true;
            }, cancellationToken).ConfigureAwait(false);

            return TypedResults.NoContent();
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            // The strategy disposed the transaction without committing, so the
            // rollback has already happened. A unique violation is not transient
            // and is never retried — it is turned into a readable conflict here.
            return TypedResults.Problem(
                "This asset was allocated by someone else a moment ago. Reload the queue.",
                statusCode: StatusCodes.Status409Conflict);
        }
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RejectAsync(
        int approvalId,
        [FromBody] AllocationDecisionRequest request,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Remarks))
        {
            // A rejection with no reason becomes a support call, every time.
            return TypedResults.Problem(
                "Say why the request is being rejected.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        AssetAllocationApproval? approval = await db.Set<AssetAllocationApproval>()
            .FirstOrDefaultAsync(candidate => candidate.Id == approvalId, cancellationToken)
            .ConfigureAwait(false);

        if (approval is null || !caller.CanReachBranch(approval.LocationId))
        {
            return TypedResults.Problem("Request not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (approval.Status is not (AllocationApprovalStatus.Pending or AllocationApprovalStatus.BranchApproved))
        {
            return TypedResults.Problem(
                $"This request has already been {approval.Status.ToString().ToLowerInvariant()}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        approval.Status = AllocationApprovalStatus.Rejected;
        approval.DecidedByUserId = caller.UserId;
        approval.DecidedOnUtc = clock.UtcNow;
        approval.DecisionRemarks = request.Remarks;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
