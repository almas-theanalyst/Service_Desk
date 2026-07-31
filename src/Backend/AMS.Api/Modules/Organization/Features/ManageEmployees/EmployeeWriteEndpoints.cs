using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Organization.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Organization.Features.ManageEmployees;

/// <summary>An employee to create or edit.</summary>
public sealed record SaveEmployeeRequest(
    string EmployeeCode,
    string FullName,
    string? Email,
    string? Phone,
    int? DepartmentId,
    int? LocationId,
    int? ReportingManagerId,
    byte[]? RowVersion);

/// <summary>A newly created employee.</summary>
public sealed record CreatedEmployee(int Id, string EmployeeCode, string FullName);

/// <summary>Creating and editing people.</summary>
internal static class EmployeeWriteEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapEmployeeWrites(this RouteGroupBuilder group)
    {
        group.MapPost("/employees", CreateAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("CreateEmployee")
             .WithSummary("Add an employee.");

        group.MapPut("/employees/{employeeId:int}", UpdateAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("UpdateEmployee")
             .WithSummary("Edit an employee.");

        group.MapPost("/employees/{employeeId:int}/deactivate", DeactivateAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("DeactivateEmployee")
             .WithSummary("Mark an employee inactive. Their history stays.");

        return group;
    }

    private static async Task<Results<Created<CreatedEmployee>, ProblemHttpResult>> CreateAsync(
        [FromBody] SaveEmployeeRequest request,
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        ProblemHttpResult? invalid = await ValidateAsync(request, db, caller, null, cancellationToken)
            .ConfigureAwait(false);

        if (invalid is not null)
        {
            return invalid;
        }

        Employee employee = new()
        {
            EmployeeCode = request.EmployeeCode.Trim(),
            FullName = request.FullName.Trim(),
            Email = request.Email,
            Phone = request.Phone,
            DepartmentId = request.DepartmentId,
            LocationId = request.LocationId,
            ReportingManagerId = request.ReportingManagerId,
        };

        db.Add(employee);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"Employee code {request.EmployeeCode} is already in use.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/organization/employees/{employee.Id}",
            new CreatedEmployee(employee.Id, employee.EmployeeCode, employee.FullName));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateAsync(
        int employeeId,
        [FromBody] SaveEmployeeRequest request,
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        Employee? employee = await db.Set<Employee>()
            .FirstOrDefaultAsync(candidate => candidate.Id == employeeId, cancellationToken)
            .ConfigureAwait(false);

        if (employee is null || !caller.CanReachBranch(employee.LocationId))
        {
            return TypedResults.Problem("Employee not found.", statusCode: StatusCodes.Status404NotFound);
        }

        ProblemHttpResult? invalid = await ValidateAsync(request, db, caller, employeeId, cancellationToken)
            .ConfigureAwait(false);

        if (invalid is not null)
        {
            return invalid;
        }

        if (request.RowVersion is { Length: > 0 })
        {
            db.Entry(employee).Property(row => row.RowVersion).OriginalValue = request.RowVersion;
        }

        employee.EmployeeCode = request.EmployeeCode.Trim();
        employee.FullName = request.FullName.Trim();
        employee.Email = request.Email;
        employee.Phone = request.Phone;
        employee.DepartmentId = request.DepartmentId;
        employee.LocationId = request.LocationId;
        employee.ReportingManagerId = request.ReportingManagerId;

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Problem(
                "Somebody else changed this employee while you were editing. Reload and try again.",
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"Employee code {request.EmployeeCode} is already in use.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeactivateAsync(
        int employeeId,
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        Employee? employee = await db.Set<Employee>()
            .FirstOrDefaultAsync(candidate => candidate.Id == employeeId, cancellationToken)
            .ConfigureAwait(false);

        if (employee is null || !caller.CanReachBranch(employee.LocationId))
        {
            return TypedResults.Problem("Employee not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (!employee.IsActive)
        {
            return TypedResults.Problem(
                "That employee is already inactive.",
                statusCode: StatusCodes.Status409Conflict);
        }

        employee.IsActive = false;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>Shared validation for create and edit.</summary>
    private static async Task<ProblemHttpResult?> ValidateAsync(
        SaveEmployeeRequest request,
        AmsDbContext db,
        IUserContext caller,
        int? employeeId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.EmployeeCode) || string.IsNullOrWhiteSpace(request.FullName))
        {
            return TypedResults.Problem(
                "An employee needs a code and a name.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!caller.CanReachBranch(request.LocationId))
        {
            // Same shape as not-found: placing somebody into a branch the caller
            // cannot see would put a record where they can never look at it.
            return TypedResults.Problem(
                "That branch is not one you can place employees in.",
                statusCode: StatusCodes.Status404NotFound);
        }

        if (employeeId is { } id && request.ReportingManagerId == id)
        {
            // A one-step cycle. Deeper cycles are possible and not guarded here —
            // approval routing walks one level, so a longer loop cannot hang it,
            // and rejecting the obvious case catches the mistake people make.
            return TypedResults.Problem(
                "An employee cannot report to themselves.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.DepartmentId is { } departmentId
            && !await db.Set<Department>().AnyAsync(row => row.Id == departmentId, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.Problem("That department does not exist.", statusCode: StatusCodes.Status404NotFound);
        }

        if (request.ReportingManagerId is { } managerId
            && !await db.Set<Employee>().AnyAsync(row => row.Id == managerId, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.Problem("That manager does not exist.", statusCode: StatusCodes.Status404NotFound);
        }

        return null;
    }
}
