using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Organization.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Organization.Features.ManageMasterData;

/// <summary>A branch to create or rename.</summary>
public sealed record SaveLocationRequest(string LocationCode, string LocationName, bool IsHeadOffice);

/// <summary>A department to create or rename.</summary>
public sealed record SaveDepartmentRequest(string DepartmentName);

/// <summary>A supplier to create or edit.</summary>
public sealed record SaveVendorRequest(string VendorName, string? ContactPerson, string? Phone, string? Email);

/// <summary>An internal application access can be granted to.</summary>
public sealed record SaveApplicationRequest(string ApplicationName);

/// <summary>What a newly created lookup row is.</summary>
public sealed record CreatedLookup(int Id, string Name);

/// <summary>
/// Writes for the organisation-wide lookups.
/// </summary>
/// <remarks>
/// None of these are branch-scoped. Every branch picks from the same list of
/// departments and vendors, so scoping them would mean a branch administrator
/// creating a department only they can see — which is how two "Finance"
/// departments end up in one organisation.
/// <para>
/// Nothing here deletes. A department with people in it, or a vendor on a
/// contract, cannot go away without taking history with it, so they deactivate.
/// </para>
/// </remarks>
internal static class MasterDataWriteEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapMasterDataWrites(this RouteGroupBuilder group)
    {
        group.MapPost("/locations", CreateLocationAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("CreateLocation")
             .WithSummary("Add a branch.");

        group.MapPut("/locations/{locationId:int}", UpdateLocationAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("UpdateLocation")
             .WithSummary("Rename a branch or change its head-office flag.");

        group.MapPost("/departments", CreateDepartmentAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("CreateDepartment")
             .WithSummary("Add a department.");

        group.MapPost("/departments/{departmentId:int}/toggle", ToggleDepartmentAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("ToggleDepartment")
             .WithSummary("Activate or deactivate a department.");

        group.MapPost("/vendors", CreateVendorAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("CreateVendor")
             .WithSummary("Add a supplier.");

        group.MapPut("/vendors/{vendorId:int}", UpdateVendorAsync)
             .RequireCapability(Capabilities.OrganizationEdit)
             .WithName("UpdateVendor")
             .WithSummary("Edit a supplier's contact details.");

        group.MapPost("/applications", CreateApplicationAsync)
             .RequireCapability(Capabilities.AppAccessManage)
             .WithName("CreateApplication")
             .WithSummary("Add an application access can be granted to.");

        return group;
    }

    private static async Task<Results<Created<CreatedLookup>, ProblemHttpResult>> CreateLocationAsync(
        [FromBody] SaveLocationRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.LocationCode) || string.IsNullOrWhiteSpace(request.LocationName))
        {
            return TypedResults.Problem(
                "A branch needs a code and a name.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        Location location = new()
        {
            LocationCode = request.LocationCode.Trim(),
            LocationName = request.LocationName.Trim(),
            IsHeadOffice = request.IsHeadOffice,
        };

        db.Add(location);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            // Either the code is taken or a head office already exists. Both are
            // filtered unique indexes and both are worth distinguishing, because
            // the second one is not obvious from what the caller sent.
            return TypedResults.Problem(
                request.IsHeadOffice
                    ? "That code is already in use, or a head office is already set."
                    : $"Branch code {request.LocationCode} is already in use.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/organization/locations/{location.Id}",
            new CreatedLookup(location.Id, location.LocationName));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateLocationAsync(
        int locationId,
        [FromBody] SaveLocationRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        Location? location = await db.Set<Location>()
            .FirstOrDefaultAsync(candidate => candidate.Id == locationId, cancellationToken)
            .ConfigureAwait(false);

        if (location is null)
        {
            return TypedResults.Problem("Branch not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (string.IsNullOrWhiteSpace(request.LocationName))
        {
            return TypedResults.Problem("A branch needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        location.LocationCode = request.LocationCode.Trim();
        location.LocationName = request.LocationName.Trim();
        location.IsHeadOffice = request.IsHeadOffice;

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                "That code is already in use, or a head office is already set.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Created<CreatedLookup>, ProblemHttpResult>> CreateDepartmentAsync(
        [FromBody] SaveDepartmentRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.DepartmentName))
        {
            return TypedResults.Problem("A department needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        Department department = new() { DepartmentName = request.DepartmentName.Trim() };

        db.Add(department);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"A department called {request.DepartmentName} already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/organization/departments/{department.Id}",
            new CreatedLookup(department.Id, department.DepartmentName));
    }

    /// <summary>
    /// Flips a department's active flag.
    /// </summary>
    /// <remarks>
    /// Deactivation rather than deletion: employees point at departments, and a
    /// deleted one either orphans them or cascades them away. Retiring keeps the
    /// history readable and removes the department from new pick lists.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> ToggleDepartmentAsync(
        int departmentId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        Department? department = await db.Set<Department>()
            .FirstOrDefaultAsync(candidate => candidate.Id == departmentId, cancellationToken)
            .ConfigureAwait(false);

        if (department is null)
        {
            return TypedResults.Problem("Department not found.", statusCode: StatusCodes.Status404NotFound);
        }

        department.IsActive = !department.IsActive;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Created<CreatedLookup>, ProblemHttpResult>> CreateVendorAsync(
        [FromBody] SaveVendorRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.VendorName))
        {
            return TypedResults.Problem("A supplier needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        Vendor vendor = new()
        {
            VendorName = request.VendorName.Trim(),
            ContactPerson = request.ContactPerson,
            Phone = request.Phone,
            Email = request.Email,
        };

        db.Add(vendor);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"A supplier called {request.VendorName} already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/organization/vendors/{vendor.Id}",
            new CreatedLookup(vendor.Id, vendor.VendorName));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateVendorAsync(
        int vendorId,
        [FromBody] SaveVendorRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        Vendor? vendor = await db.Set<Vendor>()
            .FirstOrDefaultAsync(candidate => candidate.Id == vendorId, cancellationToken)
            .ConfigureAwait(false);

        if (vendor is null)
        {
            return TypedResults.Problem("Supplier not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (string.IsNullOrWhiteSpace(request.VendorName))
        {
            return TypedResults.Problem("A supplier needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        vendor.VendorName = request.VendorName.Trim();
        vendor.ContactPerson = request.ContactPerson;
        vendor.Phone = request.Phone;
        vendor.Email = request.Email;

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                "Another supplier already has that name.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Created<CreatedLookup>, ProblemHttpResult>> CreateApplicationAsync(
        [FromBody] SaveApplicationRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ApplicationName))
        {
            return TypedResults.Problem("An application needs a name.", statusCode: StatusCodes.Status400BadRequest);
        }

        Application application = new() { ApplicationName = request.ApplicationName.Trim() };

        db.Add(application);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"An application called {request.ApplicationName} already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/organization/applications/{application.Id}",
            new CreatedLookup(application.Id, application.ApplicationName));
    }
}
