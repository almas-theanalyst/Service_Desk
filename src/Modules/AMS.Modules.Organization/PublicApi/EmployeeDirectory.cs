using AMS.Modules.Organization.Persistence;
using AMS.Modules.Organization.PublicApi.Organization;
using Microsoft.EntityFrameworkCore;

namespace AMS.Modules.Organization.PublicApi;

/// <summary>Organization's answer to "who do they report to, and where do they work".</summary>
/// <remarks>
/// One reader of <c>Employee.ReportingManagerId</c>, not four. Approval
/// routing, SLA escalation and the joiner workflow all want a manager, and
/// each one reading the column itself would be three more places to change
/// when acting managers arrive.
/// </remarks>
public sealed class EmployeeDirectory(OrganizationDbContext db) : IEmployeeDirectory
{
    public async Task<int?> ManagerOfAsync(int employeeId, CancellationToken ct) =>
        await db.Employees
            .AsNoTracking()
            .Where(e => e.Id == employeeId)
            .Select(e => e.ReportingManagerId)
            .SingleOrDefaultAsync(ct);

    public async Task<int?> BranchOfAsync(int employeeId, CancellationToken ct) =>
        await db.Employees
            .AsNoTracking()
            .Where(e => e.Id == employeeId)
            .Select(e => e.LocationId)
            .SingleOrDefaultAsync(ct);
}
