using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Organization.Contracts;
using AMS.Api.Modules.Transfers.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AMS.Api.Modules.Transfers.Features.CompleteTransfer;

/// <summary>One row of the transfer register.</summary>
public sealed record TransferListItem(
    int Id,
    string AssetNumber,
    string AssetName,
    string TransferType,
    string From,
    string To,
    string Status,
    DateTime RequestedOnUtc);

/// <summary>A decision on a transfer. Remarks are required to reject.</summary>
public sealed record TransferDecisionRequest(string? Remarks);

/// <summary>A new transfer request. Only the pair matching the type is read.</summary>
public sealed record CreateTransferRequest(
    int AssetId,
    TransferType TransferType,
    int? ToEmployeeId,
    int? ToDepartmentId,
    int? ToLocationId,
    string? ToCostCenter,
    string? Remarks);

/// <summary>Raising, approving and completing transfers.</summary>
internal static class TransferEndpoints
{
    public static RouteGroupBuilder MapTransfers(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireCapability(Capabilities.TransferView)
             .WithName("ListTransfers")
             .WithSummary("Transfer requests involving the caller's branches.");

        group.MapPost("/", CreateAsync)
             .RequireCapability(Capabilities.TransferView)
             .WithName("CreateTransfer")
             .WithSummary("Raise a transfer request.");

        group.MapPost("/{transferId:int}/approve", ApproveAsync)
             .RequireCapability(Capabilities.TransferApprove)
             .WithName("ApproveTransfer")
             .WithSummary("Approve a transfer request.");

        group.MapPost("/{transferId:int}/reject", RejectAsync)
             .RequireCapability(Capabilities.TransferApprove)
             .WithName("RejectTransfer")
             .WithSummary("Reject a transfer request.");

        group.MapPost("/{transferId:int}/cancel", CancelAsync)
             .RequireCapability(Capabilities.TransferView)
             .WithName("CancelTransfer")
             .WithSummary("Withdraw a transfer request that has not been approved.");

        group.MapPost("/{transferId:int}/complete", CompleteAsync)
             .RequireCapability(Capabilities.TransferApprove)
             .WithName("CompleteTransfer")
             .WithSummary("Apply an approved transfer to the asset.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<TransferListItem>>> ListAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        ILocationLookup locations,
        IEmployeeLookup employees,
        IDepartmentLookup departments,
        CancellationToken cancellationToken)
    {
        List<AssetTransferRequest> transfers = await db.Set<AssetTransferRequest>()
            .AsNoTracking()
            .Where(request => caller.HasAllBranches
                           || (request.FromLocationId != null && caller.BranchIds.Contains(request.FromLocationId.Value))
                           || (request.ToLocationId != null && caller.BranchIds.Contains(request.ToLocationId.Value)))
            .OrderByDescending(request => request.RequestedOnUtc)
            .Take(500)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([.. transfers.Select(request => request.AssetId)], cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> branchNames = await locations
            .GetNamesAsync(
                [.. transfers.SelectMany(request => new[] { request.FromLocationId, request.ToLocationId }).OfType<int>()],
                cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> employeeNames = await employees
            .GetNamesAsync(
                [.. transfers.SelectMany(request => new[] { request.FromEmployeeId, request.ToEmployeeId }).OfType<int>()],
                cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> departmentNames = await departments
            .GetNamesAsync(
                [.. transfers.SelectMany(request => new[] { request.FromDepartmentId, request.ToDepartmentId }).OfType<int>()],
                cancellationToken)
            .ConfigureAwait(false);

        TransferListItem[] rows =
        [
            .. transfers.Select(request => new TransferListItem(
                request.Id,
                descriptors.GetValueOrDefault(request.AssetId)?.AssetNumber ?? "—",
                descriptors.GetValueOrDefault(request.AssetId)?.AssetName ?? "—",
                request.TransferType.ToString(),
                Describe(request, from: true, branchNames, employeeNames, departmentNames),
                Describe(request, from: false, branchNames, employeeNames, departmentNames),
                request.Status.ToString(),
                request.RequestedOnUtc))
        ];

        return TypedResults.Ok<IReadOnlyCollection<TransferListItem>>(rows);
    }

    /// <summary>Renders whichever end of the transfer is meaningful for its type.</summary>
    private static string Describe(
        AssetTransferRequest request,
        bool from,
        IReadOnlyDictionary<int, string> branches,
        IReadOnlyDictionary<int, string> employees,
        IReadOnlyDictionary<int, string> departments) => request.TransferType switch
        {
            TransferType.Employee => (from ? request.FromEmployeeId : request.ToEmployeeId) is { } employeeId
                ? employees.GetValueOrDefault(employeeId) ?? "—"
                : "—",
            // A department transfer stores a destination and used to render "—"
            // at both ends, so whoever had to approve it could not see where the
            // asset was going.
            TransferType.Department => (from ? request.FromDepartmentId : request.ToDepartmentId) is { } departmentId
                ? departments.GetValueOrDefault(departmentId) ?? "—"
                : "—",
            TransferType.Branch => (from ? request.FromLocationId : request.ToLocationId) is { } locationId
                ? branches.GetValueOrDefault(locationId) ?? "—"
                : "—",
            TransferType.CostCenter => (from ? request.FromCostCenter : request.ToCostCenter) ?? "—",
            _ => "—",
        };

    private static async Task<Results<Created, ProblemHttpResult>> CreateAsync(
        [FromBody] CreateTransferRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IClock clock,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([request.AssetId], cancellationToken)
            .ConfigureAwait(false);

        if (!descriptors.TryGetValue(request.AssetId, out AssetDescriptor? asset)
            || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        // The type decides which destination is required. Checked here so the
        // caller gets a sentence rather than a check-constraint violation.
        string? missing = request.TransferType switch
        {
            TransferType.Employee when request.ToEmployeeId is null => "an employee",
            TransferType.Department when request.ToDepartmentId is null => "a department",
            TransferType.Branch when request.ToLocationId is null => "a branch",
            TransferType.CostCenter when string.IsNullOrWhiteSpace(request.ToCostCenter) => "a cost centre",
            _ => null,
        };

        if (missing is not null)
        {
            return TypedResults.Problem(
                $"A {request.TransferType} transfer needs {missing} to transfer to.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        db.Add(new AssetTransferRequest
        {
            AssetId = request.AssetId,
            TransferType = request.TransferType,
            Status = TransferStatus.Requested,
            FromEmployeeId = asset.CurrentEmployeeId,
            ToEmployeeId = request.ToEmployeeId,
            ToDepartmentId = request.ToDepartmentId,
            FromLocationId = asset.CurrentLocationId,
            ToLocationId = request.ToLocationId,
            ToCostCenter = request.ToCostCenter,
            Remarks = request.Remarks,
            RequestedByUserId = caller.UserId ?? 0,
            RequestedOnUtc = clock.UtcNow,
            SapSyncStatus = SapSyncStatus.NotApplicable,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Created("/api/transfers");
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ApproveAsync(
        int transferId,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetTransferRequest? request = await Load(db, transferId, cancellationToken).ConfigureAwait(false);

        if (request is null || !caller.CanReachBranch(request.FromLocationId))
        {
            return TypedResults.Problem("Transfer not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (request.Status != TransferStatus.Requested)
        {
            return TypedResults.Problem(
                $"This transfer is already {request.Status.ToString().ToLowerInvariant()}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        request.Status = TransferStatus.Approved;
        request.ApprovedByUserId = caller.UserId;
        request.ApprovedOnUtc = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>Rejects a request, with a reason the requester can act on.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> RejectAsync(
        int transferId,
        [FromBody] TransferDecisionRequest request,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Remarks))
        {
            // Same rule as an allocation rejection: a refusal with no reason
            // becomes a conversation somebody has to start from scratch.
            return TypedResults.Problem(
                "Say why the transfer is being rejected.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        AssetTransferRequest? transfer = await Load(db, transferId, cancellationToken).ConfigureAwait(false);

        if (transfer is null || !caller.CanReachBranch(transfer.FromLocationId))
        {
            return TypedResults.Problem("Transfer not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (transfer.Status != TransferStatus.Requested)
        {
            return TypedResults.Problem(
                $"This transfer is already {transfer.Status.ToString().ToLowerInvariant()}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        transfer.Status = TransferStatus.Rejected;
        transfer.ApprovedByUserId = caller.UserId;
        transfer.ApprovedOnUtc = clock.UtcNow;
        transfer.Remarks = request.Remarks;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Withdraws a request that has not been decided yet.
    /// </summary>
    /// <remarks>
    /// Only the person who raised it, and only while it is still pending. Once
    /// approved it is somebody else's decision to unwind, which is a rejection
    /// or a fresh transfer back — not a quiet cancel.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> CancelAsync(
        int transferId,
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        AssetTransferRequest? transfer = await Load(db, transferId, cancellationToken).ConfigureAwait(false);

        if (transfer is null || !caller.CanReachBranch(transfer.FromLocationId))
        {
            return TypedResults.Problem("Transfer not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (transfer.RequestedByUserId != caller.UserId && !caller.Has(Capabilities.TransferApprove))
        {
            return TypedResults.Problem("Transfer not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (transfer.Status != TransferStatus.Requested)
        {
            return TypedResults.Problem(
                $"This transfer is already {transfer.Status.ToString().ToLowerInvariant()} and cannot be withdrawn.",
                statusCode: StatusCodes.Status409Conflict);
        }

        transfer.Status = TransferStatus.Cancelled;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Applies an approved transfer to the asset.
    /// </summary>
    /// <remarks>
    /// One transaction: the asset's mapping columns move, the timeline records
    /// it, and the row is queued for SAP. Queued rather than pushed inline — SAP
    /// being down must not fail a transfer that has already happened physically,
    /// so a background job drains the queue and retries failures.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> CompleteAsync(
        int transferId,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetTransferRequest? request = await Load(db, transferId, cancellationToken).ConfigureAwait(false);

        if (request is null || !caller.CanReachBranch(request.FromLocationId))
        {
            return TypedResults.Problem("Transfer not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (request.Status != TransferStatus.Approved)
        {
            return TypedResults.Problem(
                "Only an approved transfer can be completed.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await db.ExecuteInTransactionAsync(async token =>
            {
            switch (request.TransferType)
            {
            case TransferType.Employee:
                await assetWrites.SetHolderAsync(
                    request.AssetId,
                    request.ToEmployeeId,
                    new AssetEventEntry("Transferred", "Transferred to a new holder", EmployeeId: request.ToEmployeeId),
                    token).ConfigureAwait(false);
                break;
            case TransferType.Branch:
                await assetWrites.SetLocationAsync(
                    request.AssetId,
                    request.ToLocationId!.Value,
                    new AssetEventEntry("Transferred", "Transferred to a new branch", LocationId: request.ToLocationId),
                    token).ConfigureAwait(false);
                break;
            default:
                await assetWrites.AppendEventAsync(
                    request.AssetId,
                    new AssetEventEntry("Transferred", $"{request.TransferType} transfer completed"),
                    token).ConfigureAwait(false);
                break;
            }
            request.Status = TransferStatus.Completed;
            request.CompletedOnUtc = clock.UtcNow;
            request.SapSyncStatus = SapSyncStatus.Pending;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static Task<AssetTransferRequest?> Load(
        AmsDbContext db,
        int transferId,
        CancellationToken cancellationToken) =>
        db.Set<AssetTransferRequest>()
          .FirstOrDefaultAsync(request => request.Id == transferId, cancellationToken);
}
