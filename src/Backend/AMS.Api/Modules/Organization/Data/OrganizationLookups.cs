using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Organization.Contracts;
using AMS.Api.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Organization.Data;

/// <summary>Implements the branch-name port.</summary>
internal sealed class LocationLookup(AmsDbContext db) : ILocationLookup
{
    public async Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> locationIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(locationIds);

        if (locationIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        int[] ids = [.. locationIds.Distinct()];

        return await db.Set<Location>()
            .AsNoTracking()
            .Where(location => ids.Contains(location.Id))
            .ToDictionaryAsync(location => location.Id, location => location.LocationName, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int?> GetHeadOfficeIdAsync(CancellationToken cancellationToken) =>
        await db.Set<Location>()
            .AsNoTracking()
            .Where(location => location.IsHeadOffice)
            .Select(location => (int?)location.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
}

/// <summary>Implements the department-name port.</summary>
internal sealed class DepartmentLookup(AmsDbContext db) : IDepartmentLookup
{
    public async Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> departmentIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);

        if (departmentIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        int[] ids = [.. departmentIds.Distinct()];

        return await db.Set<Department>()
            .AsNoTracking()
            .Where(department => ids.Contains(department.Id))
            .ToDictionaryAsync(department => department.Id, department => department.DepartmentName, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Implements the vendor-name port.</summary>
internal sealed class VendorLookup(AmsDbContext db) : IVendorLookup
{
    public async Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> vendorIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vendorIds);

        if (vendorIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        int[] ids = [.. vendorIds.Distinct()];

        return await db.Set<Vendor>()
            .AsNoTracking()
            .Where(vendor => ids.Contains(vendor.Id))
            .ToDictionaryAsync(vendor => vendor.Id, vendor => vendor.VendorName, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Implements the employee-name port.</summary>
internal sealed class EmployeeLookup(AmsDbContext db) : IEmployeeLookup
{
    public async Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> employeeIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(employeeIds);

        if (employeeIds.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        int[] ids = [.. employeeIds.Distinct()];

        return await db.Set<Employee>()
            .AsNoTracking()
            .Where(employee => ids.Contains(employee.Id))
            .ToDictionaryAsync(employee => employee.Id, employee => employee.FullName, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, int>> GetIdsByCodeAsync(
        IReadOnlyCollection<string> employeeCodes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(employeeCodes);

        if (employeeCodes.Count == 0)
        {
            return new Dictionary<string, int>(StringComparer.Ordinal);
        }

        string[] codes = [.. employeeCodes.Distinct(StringComparer.Ordinal)];

        return await db.Set<Employee>()
            .AsNoTracking()
            .Where(employee => codes.Contains(employee.EmployeeCode))
            .ToDictionaryAsync(employee => employee.EmployeeCode, employee => employee.Id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int?> GetReportingManagerIdAsync(int employeeId, CancellationToken cancellationToken) =>
        await db.Set<Employee>()
            .AsNoTracking()
            .Where(employee => employee.Id == employeeId)
            .Select(employee => employee.ReportingManagerId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
}
