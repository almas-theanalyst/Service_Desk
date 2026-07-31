using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Allocations.Domain;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Allocations.Features.ListAllocations;

/// <summary>One row of the allocation register.</summary>
public sealed record AllocationListItem(
    int Id,
    int AssetId,
    string AssetNumber,
    string AssetName,
    string EmployeeName,
    DateTime AllocatedOnUtc,
    DateOnly? ExpectedReturnDate,
    string Status,
    bool IsOverdue);

/// <summary>An allocation request waiting on a decision.</summary>
public sealed record PendingApproval(
    int Id,
    string AssetNumber,
    string AssetName,
    string EmployeeName,
    DateTime RequestedOnUtc);

/// <summary>The allocation register and the approval queue above it.</summary>
internal static class ListAllocationsEndpoint
{
    public static RouteGroupBuilder MapListAllocations(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireCapability(Capabilities.AllocationView)
             .WithName("ListAllocations")
             .WithSummary("Allocations within the caller's branches.");

        group.MapGet("/pending", ListPendingAsync)
             .RequireCapability(Capabilities.AllocationApprove)
             .WithName("ListPendingAllocations")
             .WithSummary("Allocation requests awaiting a decision.");

        group.MapGet("/overdue", ListOverdueAsync)
             .RequireCapability(Capabilities.AllocationView)
             .WithName("ListOverdueAllocations")
             .WithSummary("Active allocations past their expected return date.");

        group.MapGet("/mine", ListMineAsync)
             .RequireCapability(Capabilities.AllocationView)
             .WithName("ListMyAllocations")
             .WithSummary("Assets currently held by the signed-in employee.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<AllocationListItem>>> ListAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken)
    {
        List<AssetAllocation> allocations = await db.Set<AssetAllocation>()
            .AsNoTracking()
            .InCallerBranches(caller, allocation => allocation.LocationId)
            .OrderByDescending(allocation => allocation.AllocatedOnUtc)
            .Take(500)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(await ProjectAsync(allocations, assets, employees, clock, cancellationToken)
            .ConfigureAwait(false));
    }

    /// <summary>
    /// Allocations that should already have come back.
    /// </summary>
    /// <remarks>
    /// Filtered in SQL on the stored date rather than on the computed
    /// IsOverdue flag: the flag is a C# property and cannot be translated, so
    /// filtering on it would silently pull the whole register into memory first.
    /// </remarks>
    private static async Task<Ok<IReadOnlyCollection<AllocationListItem>>> ListOverdueAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken)
    {
        DateOnly today = clock.Today;

        List<AssetAllocation> allocations = await db.Set<AssetAllocation>()
            .AsNoTracking()
            .InCallerBranches(caller, allocation => allocation.LocationId)
            .Where(allocation => allocation.ReturnedOnUtc == null
                              && allocation.ExpectedReturnDate != null
                              && allocation.ExpectedReturnDate < today)
            .OrderBy(allocation => allocation.ExpectedReturnDate)
            .Take(500)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(await ProjectAsync(allocations, assets, employees, clock, cancellationToken)
            .ConfigureAwait(false));
    }

    private static async Task<Ok<IReadOnlyCollection<AllocationListItem>>> ListMineAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken)
    {
        // Filtered on the signed-in employee from the token, never from a query
        // parameter — "my assets" that accepts an id is "anyone's assets".
        List<AssetAllocation> allocations = await db.Set<AssetAllocation>()
            .AsNoTracking()
            .Where(allocation => allocation.EmployeeId == caller.EmployeeId && allocation.ReturnedOnUtc == null)
            .OrderByDescending(allocation => allocation.AllocatedOnUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(await ProjectAsync(allocations, assets, employees, clock, cancellationToken)
            .ConfigureAwait(false));
    }

    private static async Task<Ok<IReadOnlyCollection<PendingApproval>>> ListPendingAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IEmployeeLookup employees,
        CancellationToken cancellationToken)
    {
        List<AssetAllocationApproval> pending = await db.Set<AssetAllocationApproval>()
            .AsNoTracking()
            .Where(approval => approval.Status == AllocationApprovalStatus.Pending
                            || approval.Status == AllocationApprovalStatus.BranchApproved)
            .Where(approval => caller.HasAllBranches
                            || approval.LocationId == null
                            || caller.BranchIds.Contains(approval.LocationId.Value))
            .OrderBy(approval => approval.RequestedOnUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([.. pending.Select(approval => approval.AssetId)], cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> names = await employees
            .GetNamesAsync([.. pending.Select(approval => approval.EmployeeId)], cancellationToken)
            .ConfigureAwait(false);

        PendingApproval[] rows =
        [
            .. pending.Select(approval => new PendingApproval(
                approval.Id,
                descriptors.GetValueOrDefault(approval.AssetId)?.AssetNumber ?? "—",
                descriptors.GetValueOrDefault(approval.AssetId)?.AssetName ?? "—",
                names.GetValueOrDefault(approval.EmployeeId) ?? "—",
                approval.RequestedOnUtc))
        ];

        return TypedResults.Ok<IReadOnlyCollection<PendingApproval>>(rows);
    }

    private static async Task<IReadOnlyCollection<AllocationListItem>> ProjectAsync(
        List<AssetAllocation> allocations,
        IAssetDescriptorReads assets,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([.. allocations.Select(allocation => allocation.AssetId)], cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> names = await employees
            .GetNamesAsync([.. allocations.Select(allocation => allocation.EmployeeId)], cancellationToken)
            .ConfigureAwait(false);

        DateOnly currentDate = clock.Today;

        return
        [
            .. allocations.Select(allocation => new AllocationListItem(
                allocation.Id,
                allocation.AssetId,
                descriptors.GetValueOrDefault(allocation.AssetId)?.AssetNumber ?? "—",
                descriptors.GetValueOrDefault(allocation.AssetId)?.AssetName ?? "—",
                names.GetValueOrDefault(allocation.EmployeeId) ?? "—",
                allocation.AllocatedOnUtc,
                allocation.ExpectedReturnDate,
                allocation.AllocationStatus,
                // Overdue is a question about the local calendar day, which is
                // why it comes from the clock rather than from UtcNow.Date.
                allocation.ReturnedOnUtc is null
                    && allocation.ExpectedReturnDate is { } due
                    && due < currentDate))
        ];
    }
}
