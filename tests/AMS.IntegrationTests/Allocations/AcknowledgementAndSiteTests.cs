using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Allocations.Domain;
using AMS.Api.Modules.Assets.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Allocations;

/// <summary>Consent forms, customer sites and installation mapping.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AcknowledgementAndSiteTests(AmsApiFactory factory)
{
    private sealed record SiteRow(int Id, string SiteName, string? City, bool IsActive, int InstalledAssetCount);

    private sealed record AcknowledgementRow(
        int Id,
        int AllocationId,
        string AssetNumber,
        string EmployeeName,
        string Status,
        DateTime? SignedOnUtc,
        DateTime? ManagerApprovedOnUtc);

    // ---------- acknowledgements ----------

    [Fact]
    public async Task FullFlow_GenerateSignApprove_ReachesCompleted()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int allocationId, string employeeCode) = await ArrangeAllocationAsync("ACK-FLOW");

        (await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        // Signed by the holder, through their own account.
        using HttpClient holder = await TestUsers.CreateAndSignInAsync(
            factory, $"ack-holder-{allocationId}", [TestRoles.Employee],
            allBranches: true, employeeCode: employeeCode);

        (await holder.PostAsJsonAsync(
            Url($"/api/allocations/{allocationId}/acknowledgement/sign"),
            new { signatureImagePath = "signatures/holder.png" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement/approve"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        AcknowledgementRow row = await FindAcknowledgementAsync(admin, allocationId);

        row.Status.ShouldBe("Completed");
        row.SignedOnUtc.ShouldNotBeNull();
        row.ManagerApprovedOnUtc.ShouldNotBeNull();
    }

    [Fact]
    public async Task Sign_BySomebodyOtherThanTheHolder_ReadsAsNotFound()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int allocationId, _) = await ArrangeAllocationAsync("ACK-WRONG-SIGNER");

        await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement"), new { });

        // A different employee entirely.
        using HttpClient impostor = await TestUsers.CreateAndSignInAsync(
            factory, $"ack-impostor-{allocationId}", [TestRoles.Employee],
            allBranches: true, employeeCode: "EMP-0189");

        using HttpResponseMessage response = await impostor.PostAsJsonAsync(
            Url($"/api/allocations/{allocationId}/acknowledgement/sign"),
            new { signatureImagePath = "signatures/impostor.png" });

        // Somebody else signing your undertaking is the exact failure this
        // document exists to prevent.
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sign_WithoutASignature_ReturnsBadRequest()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int allocationId, string employeeCode) = await ArrangeAllocationAsync("ACK-NO-SIGNATURE");

        await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement"), new { });

        using HttpClient holder = await TestUsers.CreateAndSignInAsync(
            factory, $"ack-blank-{allocationId}", [TestRoles.Employee],
            allBranches: true, employeeCode: employeeCode);

        using HttpResponseMessage response = await holder.PostAsJsonAsync(
            Url($"/api/allocations/{allocationId}/acknowledgement/sign"),
            new { signatureImagePath = "   " });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Approve_BeforeSigning_ReturnsConflict()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int allocationId, _) = await ArrangeAllocationAsync("ACK-EARLY-APPROVE");

        await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement"), new { });

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/allocations/{allocationId}/acknowledgement/approve"), new { });

        // An approval on an unsigned form is a manager attesting to something
        // nobody agreed to.
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Generate_Twice_ReturnsConflict()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int allocationId, _) = await ArrangeAllocationAsync("ACK-DOUBLE");

        await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement"), new { });

        (await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Approve_Twice_ReturnsConflict()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int allocationId, string employeeCode) = await ArrangeAllocationAsync("ACK-APPROVE-TWICE");

        await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement"), new { });

        using HttpClient holder = await TestUsers.CreateAndSignInAsync(
            factory, $"ack-twice-{allocationId}", [TestRoles.Employee],
            allBranches: true, employeeCode: employeeCode);

        await holder.PostAsJsonAsync(
            Url($"/api/allocations/{allocationId}/acknowledgement/sign"),
            new { signatureImagePath = "signatures/twice.png" });

        await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement/approve"), new { });

        (await admin.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/acknowledgement/approve"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Generate_ForAnUnknownAllocation_ReturnsNotFound()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (await admin.PostAsJsonAsync(Url("/api/allocations/999999/acknowledgement"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Generate_WithoutTheCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "ack-technician", [TestRoles.Technician], allBranches: true);

        (await client.PostAsJsonAsync(Url("/api/allocations/1/acknowledgement"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- customer sites ----------

    [Fact]
    public async Task CreateSite_ThenInstallAnAsset_RecordsItOnTheTimeline()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        SiteRow site = await CreateSiteAsync(admin, "Prestige Tech Park Tower B");
        int assetId = await ArrangeAssetAsync("SITE-INSTALL");

        using HttpResponseMessage mapped = await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = site.Id });

        mapped.StatusCode.ShouldBe(HttpStatusCode.Created);

        bool installed = await factory.WithDbAsync(async db =>
            await db.Set<AssetEvent>()
                .AnyAsync(entry => entry.AssetId == assetId && entry.EventType == "SiteInstalled"));

        installed.ShouldBeTrue();
    }

    [Fact]
    public async Task InstallingAnAssetTwice_ReturnsConflict()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        SiteRow first = await CreateSiteAsync(admin, "Phoenix Mall Elevators");
        SiteRow second = await CreateSiteAsync(admin, "Metro Depot Site 4");
        int assetId = await ArrangeAssetAsync("SITE-DOUBLE");

        await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = first.Id });

        // A second live mapping would make "where is that controller" have two
        // answers, which is the question the feature exists to answer.
        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = second.Id });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RemovingThenReinstalling_IsAllowed()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        SiteRow site = await CreateSiteAsync(admin, "Reinstall Site");
        int assetId = await ArrangeAssetAsync("SITE-REINSTALL");

        await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = site.Id });

        int mappingId = await factory.WithDbAsync(async db =>
            await db.Set<AssetSiteMapping>()
                .Where(mapping => mapping.AssetId == assetId && mapping.RemovedOnUtc == null)
                .Select(mapping => mapping.Id)
                .FirstAsync());

        (await admin.PostAsJsonAsync(Url($"/api/allocations/site-mappings/{mappingId}/remove"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The index is filtered on the removal date, so history holds as many
        // installs as the asset has had.
        (await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = site.Id }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task RemovingTwice_ReturnsConflict()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        SiteRow site = await CreateSiteAsync(admin, "Remove Twice Site");
        int assetId = await ArrangeAssetAsync("SITE-REMOVE-TWICE");

        await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = site.Id });

        int mappingId = await factory.WithDbAsync(async db =>
            await db.Set<AssetSiteMapping>()
                .Where(mapping => mapping.AssetId == assetId)
                .OrderByDescending(mapping => mapping.Id)
                .Select(mapping => mapping.Id)
                .FirstAsync());

        await admin.PostAsJsonAsync(Url($"/api/allocations/site-mappings/{mappingId}/remove"), new { });

        (await admin.PostAsJsonAsync(Url($"/api/allocations/site-mappings/{mappingId}/remove"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Install_ForAnUnknownSiteOrAsset_ReturnsNotFound()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        SiteRow site = await CreateSiteAsync(admin, "Lookup Site");
        int assetId = await ArrangeAssetAsync("SITE-LOOKUP");

        (await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId = 999999, customerSiteId = site.Id }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = 999999 }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(-91, 0)]
    [InlineData(91, 0)]
    [InlineData(0, -181)]
    [InlineData(0, 181)]
    public async Task CreateSite_WithCoordinatesOffTheGlobe_ReturnsBadRequest(decimal latitude, decimal longitude)
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url("/api/allocations/customer-sites"),
            new
            {
                siteName = $"Impossible {latitude} {longitude}",
                city = (string?)null,
                address = (string?)null,
                latitude,
                longitude,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SiteList_ReportsHowManyAssetsAreInstalled()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        SiteRow site = await CreateSiteAsync(admin, "Counted Site");
        int assetId = await ArrangeAssetAsync("SITE-COUNTED");

        await admin.PostAsJsonAsync(
            Url("/api/allocations/site-mappings"),
            new { assetId, customerSiteId = site.Id });

        IReadOnlyCollection<SiteRow>? sites = await (await admin.GetAsync(Url("/api/allocations/customer-sites")))
            .Content.ReadFromJsonAsync<IReadOnlyCollection<SiteRow>>();

        sites!.First(row => row.Id == site.Id).InstalledAssetCount.ShouldBe(1);
    }

    // ---------- overdue ----------

    [Fact]
    public async Task OverdueList_ContainsOnlyAllocationsPastTheirReturnDate()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int lateId, _) = await ArrangeAllocationAsync("OVERDUE-LATE", expectedDaysAgo: 5);
        (int fineId, _) = await ArrangeAllocationAsync("OVERDUE-FINE", expectedDaysAgo: -5);

        IReadOnlyCollection<OverdueRow>? rows = await (await admin.GetAsync(Url("/api/allocations/overdue")))
            .Content.ReadFromJsonAsync<IReadOnlyCollection<OverdueRow>>();

        rows.ShouldNotBeNull();
        rows.ShouldContain(row => row.Id == lateId);
        rows.ShouldNotContain(row => row.Id == fineId);
    }

    private sealed record OverdueRow(int Id, int AssetId, string AssetNumber, bool IsOverdue);

    // ---------- helpers ----------

    private static async Task<SiteRow> CreateSiteAsync(HttpClient client, string name)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/allocations/customer-sites"),
            new { siteName = name, city = "Bengaluru", address = (string?)null, latitude = 12.9716m, longitude = 77.5946m });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<SiteRow>())!;
    }

    private static async Task<AcknowledgementRow> FindAcknowledgementAsync(HttpClient client, int allocationId)
    {
        IReadOnlyCollection<AcknowledgementRow>? rows =
            await (await client.GetAsync(Url("/api/allocations/acknowledgements")))
                .Content.ReadFromJsonAsync<IReadOnlyCollection<AcknowledgementRow>>();

        return rows!.First(row => row.AllocationId == allocationId);
    }

    private async Task<int> ArrangeAssetAsync(string number) =>
        await factory.WithDbAsync(async db =>
        {
            Asset? existing = await db.Set<Asset>().FirstOrDefaultAsync(asset => asset.AssetNumber == number);

            if (existing is not null)
            {
                return existing.Id;
            }

            Asset asset = new()
            {
                AssetNumber = number,
                AssetName = $"Site fixture {number}",
                AssetCategoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == "In Stock").Select(row => row.Id).FirstAsync(),
                CurrentLocationId = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                    .Select(row => row.Id).FirstAsync(),
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    /// <summary>Creates an active allocation directly, with a chosen expected return date.</summary>
    private async Task<(int AllocationId, string EmployeeCode)> ArrangeAllocationAsync(
        string assetNumber,
        int? expectedDaysAgo = null)
    {
        int assetId = await ArrangeAssetAsync(assetNumber);

        return await factory.WithDbAsync(async db =>
        {
            // Its own employee per allocation. One login per employee is a
            // filtered unique index, so tests that each sign in as "the first
            // seeded employee" collide with each other rather than with the
            // behaviour they meant to exercise.
            string code = $"EMP-{assetNumber}";

            AMS.Api.Modules.Organization.Domain.Employee? employee = await db
                .Set<AMS.Api.Modules.Organization.Domain.Employee>()
                .FirstOrDefaultAsync(row => row.EmployeeCode == code);

            if (employee is null)
            {
                employee = new AMS.Api.Modules.Organization.Domain.Employee
                {
                    EmployeeCode = code,
                    FullName = $"Holder for {assetNumber}",
                    LocationId = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                        .Select(row => row.Id).FirstAsync(),
                };

                db.Add(employee);
                await db.SaveChangesAsync();
            }

            AssetAllocation allocation = new()
            {
                AssetId = assetId,
                EmployeeId = employee.Id,
                LocationId = employee.LocationId,
                AllocatedOnUtc = factory.UtcNow.AddDays(-30),
                ExpectedReturnDate = expectedDaysAgo is { } days
                    ? DateOnly.FromDateTime(factory.UtcNow).AddDays(-days)
                    : null,
            };

            db.Add(allocation);
            await db.SaveChangesAsync();

            return (allocation.Id, employee.EmployeeCode);
        });
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
