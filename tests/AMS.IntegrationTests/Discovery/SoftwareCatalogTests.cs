using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Discovery.Domain;
using AMS.Api.Modules.Organization.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Discovery;

/// <summary>
/// The licence register, and the compliance figure measured against it.
/// </summary>
/// <remarks>
/// The catalogue is what was bought; the agents report what is installed. These
/// tests keep the two apart deliberately — a compliance report assembled from
/// one table can only ever agree with itself.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class SoftwareCatalogTests(AmsApiFactory factory)
{
    private sealed record CatalogRow(
        int Id,
        string SoftwareName,
        string? Publisher,
        int? LicensedSeats,
        int? ContractId,
        bool IsBlacklisted,
        bool IsActive,
        int InstalledCount);

    private sealed record ComplianceRow(
        int? SoftwareCatalogId,
        string SoftwareName,
        string? Publisher,
        int? LicensedSeats,
        int InstalledCount,
        int? SeatsRemaining,
        bool IsBlacklisted,
        bool IsUnlicensed);

    [Fact]
    public async Task Create_ThenList_ReturnsTheEntryWithItsInstallCount()
    {
        using HttpClient admin = await SignInAsync("catalog-create");

        int assetId = await ArrangeAssetAsync("CATALOG-ASSET-01");
        await ArrangeInstallAsync(assetId, "Fixture Designer Suite");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry("Fixture Designer Suite", licensedSeats: 5));

        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        using HttpResponseMessage list = await admin.GetAsync(Url("/api/software-catalog"));

        list.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<CatalogRow>? rows =
            await list.Content.ReadFromJsonAsync<IReadOnlyCollection<CatalogRow>>();

        rows.ShouldNotBeNull();

        CatalogRow row = rows.Single(entry => entry.SoftwareName == "Fixture Designer Suite");

        row.LicensedSeats.ShouldBe(5);

        // The count comes from the agents' table joined by name, with no foreign
        // key: a title can be installed long before anybody catalogues it.
        row.InstalledCount.ShouldBe(1);
    }

    [Fact]
    public async Task Create_WithADuplicateName_ReturnsConflict()
    {
        using HttpClient admin = await SignInAsync("catalog-duplicate");

        using HttpResponseMessage first = await admin.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry("Fixture Duplicate Title"));

        first.EnsureSuccessStatusCode();

        using HttpResponseMessage second = await admin.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry("Fixture Duplicate Title"));

        // The unique index is the arbiter, not a prior SELECT: two
        // administrators cataloguing the same title at once both pass a
        // check-then-insert, and only one passes the index.
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("   ", 1)]
    [InlineData("Fixture Negative Seats", -1)]
    public async Task Create_WithInvalidInput_ReturnsBadRequest(string name, int seats)
    {
        using HttpClient admin = await SignInAsync("catalog-invalid");

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry(name, licensedSeats: seats));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_ChangesSeatsAndBlacklistFlag()
    {
        using HttpClient admin = await SignInAsync("catalog-update");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry("Fixture Update Title", licensedSeats: 10));

        CatalogRow? row = await created.Content.ReadFromJsonAsync<CatalogRow>();

        row.ShouldNotBeNull();

        using HttpResponseMessage updated = await admin.PutAsJsonAsync(
            Url($"/api/software-catalog/{row.Id}"),
            NewEntry("Fixture Update Title", licensedSeats: 25, blacklisted: true));

        updated.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await factory.WithDbAsync(async db =>
        {
            SoftwareCatalog entry = await db.Set<SoftwareCatalog>()
                .AsNoTracking()
                .FirstAsync(candidate => candidate.Id == row.Id);

            entry.LicensedSeats.ShouldBe(25);
            entry.IsBlacklisted.ShouldBeTrue();

            return true;
        });
    }

    [Fact]
    public async Task Update_ThatDoesNotExist_ReturnsNotFound()
    {
        using HttpClient admin = await SignInAsync("catalog-update-missing");

        using HttpResponseMessage response = await admin.PutAsJsonAsync(
            Url("/api/software-catalog/876543"),
            NewEntry("Fixture Missing Title"));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_DeactivatesRatherThanRemoves()
    {
        using HttpClient admin = await SignInAsync("catalog-deactivate");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry("Fixture Retired Title"));

        CatalogRow? row = await created.Content.ReadFromJsonAsync<CatalogRow>();

        row.ShouldNotBeNull();

        using HttpResponseMessage deleted = await admin.DeleteAsync(Url($"/api/software-catalog/{row.Id}"));

        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // A licence held last year is part of the answer to "were we compliant
        // in March". Deleting the row removes the evidence, not the obligation.
        bool stillThere = await factory.WithDbAsync(async db => await db.Set<SoftwareCatalog>()
            .AnyAsync(entry => entry.Id == row.Id && !entry.IsActive));

        stillThere.ShouldBeTrue();

        using HttpResponseMessage active = await admin.GetAsync(Url("/api/software-catalog"));

        IReadOnlyCollection<CatalogRow>? visible =
            await active.Content.ReadFromJsonAsync<IReadOnlyCollection<CatalogRow>>();

        visible.ShouldNotBeNull();
        visible.ShouldNotContain(entry => entry.Id == row.Id);

        using HttpResponseMessage all = await admin.GetAsync(
            Url("/api/software-catalog?includeInactive=true"));

        IReadOnlyCollection<CatalogRow>? every =
            await all.Content.ReadFromJsonAsync<IReadOnlyCollection<CatalogRow>>();

        every.ShouldNotBeNull();
        every.ShouldContain(entry => entry.Id == row.Id);
    }

    [Fact]
    public async Task Create_WithoutDeviceManage_IsForbidden()
    {
        using HttpClient viewer = await SignInAsync(
            "catalog-viewer",
            denied: [AMS.Api.Common.Auth.Capabilities.DeviceManage]);

        using HttpResponseMessage response = await viewer.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry("Fixture Forbidden Title"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Compliance_ReportsOverInstallationAgainstLicensedSeats()
    {
        using HttpClient admin = await SignInAsync("catalog-compliance");

        int firstAssetId = await ArrangeAssetAsync("COMPLIANCE-ASSET-01");
        int secondAssetId = await ArrangeAssetAsync("COMPLIANCE-ASSET-02");

        await ArrangeInstallAsync(firstAssetId, "Fixture Over-Installed Suite");
        await ArrangeInstallAsync(secondAssetId, "Fixture Over-Installed Suite");

        using HttpResponseMessage created = await admin.PostAsJsonAsync(
            Url("/api/software-catalog"),
            NewEntry("Fixture Over-Installed Suite", licensedSeats: 1));

        created.EnsureSuccessStatusCode();

        using HttpResponseMessage report = await admin.GetAsync(Url("/api/reports/software-compliance"));

        report.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<ComplianceRow>? rows =
            await report.Content.ReadFromJsonAsync<IReadOnlyCollection<ComplianceRow>>();

        rows.ShouldNotBeNull();

        ComplianceRow row = rows.Single(entry => entry.SoftwareName == "Fixture Over-Installed Suite");

        row.InstalledCount.ShouldBe(2);
        row.LicensedSeats.ShouldBe(1);

        // Negative remaining seats is the finding, not an error. Clamping it at
        // zero would hide exactly the number somebody has to buy.
        row.SeatsRemaining.ShouldBe(-1);
        row.IsUnlicensed.ShouldBeFalse();
    }

    [Fact]
    public async Task Compliance_IncludesTitlesNobodyCatalogued()
    {
        using HttpClient admin = await SignInAsync("catalog-uncatalogued");

        int assetId = await ArrangeAssetAsync("COMPLIANCE-ASSET-03");
        await ArrangeInstallAsync(assetId, "Fixture Uncatalogued Tool");

        using HttpResponseMessage report = await admin.GetAsync(Url("/api/reports/software-compliance"));

        IReadOnlyCollection<ComplianceRow>? rows =
            await report.Content.ReadFromJsonAsync<IReadOnlyCollection<ComplianceRow>>();

        rows.ShouldNotBeNull();

        ComplianceRow row = rows.Single(entry => entry.SoftwareName == "Fixture Uncatalogued Tool");

        // Reporting only on what somebody remembered to catalogue would make the
        // report agree with the licence register by construction.
        row.IsUnlicensed.ShouldBeTrue();
        row.SoftwareCatalogId.ShouldBeNull();
        row.InstalledCount.ShouldBe(1);
    }

    [Fact]
    public async Task Compliance_ExcludesUninstalledTitles()
    {
        using HttpClient admin = await SignInAsync("catalog-removed");

        int assetId = await ArrangeAssetAsync("COMPLIANCE-ASSET-04");
        await ArrangeInstallAsync(assetId, "Fixture Removed Tool", removed: true);

        using HttpResponseMessage report = await admin.GetAsync(Url("/api/reports/software-compliance"));

        IReadOnlyCollection<ComplianceRow>? rows =
            await report.Content.ReadFromJsonAsync<IReadOnlyCollection<ComplianceRow>>();

        rows.ShouldNotBeNull();
        rows.ShouldNotContain(entry => entry.SoftwareName == "Fixture Removed Tool");
    }

    private Task<HttpClient> SignInAsync(string username, IReadOnlyCollection<string>? denied = null) =>
        TestUsers.CreateAndSignInAsync(
            factory,
            username,
            [TestRoles.SuperAdmin],
            allBranches: true,
            denied: denied);

    private Task<int> ArrangeAssetAsync(string assetNumber) =>
        factory.WithDbAsync(async db =>
        {
            Asset? existing = await db.Set<Asset>()
                .FirstOrDefaultAsync(row => row.AssetNumber == assetNumber);

            if (existing is not null)
            {
                return existing.Id;
            }

            Asset asset = new()
            {
                AssetNumber = assetNumber,
                AssetName = $"Catalogue fixture {assetNumber}",
                AssetCategoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == "In Stock")
                    .Select(row => row.Id)
                    .FirstAsync(),
                CurrentLocationId = await db.Set<Location>().Select(row => row.Id).FirstAsync(),
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    private Task<int> ArrangeInstallAsync(int assetId, string softwareName, bool removed = false) =>
        factory.WithDbAsync(async db =>
        {
            DateTime seen = factory.UtcNow;

            db.Add(new AssetInstalledSoftware
            {
                AssetId = assetId,
                SoftwareName = softwareName,
                Version = "1.0",
                Publisher = "Fixture Publisher",
                FirstSeenOnUtc = seen,
                LastSeenOnUtc = seen,
                IsRemoved = removed,
            });

            return await db.SaveChangesAsync();
        });

    private static object NewEntry(string name, int? licensedSeats = null, bool blacklisted = false) => new
    {
        softwareName = name,
        publisher = "Fixture Publisher",
        licensedSeats,
        contractId = (int?)null,
        isBlacklisted = blacklisted,
        isActive = true,
    };

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
