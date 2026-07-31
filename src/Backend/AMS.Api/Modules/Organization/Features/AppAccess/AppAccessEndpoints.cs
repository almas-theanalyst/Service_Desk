using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Organization.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Organization.Features.AppAccess;

/// <summary>One grant, active or historical.</summary>
public sealed record GrantRow(
    int Id,
    int EmployeeId,
    string EmployeeName,
    string ApplicationName,
    string? ApplicationLoginId,
    DateTime GrantedOnUtc,
    DateTime? RevokedOnUtc,
    bool IsActive);

/// <summary>Access to give somebody.</summary>
public sealed record GrantAccessRequest(int EmployeeId, int ApplicationId, string? ApplicationLoginId);

/// <summary>
/// Who can get into which internal application.
/// </summary>
/// <remarks>
/// The offboarding question — "what did this person have access to" — is the
/// reason this exists, and it is why revoking sets a date instead of deleting a
/// row. A deleted grant cannot answer it.
/// </remarks>
internal static class AppAccessEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapAppAccess(this RouteGroupBuilder group)
    {
        group.MapGet("/app-access", ListAsync)
             .RequireCapability(Capabilities.AppAccessManage)
             .WithName("ListAppAccess")
             .WithSummary("Application grants, optionally for one employee.");

        group.MapPost("/app-access", GrantAsync)
             .RequireCapability(Capabilities.AppAccessManage)
             .WithName("GrantAppAccess")
             .WithSummary("Give an employee access to an application.");

        group.MapPost("/app-access/{grantId:int}/revoke", RevokeAsync)
             .RequireCapability(Capabilities.AppAccessManage)
             .WithName("RevokeAppAccess")
             .WithSummary("Revoke a grant. The row stays for the audit trail.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<GrantRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken,
        [FromQuery] int? employeeId = null,
        [FromQuery] bool activeOnly = false)
    {
        IQueryable<EmployeeApplication> query = db.Set<EmployeeApplication>().AsNoTracking();

        if (employeeId is { } id)
        {
            query = query.Where(grant => grant.EmployeeId == id);
        }

        if (activeOnly)
        {
            query = query.Where(grant => grant.RevokedOnUtc == null);
        }

        List<GrantRow> rows = await query
            .OrderBy(grant => grant.Employee!.FullName)
            .ThenBy(grant => grant.Application!.ApplicationName)
            .Select(grant => new GrantRow(
                grant.Id,
                grant.EmployeeId,
                grant.Employee!.FullName,
                grant.Application!.ApplicationName,
                grant.ApplicationLoginId,
                grant.GrantedOnUtc,
                grant.RevokedOnUtc,
                grant.RevokedOnUtc == null))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<GrantRow>>(rows);
    }

    private static async Task<Results<Created, ProblemHttpResult>> GrantAsync(
        [FromBody] GrantAccessRequest request,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        Employee? employee = await db.Set<Employee>()
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.EmployeeId, cancellationToken)
            .ConfigureAwait(false);

        if (employee is null || !caller.CanReachBranch(employee.LocationId))
        {
            return TypedResults.Problem("Employee not found.", statusCode: StatusCodes.Status404NotFound);
        }

        bool applicationExists = await db.Set<Application>()
            .AnyAsync(application => application.Id == request.ApplicationId, cancellationToken)
            .ConfigureAwait(false);

        if (!applicationExists)
        {
            return TypedResults.Problem("Application not found.", statusCode: StatusCodes.Status404NotFound);
        }

        db.Add(new EmployeeApplication
        {
            EmployeeId = request.EmployeeId,
            ApplicationId = request.ApplicationId,
            ApplicationLoginId = request.ApplicationLoginId,
            GrantedOnUtc = clock.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            // The filtered unique index allows any number of revoked rows and
            // exactly one live one, so this can only mean they already have it.
            return TypedResults.Problem(
                "That employee already has access to this application.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created("/api/organization/app-access");
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> RevokeAsync(
        int grantId,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        EmployeeApplication? grant = await db.Set<EmployeeApplication>()
            .Include(row => row.Employee)
            .FirstOrDefaultAsync(row => row.Id == grantId, cancellationToken)
            .ConfigureAwait(false);

        if (grant is null || !caller.CanReachBranch(grant.Employee?.LocationId))
        {
            return TypedResults.Problem("Grant not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (grant.RevokedOnUtc is not null)
        {
            return TypedResults.Problem(
                "That access has already been revoked.",
                statusCode: StatusCodes.Status409Conflict);
        }

        grant.RevokedOnUtc = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
