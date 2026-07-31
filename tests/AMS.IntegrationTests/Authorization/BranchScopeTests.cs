using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Organization.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Authorization;

/// <summary>
/// That a branch administrator sees their own branch and no one else's.
/// </summary>
/// <remarks>
/// Branch scope is applied explicitly per read rather than by a global query
/// filter, which means a new endpoint can simply forget it — and the symptom is
/// not an error but a list containing other branches' rows, which reads as
/// working software. These tests are the check that the call is actually there.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class BranchScopeTests(AmsApiFactory factory)
{
    private sealed record AssetListItem(int Id, string AssetNumber, string AssetName, string? LocationName);

    private sealed record AssetListPage(IReadOnlyCollection<AssetListItem> Items, int TotalCount);

    private sealed record DashboardSummary(int TotalAssets);

    [Fact]
    public async Task AssetList_ForABranchScopedUser_ExcludesOtherBranchesAssets()
    {
        (int mine, int theirs) = await ArrangeTwoBranchesAsync("SCOPE-A");

        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "scope-branch-admin",
            [TestRoles.BranchAdmin],
            branchIds: [mine]);

        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/api/assets?take=200", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        AssetListPage? page = await response.Content.ReadFromJsonAsync<AssetListPage>();

        page.ShouldNotBeNull();
        page.Items.ShouldContain(item => item.AssetNumber == "SCOPE-A-MINE");
        page.Items.ShouldNotContain(item => item.AssetNumber == "SCOPE-A-THEIRS");
    }

    [Fact]
    public async Task AssetList_ForAnAllBranchesUser_IncludesEveryBranch()
    {
        await ArrangeTwoBranchesAsync("SCOPE-B");

        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/api/assets?take=200", UriKind.Relative));

        AssetListPage? page = await response.Content.ReadFromJsonAsync<AssetListPage>();

        page.ShouldNotBeNull();

        // The same two assets, both visible. This is the pair that proves the
        // filtering above is scope and not an unrelated exclusion.
        page.Items.ShouldContain(item => item.AssetNumber == "SCOPE-B-MINE");
        page.Items.ShouldContain(item => item.AssetNumber == "SCOPE-B-THEIRS");
    }

    [Fact]
    public async Task AllocationRequest_ForAnAssetInAnotherBranch_ReadsAsNotFound()
    {
        (int mine, _) = await ArrangeTwoBranchesAsync("SCOPE-C");

        int foreignAssetId = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .Where(asset => asset.AssetNumber == "SCOPE-C-THEIRS")
                .Select(asset => asset.Id)
                .FirstAsync());

        int employeeId = await factory.WithDbAsync(async db =>
            await db.Set<Employee>().Select(employee => employee.Id).FirstAsync());

        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "scope-cross-branch",
            [TestRoles.BranchAdmin],
            branchIds: [mine]);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            new Uri("/api/allocations/requests", UriKind.Relative),
            new { assetId = foreignAssetId, employeeId, expectedReturnDate = (DateOnly?)null });

        // NotFound, not Forbidden. Whether an asset exists at a branch the
        // caller cannot see is itself information, so the two answers are
        // deliberately the same.
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dashboard_CountsOnlyTheCallersBranches()
    {
        (int mine, _) = await ArrangeTwoBranchesAsync("SCOPE-D");

        using HttpClient scoped = await TestUsers.CreateAndSignInAsync(
            factory,
            "scope-dashboard",
            [TestRoles.BranchAdmin],
            branchIds: [mine]);

        using HttpClient admin = await factory.CreateAdminClientAsync();

        DashboardSummary? scopedSummary = await (await scoped.GetAsync(
            new Uri("/api/reports/dashboard", UriKind.Relative)))
            .Content.ReadFromJsonAsync<DashboardSummary>();

        DashboardSummary? allSummary = await (await admin.GetAsync(
            new Uri("/api/reports/dashboard", UriKind.Relative)))
            .Content.ReadFromJsonAsync<DashboardSummary>();

        scopedSummary.ShouldNotBeNull();
        allSummary.ShouldNotBeNull();

        // A branch administrator whose dashboard tile says 214 while their own
        // register shows 30 will act on the wrong number.
        scopedSummary.TotalAssets.ShouldBeLessThan(allSummary.TotalAssets);
    }

    [Fact]
    public async Task AssetList_ForAUserScopedToNoBranches_ReturnsNothing()
    {
        await ArrangeTwoBranchesAsync("SCOPE-E");

        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "scope-no-branches",
            [TestRoles.BranchAdmin]);

        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/api/assets?take=200", UriKind.Relative));

        AssetListPage? page = await response.Content.ReadFromJsonAsync<AssetListPage>();

        page.ShouldNotBeNull();

        // Empty reach means empty results, never everything. This is the
        // direction the failure has to go in: an empty IN clause that matched
        // all rows would hand a user with no branches the whole organisation.
        page.Items.ShouldNotContain(item => item.AssetNumber.StartsWith("SCOPE-E", StringComparison.Ordinal));
    }

    /// <summary>Creates one asset in each of two branches, prefixed for this test.</summary>
    private async Task<(int Mine, int Theirs)> ArrangeTwoBranchesAsync(string prefix) =>
        await factory.WithDbAsync(async db =>
        {
            List<int> branchIds = await db.Set<Location>()
                .OrderBy(location => location.Id)
                .Select(location => location.Id)
                .Take(2)
                .ToListAsync();

            int categoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync();
            int statusId = await db.Set<AssetStatus>()
                .Where(row => row.StatusName == "In Stock")
                .Select(row => row.Id)
                .FirstAsync();

            foreach ((int branchId, string suffix) in new[]
            {
                (branchIds[0], "MINE"),
                (branchIds[1], "THEIRS"),
            })
            {
                string number = $"{prefix}-{suffix}";

                if (await db.Set<Asset>().AnyAsync(asset => asset.AssetNumber == number))
                {
                    continue;
                }

                db.Add(new Asset
                {
                    AssetNumber = number,
                    AssetName = $"Scope fixture {number}",
                    AssetCategoryId = categoryId,
                    AssetStatusId = statusId,
                    CurrentLocationId = branchId,
                });
            }

            await db.SaveChangesAsync();

            return (branchIds[0], branchIds[1]);
        });
}
