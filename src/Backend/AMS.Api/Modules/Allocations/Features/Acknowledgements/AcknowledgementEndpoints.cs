using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Allocations.Domain;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Allocations.Features.Acknowledgements;

/// <summary>One consent form and where it has got to.</summary>
public sealed record AcknowledgementRow(
    int Id,
    int AllocationId,
    string AssetNumber,
    string AssetName,
    string EmployeeName,
    string Status,
    DateTime? SignedOnUtc,
    DateTime? ManagerApprovedOnUtc);

/// <summary>The signature the employee drew, already uploaded.</summary>
public sealed record SignAcknowledgementRequest(string SignatureImagePath);

/// <summary>
/// The undertaking an employee signs for an asset, and the manager approval
/// behind it.
/// </summary>
/// <remarks>
/// A three-step machine: generated, signed, approved. Each step refuses to run
/// out of order, because the point of the form is that the signature happened
/// before the approval — an approval on an unsigned form is a manager attesting
/// to something nobody agreed to.
/// <para>
/// Signing is the one action here an ordinary employee performs, and it checks
/// the token's employee id rather than a capability. Somebody else signing your
/// undertaking is the exact failure this document exists to prevent.
/// </para>
/// </remarks>
internal static class AcknowledgementEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapAcknowledgements(this RouteGroupBuilder group)
    {
        group.MapGet("/acknowledgements", ListAsync)
             .RequireCapability(Capabilities.AcknowledgementManage)
             .WithName("ListAcknowledgements")
             .WithSummary("Consent forms and their status.");

        group.MapPost("/{allocationId:int}/acknowledgement", GenerateAsync)
             .RequireCapability(Capabilities.AcknowledgementManage)
             .WithName("GenerateAcknowledgement")
             .WithSummary("Raise the consent form for an allocation.");

        group.MapPost("/{allocationId:int}/acknowledgement/sign", SignAsync)
             .RequireAuthorization()
             .WithName("SignAcknowledgement")
             .WithSummary("The holder signs their own undertaking.");

        group.MapPost("/{allocationId:int}/acknowledgement/approve", ApproveAsync)
             .RequireCapability(Capabilities.AcknowledgementManage)
             .WithName("ApproveAcknowledgement")
             .WithSummary("The manager approves a signed undertaking.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<AcknowledgementRow>>> ListAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IEmployeeLookup employees,
        CancellationToken cancellationToken)
    {
        var rows = await db.Set<AssetAcknowledgement>()
            .AsNoTracking()
            .Select(acknowledgement => new
            {
                acknowledgement.Id,
                acknowledgement.AllocationId,
                acknowledgement.Status,
                acknowledgement.SignedOnUtc,
                acknowledgement.ManagerApprovedOnUtc,
                AssetId = acknowledgement.Allocation!.AssetId,
                EmployeeId = acknowledgement.Allocation!.EmployeeId,
                LocationId = acknowledgement.Allocation!.LocationId,
            })
            .Where(row => caller.HasAllBranches
                       || row.LocationId == null
                       || caller.BranchIds.Contains(row.LocationId.Value))
            .OrderByDescending(row => row.Id)
            .Take(500)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([.. rows.Select(row => row.AssetId)], cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> names = await employees
            .GetNamesAsync([.. rows.Select(row => row.EmployeeId)], cancellationToken)
            .ConfigureAwait(false);

        AcknowledgementRow[] result =
        [
            .. rows.Select(row => new AcknowledgementRow(
                row.Id,
                row.AllocationId,
                descriptors.GetValueOrDefault(row.AssetId)?.AssetNumber ?? "—",
                descriptors.GetValueOrDefault(row.AssetId)?.AssetName ?? "—",
                names.GetValueOrDefault(row.EmployeeId) ?? "—",
                row.Status.ToString(),
                row.SignedOnUtc,
                row.ManagerApprovedOnUtc))
        ];

        return TypedResults.Ok<IReadOnlyCollection<AcknowledgementRow>>(result);
    }

    private static async Task<Results<Created, ProblemHttpResult>> GenerateAsync(
        int allocationId,
        AmsDbContext db,
        IUserContext caller,
        IEmployeeLookup employees,
        CancellationToken cancellationToken)
    {
        AssetAllocation? allocation = await db.Set<AssetAllocation>()
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == allocationId, cancellationToken)
            .ConfigureAwait(false);

        if (allocation is null || !caller.CanReachBranch(allocation.LocationId))
        {
            return TypedResults.Problem("Allocation not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (allocation.ReturnedOnUtc is not null)
        {
            return TypedResults.Problem(
                "That asset has already been returned. There is nothing to acknowledge.",
                statusCode: StatusCodes.Status409Conflict);
        }

        // The manager is resolved now, from the reporting line, and stored. It
        // has to be a snapshot: an employee who changes manager mid-approval
        // should not have the form silently reassigned underneath them.
        int? managerId = await employees
            .GetReportingManagerIdAsync(allocation.EmployeeId, cancellationToken)
            .ConfigureAwait(false);

        db.Add(new AssetAcknowledgement
        {
            AllocationId = allocationId,
            Status = AcknowledgementStatus.PendingSignature,
            ManagerUserId = managerId,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                "A consent form already exists for that allocation.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created($"/api/allocations/{allocationId}/acknowledgement");
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SignAsync(
        int allocationId,
        [FromBody] SignAcknowledgementRequest request,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SignatureImagePath))
        {
            return TypedResults.Problem(
                "A signature is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        AssetAcknowledgement? acknowledgement = await db.Set<AssetAcknowledgement>()
            .Include(row => row.Allocation)
            .FirstOrDefaultAsync(row => row.AllocationId == allocationId, cancellationToken)
            .ConfigureAwait(false);

        if (acknowledgement is null)
        {
            return TypedResults.Problem("Consent form not found.", statusCode: StatusCodes.Status404NotFound);
        }

        // Only the holder signs. Not an administrator acting for them, not a
        // colleague — an undertaking somebody else signed is worth nothing.
        if (acknowledgement.Allocation!.EmployeeId != caller.EmployeeId)
        {
            return TypedResults.Problem("Consent form not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (acknowledgement.Status != AcknowledgementStatus.PendingSignature)
        {
            return TypedResults.Problem(
                $"That form is {acknowledgement.Status.ToString().ToLowerInvariant()} and cannot be signed now.",
                statusCode: StatusCodes.Status409Conflict);
        }

        acknowledgement.SignatureImagePath = request.SignatureImagePath;
        acknowledgement.SignedOnUtc = clock.UtcNow;
        acknowledgement.Status = AcknowledgementStatus.PendingManagerApproval;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ApproveAsync(
        int allocationId,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        AssetAcknowledgement? acknowledgement = await db.Set<AssetAcknowledgement>()
            .Include(row => row.Allocation)
            .FirstOrDefaultAsync(row => row.AllocationId == allocationId, cancellationToken)
            .ConfigureAwait(false);

        if (acknowledgement is null || !caller.CanReachBranch(acknowledgement.Allocation?.LocationId))
        {
            return TypedResults.Problem("Consent form not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (acknowledgement.Status != AcknowledgementStatus.PendingManagerApproval)
        {
            // Approving an unsigned form is a manager attesting to something
            // nobody agreed to, which is the one thing the sequence prevents.
            return TypedResults.Problem(
                acknowledgement.Status == AcknowledgementStatus.PendingSignature
                    ? "That form has not been signed yet."
                    : "That form has already been approved.",
                statusCode: StatusCodes.Status409Conflict);
        }

        acknowledgement.ManagerApprovedOnUtc = clock.UtcNow;
        acknowledgement.Status = AcknowledgementStatus.Completed;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
