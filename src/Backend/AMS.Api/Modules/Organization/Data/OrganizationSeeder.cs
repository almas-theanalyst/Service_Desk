using AMS.Api.Common.Abstractions;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Organization.Data;

/// <summary>
/// Branches, departments, vendors and people.
/// </summary>
/// <remarks>
/// Runs first: almost every other module's foreign keys point here, so nothing
/// else can seed until locations and employees exist.
/// </remarks>
internal sealed class OrganizationSeeder : IModuleSeeder
{
    public int Order => 10;

    public async Task SeedAsync(AmsDbContext db, bool includeSampleData, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        if (!includeSampleData || await db.Set<Location>().AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        Location head = new() { LocationCode = "HO", LocationName = "Head Office", IsHeadOffice = true };
        Location chennai = new() { LocationCode = "CHN", LocationName = "Chennai Branch" };
        Location pune = new() { LocationCode = "PNQ", LocationName = "Pune Branch" };
        Location delhi = new() { LocationCode = "DEL", LocationName = "Delhi Branch" };
        db.AddRange(head, chennai, pune, delhi);

        Department it = new() { DepartmentName = "Information Technology" };
        Department finance = new() { DepartmentName = "Finance" };
        Department humanResources = new() { DepartmentName = "Human Resources" };
        Department operations = new() { DepartmentName = "Operations" };
        Department admin = new() { DepartmentName = "Admin", IsActive = false };
        db.AddRange(it, finance, humanResources, operations, admin);

        db.AddRange(
            new Vendor { VendorName = "Dell India", ContactPerson = "Ravi Menon", Phone = "+91 98400 11223" },
            new Vendor { VendorName = "HP Enterprise", ContactPerson = "Sunita Rao", Phone = "+91 98111 44556" },
            new Vendor { VendorName = "Redington", ContactPerson = "Imran Khan", Phone = "+91 99620 77889" },
            new Vendor { VendorName = "Microsoft", ContactPerson = "Partner Desk", Phone = "1800 111 100" });

        db.AddRange(
            new Application { ApplicationName = "ERP" },
            new Application { ApplicationName = "DMS" },
            new Application { ApplicationName = "Email" },
            new Application { ApplicationName = "VPN" },
            new Application { ApplicationName = "SAP GUI" });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        db.AddRange(
            new Employee { EmployeeCode = "EMP-0141", FullName = "Arun Prakash", DepartmentId = it.Id, LocationId = head.Id },
            new Employee { EmployeeCode = "EMP-0177", FullName = "Meera Iyer", DepartmentId = finance.Id, LocationId = chennai.Id },
            new Employee { EmployeeCode = "EMP-0189", FullName = "Sanjay Kulkarni", DepartmentId = operations.Id, LocationId = chennai.Id },
            new Employee { EmployeeCode = "EMP-0204", FullName = "Divya Nair", DepartmentId = it.Id, LocationId = delhi.Id },
            new Employee { EmployeeCode = "EMP-0218", FullName = "Rahul Verma", DepartmentId = admin.Id, LocationId = pune.Id },
            new Employee { EmployeeCode = "EMP-0223", FullName = "Kavitha Raman", DepartmentId = finance.Id, LocationId = head.Id });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
