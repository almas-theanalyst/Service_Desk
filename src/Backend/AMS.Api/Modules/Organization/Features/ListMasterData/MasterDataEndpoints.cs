using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Organization.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Organization.Features.ListMasterData;

/// <summary>
/// A branch row. <c>AssetCount</c> is what currently sits there — the
/// Organization screen's right-hand column.
/// </summary>
public sealed record LocationListItem(
    int Id,
    string LocationCode,
    string LocationName,
    bool IsHeadOffice,
    bool IsActive,
    int AssetCount);

public sealed record DepartmentListItem(int Id, string DepartmentName, bool IsActive);

public sealed record VendorListItem(int Id, string VendorName, string? ContactPerson, string? Phone);

/// <summary>An application access can be granted to.</summary>
public sealed record ApplicationRow(int Id, string ApplicationName, bool IsActive);

/// <summary>
/// An employee row. <c>HeldAssetCount</c> is how many assets this person
/// currently holds.
/// </summary>
public sealed record EmployeeListItem(
    int Id,
    string EmployeeCode,
    string FullName,
    string? DepartmentName,
    string? LocationName,
    string? ReportingManagerName,
    int HeldAssetCount);

/// <summary>
/// The four master-data lists behind the Organization screen's tabs.
/// </summary>
/// <remarks>
/// Locations, departments and vendors are organisation-wide lookups — every
/// branch picks from the same list, so they are not branch-scoped. Employees
/// are, which is why only that one narrows on the caller's branches.
/// <para>
/// Asset counts come from the Assets module's <see cref="IAssetHoldingReads"/>
/// port rather than from a join, because this module may not name another
/// module's tables.
/// </para>
/// </remarks>
internal static class MasterDataEndpoints
{
    public static RouteGroupBuilder MapMasterData(this RouteGroupBuilder group)
    {
        group.MapGet("/locations", ListLocationsAsync)
             .RequireCapability(Capabilities.OrganizationView)
             .WithName("ListLocations")
             .WithSummary("Branches and the head office.");

        group.MapGet("/departments", ListDepartmentsAsync)
             .RequireCapability(Capabilities.OrganizationView)
             .WithName("ListDepartments")
             .WithSummary("Departments.");

        group.MapGet("/vendors", ListVendorsAsync)
             .RequireCapability(Capabilities.OrganizationView)
             .WithName("ListVendors")
             .WithSummary("Vendors.");

        group.MapGet("/applications", ListApplicationsAsync)
             .RequireCapability(Capabilities.OrganizationView)
             .WithName("ListApplications")
             .WithSummary("Applications access can be granted to.");

        group.MapGet("/employees", ListEmployeesAsync)
             .RequireCapability(Capabilities.OrganizationView)
             .WithName("ListEmployees")
             .WithSummary("Employees within the caller's branches.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<LocationListItem>>> ListLocationsAsync(
        AmsDbContext db,
        IAssetHoldingReads holdings,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, int> counts = await holdings
            .CountByLocationAsync(cancellationToken)
            .ConfigureAwait(false);

        List<Location> locations = await db.Set<Location>()
            .AsNoTracking()
            .OrderByDescending(location => location.IsHeadOffice)
            .ThenBy(location => location.LocationName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        LocationListItem[] rows =
        [
            .. locations.Select(location => new LocationListItem(
                location.Id,
                location.LocationCode,
                location.LocationName,
                location.IsHeadOffice,
                location.IsActive,
                counts.GetValueOrDefault(location.Id)))
        ];

        return TypedResults.Ok<IReadOnlyCollection<LocationListItem>>(rows);
    }

    private static async Task<Ok<IReadOnlyCollection<DepartmentListItem>>> ListDepartmentsAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<DepartmentListItem> departments = await db.Set<Department>()
            .AsNoTracking()
            .OrderBy(department => department.DepartmentName)
            .Select(department => new DepartmentListItem(
                department.Id,
                department.DepartmentName,
                department.IsActive))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<DepartmentListItem>>(departments);
    }

    private static async Task<Ok<IReadOnlyCollection<VendorListItem>>> ListVendorsAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<VendorListItem> vendors = await db.Set<Vendor>()
            .AsNoTracking()
            .OrderBy(vendor => vendor.VendorName)
            .Select(vendor => new VendorListItem(
                vendor.Id,
                vendor.VendorName,
                vendor.ContactPerson,
                vendor.Phone))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<VendorListItem>>(vendors);
    }

    private static async Task<Ok<IReadOnlyCollection<EmployeeListItem>>> ListEmployeesAsync(
        AmsDbContext db,
        IAssetHoldingReads holdings,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, int> counts = await holdings
            .CountByEmployeeAsync(cancellationToken)
            .ConfigureAwait(false);

        var employees = await db.Set<Employee>()
            .AsNoTracking()
            .InCallerBranches(caller, employee => employee.LocationId)
            .OrderBy(employee => employee.FullName)
            .Select(employee => new
            {
                employee.Id,
                employee.EmployeeCode,
                employee.FullName,
                DepartmentName = employee.Department!.DepartmentName,
                LocationName = employee.Location!.LocationName,
                ReportingManagerName = employee.ReportingManager!.FullName,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        EmployeeListItem[] rows =
        [
            .. employees.Select(employee => new EmployeeListItem(
                employee.Id,
                employee.EmployeeCode,
                employee.FullName,
                employee.DepartmentName,
                employee.LocationName,
                employee.ReportingManagerName,
                counts.GetValueOrDefault(employee.Id)))
        ];

        return TypedResults.Ok<IReadOnlyCollection<EmployeeListItem>>(rows);
    }

    private static async Task<Ok<IReadOnlyCollection<ApplicationRow>>> ListApplicationsAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        // Active only. Access to a retired application cannot be granted, and
        // offering it produces a request the write endpoint refuses.
        List<ApplicationRow> rows = await db.Set<Application>()
            .AsNoTracking()
            .Where(application => application.IsActive)
            .OrderBy(application => application.ApplicationName)
            .Select(application => new ApplicationRow(
                application.Id,
                application.ApplicationName,
                application.IsActive))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<ApplicationRow>>(rows);
    }
}
