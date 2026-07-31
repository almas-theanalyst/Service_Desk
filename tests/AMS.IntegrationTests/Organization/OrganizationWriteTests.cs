using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Organization.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Organization;

/// <summary>Master-data writes, employee administration and application access.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class OrganizationWriteTests(AmsApiFactory factory)
{
    private sealed record CreatedLookup(int Id, string Name);

    private sealed record CreatedEmployee(int Id, string EmployeeCode, string FullName);

    private sealed record GrantRow(
        int Id,
        int EmployeeId,
        string EmployeeName,
        string ApplicationName,
        string? ApplicationLoginId,
        DateTime GrantedOnUtc,
        DateTime? RevokedOnUtc,
        bool IsActive);

    // ---------- locations ----------

    [Fact]
    public async Task CreateLocation_Succeeds_AndAppearsInTheList()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/locations"),
            new { locationCode = "OW-A", locationName = "Org Write Branch A", isHeadOffice = false });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        string list = await (await client.GetAsync(Url("/api/organization/locations"))).Content.ReadAsStringAsync();

        list.ShouldContain("Org Write Branch A");
    }

    [Fact]
    public async Task CreateLocation_WithADuplicateCode_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await client.PostAsJsonAsync(
            Url("/api/organization/locations"),
            new { locationCode = "OW-DUP", locationName = "First", isHeadOffice = false });

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/organization/locations"),
            new { locationCode = "OW-DUP", locationName = "Second", isHeadOffice = false });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateLocation_AsASecondHeadOffice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        // One head office already exists from the seed. Two makes "hand over to
        // HO" ambiguous, and the ambiguity ships assets to the wrong site.
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/locations"),
            new { locationCode = "OW-HO2", locationName = "Second head office", isHeadOffice = true });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateLocation_WithoutACode_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/locations"),
            new { locationCode = "  ", locationName = "Nameless", isHeadOffice = false });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateLocation_ForAnUnknownBranch_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url("/api/organization/locations/999999"),
            new { locationCode = "OW-X", locationName = "Nowhere", isHeadOffice = false });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateLocation_WithoutTheEditCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "ow-technician", [TestRoles.Technician], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/locations"),
            new { locationCode = "OW-NO", locationName = "Refused", isHeadOffice = false });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- departments ----------

    [Fact]
    public async Task ToggleDepartment_FlipsItsActiveFlagBothWays()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedLookup created = await CreateDepartmentAsync(client, "OW Toggling");

        await client.PostAsJsonAsync(Url($"/api/organization/departments/{created.Id}/toggle"), new { });

        bool afterFirst = await ActiveAsync(created.Id);
        afterFirst.ShouldBeFalse();

        await client.PostAsJsonAsync(Url($"/api/organization/departments/{created.Id}/toggle"), new { });

        // Deactivation rather than deletion, so employees pointing at it are
        // never orphaned — and it has to come back.
        (await ActiveAsync(created.Id)).ShouldBeTrue();
    }

    [Fact]
    public async Task CreateDepartment_WithADuplicateName_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CreateDepartmentAsync(client, "OW Duplicated Department");

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/organization/departments"),
            new { departmentName = "OW Duplicated Department" });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ToggleDepartment_ForAnUnknownDepartment_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/departments/999999/toggle"), new { });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- vendors ----------

    [Fact]
    public async Task CreateAndUpdateVendor_Succeeds()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage created = await client.PostAsJsonAsync(
            Url("/api/organization/vendors"),
            new { vendorName = "OW Supplies", contactPerson = "A Person", phone = "+91 1", email = (string?)null });

        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        CreatedLookup? vendor = await created.Content.ReadFromJsonAsync<CreatedLookup>();

        using HttpResponseMessage updated = await client.PutAsJsonAsync(
            Url($"/api/organization/vendors/{vendor!.Id}"),
            new { vendorName = "OW Supplies Ltd", contactPerson = "Another", phone = "+91 2", email = "a@b.c" });

        updated.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task UpdateVendor_ToAnExistingName_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await client.PostAsJsonAsync(
            Url("/api/organization/vendors"),
            new { vendorName = "OW Vendor One", contactPerson = (string?)null, phone = (string?)null, email = (string?)null });

        CreatedLookup? second = await (await client.PostAsJsonAsync(
            Url("/api/organization/vendors"),
            new { vendorName = "OW Vendor Two", contactPerson = (string?)null, phone = (string?)null, email = (string?)null }))
            .Content.ReadFromJsonAsync<CreatedLookup>();

        using HttpResponseMessage clash = await client.PutAsJsonAsync(
            Url($"/api/organization/vendors/{second!.Id}"),
            new { vendorName = "OW Vendor One", contactPerson = (string?)null, phone = (string?)null, email = (string?)null });

        clash.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    // ---------- employees ----------

    [Fact]
    public async Task CreateEmployee_Succeeds()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-001", "Org Write Person");

        employee.EmployeeCode.ShouldBe("OW-EMP-001");
    }

    [Fact]
    public async Task CreateEmployee_WithADuplicateCode_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CreateEmployeeAsync(client, "OW-EMP-DUP", "First Person");

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/organization/employees"),
            NewEmployee("OW-EMP-DUP", "Second Person", await FirstBranchAsync()));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateEmployee_IntoAnUnreachableBranch_IsRefused()
    {
        List<int> branches = await BranchIdsAsync();

        using HttpClient scoped = await TestUsers.CreateAndSignInAsync(
            factory, "ow-scoped-admin", [TestRoles.BranchAdmin], branchIds: [branches[0]]);

        using HttpResponseMessage response = await scoped.PostAsJsonAsync(
            Url("/api/organization/employees"),
            NewEmployee("OW-EMP-FOREIGN", "Elsewhere Person", branches[1]));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateEmployee_ToReportToThemselves_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-SELF", "Self Manager");

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/organization/employees/{employee.Id}"),
            NewEmployee("OW-EMP-SELF", "Self Manager", await FirstBranchAsync(), managerId: employee.Id));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateEmployee_WithAnUnknownManager_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-BADMGR", "Bad Manager Ref");

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/organization/employees/{employee.Id}"),
            NewEmployee("OW-EMP-BADMGR", "Bad Manager Ref", await FirstBranchAsync(), managerId: 999999));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeactivateEmployee_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-LEAVER", "Departing Person");

        (await client.PostAsJsonAsync(Url($"/api/organization/employees/{employee.Id}/deactivate"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.PostAsJsonAsync(Url($"/api/organization/employees/{employee.Id}/deactivate"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    // ---------- application access ----------

    [Fact]
    public async Task Grant_ThenRevoke_KeepsTheRowForTheAuditTrail()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-ACCESS", "Access Person");
        int applicationId = await ApplicationIdAsync("ERP");

        using HttpResponseMessage granted = await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = employee.Id, applicationId, applicationLoginId = "access.person" });

        granted.StatusCode.ShouldBe(HttpStatusCode.Created);

        GrantRow grant = await FindGrantAsync(client, employee.Id);

        (await client.PostAsJsonAsync(Url($"/api/organization/app-access/{grant.Id}/revoke"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Revoked, not deleted. "What did this person have" is the question
        // offboarding asks, and a deleted row cannot answer it.
        GrantRow after = await FindGrantAsync(client, employee.Id);

        after.IsActive.ShouldBeFalse();
        after.RevokedOnUtc.ShouldNotBeNull();
    }

    [Fact]
    public async Task Grant_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-DOUBLE", "Double Grant");
        int applicationId = await ApplicationIdAsync("VPN");

        await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = employee.Id, applicationId, applicationLoginId = "double" });

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = employee.Id, applicationId, applicationLoginId = "double" });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Grant_AfterRevoking_IsAllowedAgain()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-REGRANT", "Regrant Person");
        int applicationId = await ApplicationIdAsync("DMS");

        await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = employee.Id, applicationId, applicationLoginId = "regrant" });

        GrantRow grant = await FindGrantAsync(client, employee.Id);

        await client.PostAsJsonAsync(Url($"/api/organization/app-access/{grant.Id}/revoke"), new { });

        // The unique index is filtered on RevokedOnUtc, so history can hold as
        // many rows as somebody has joined and left.
        using HttpResponseMessage regrant = await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = employee.Id, applicationId, applicationLoginId = "regrant" });

        regrant.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Revoke_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-REVTWICE", "Revoke Twice");
        int applicationId = await ApplicationIdAsync("Email");

        await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = employee.Id, applicationId, applicationLoginId = "twice" });

        GrantRow grant = await FindGrantAsync(client, employee.Id);

        await client.PostAsJsonAsync(Url($"/api/organization/app-access/{grant.Id}/revoke"), new { });

        (await client.PostAsJsonAsync(Url($"/api/organization/app-access/{grant.Id}/revoke"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Grant_ForAnUnknownApplication_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedEmployee employee = await CreateEmployeeAsync(client, "OW-EMP-NOAPP", "No App");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = employee.Id, applicationId = 999999, applicationLoginId = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Grant_WithoutTheManageCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "ow-access-employee", [TestRoles.Employee], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/app-access"),
            new { employeeId = 1, applicationId = 1, applicationLoginId = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- helpers ----------

    private static object NewEmployee(string code, string name, int? locationId, int? managerId = null) => new
    {
        employeeCode = code,
        fullName = name,
        email = (string?)null,
        phone = (string?)null,
        departmentId = (int?)null,
        locationId,
        reportingManagerId = managerId,
        rowVersion = (byte[]?)null,
    };

    private async Task<CreatedEmployee> CreateEmployeeAsync(HttpClient client, string code, string name)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/employees"),
            NewEmployee(code, name, await FirstBranchAsync()));

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CreatedEmployee>())!;
    }

    private static async Task<CreatedLookup> CreateDepartmentAsync(HttpClient client, string name)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/organization/departments"),
            new { departmentName = name });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CreatedLookup>())!;
    }

    private static async Task<GrantRow> FindGrantAsync(HttpClient client, int employeeId)
    {
        using HttpResponseMessage response = await client.GetAsync(
            Url($"/api/organization/app-access?employeeId={employeeId}"));

        IReadOnlyCollection<GrantRow>? rows =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<GrantRow>>();

        return rows!.OrderByDescending(row => row.Id).First();
    }

    private async Task<bool> ActiveAsync(int departmentId) =>
        await factory.WithDbAsync(async db =>
            await db.Set<Department>()
                .AsNoTracking()
                .Where(department => department.Id == departmentId)
                .Select(department => department.IsActive)
                .FirstAsync());

    private async Task<int> ApplicationIdAsync(string name) =>
        await factory.WithDbAsync(async db =>
            await db.Set<Application>()
                .Where(application => application.ApplicationName == name)
                .Select(application => application.Id)
                .FirstAsync());

    private async Task<int> FirstBranchAsync() => (await BranchIdsAsync())[0];

    private async Task<List<int>> BranchIdsAsync() =>
        await factory.WithDbAsync(async db =>
            await db.Set<Location>()
                .OrderBy(location => location.Id)
                .Select(location => location.Id)
                .Take(2)
                .ToListAsync());

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
