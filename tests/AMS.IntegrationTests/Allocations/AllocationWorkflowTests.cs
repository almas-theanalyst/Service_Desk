using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Allocations;

/// <summary>
/// The transactional core: request, approve, return, receive.
/// </summary>
/// <remarks>
/// Every one of these writes several tables at once, so the assertions check the
/// asset as well as the allocation. A test that only checks the response body
/// would pass on an approval that recorded itself and forgot to move the asset,
/// which is the failure this module is built to prevent.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AllocationWorkflowTests(AmsApiFactory factory)
{
    [Fact]
    public async Task Approve_MovesTheAssetAndWritesTheTimelineInOneTransaction()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int employeeId) = await ArrangeSpareAssetAsync("ALLOC-APPROVE");

        int approvalId = await RequestAsync(client, assetId, employeeId);

        using HttpResponseMessage approve = await client.PostAsJsonAsync(
            Url($"/api/allocations/requests/{approvalId}/approve"),
            new { });

        approve.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The asset actually moved — holder set and status flipped — and the
        // timeline recorded why. All three, or the transaction was not one.
        await factory.WithDbAsync(async db =>
        {
            // Projected rather than dereferencing the navigation: without an
            // Include it is null, and "!" would only hide that.
            var asset = await db.Set<Asset>()
                .AsNoTracking()
                .Where(row => row.Id == assetId)
                .Select(row => new { row.CurrentEmployeeId, StatusName = row.AssetStatus!.StatusName })
                .FirstAsync();

            asset.CurrentEmployeeId.ShouldBe(employeeId);
            asset.StatusName.ShouldBe("Allocated");

            List<AssetEvent> events = await db.Set<AssetEvent>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId)
                .ToListAsync();

            events.ShouldContain(row => row.EventType == "Allocated");
            events.ShouldContain(row => row.EventType == "StatusChanged");

            // The snapshot is what keeps the timeline readable after a rename.
            events.First(row => row.EventType == "Allocated").EmployeeNameSnapshot.ShouldNotBeNull();

            return true;
        });
    }

    [Fact]
    public async Task Request_ForAnAlreadyAllocatedAsset_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int employeeId) = await ArrangeSpareAssetAsync("ALLOC-TWICE");

        int approvalId = await RequestAsync(client, assetId, employeeId);

        using HttpResponseMessage approve = await client.PostAsJsonAsync(
            Url($"/api/allocations/requests/{approvalId}/approve"),
            new { });

        approve.EnsureSuccessStatusCode();

        // Now it is held. A second request must be refused up front rather than
        // becoming an approval that cannot be approved.
        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/allocations/requests"),
            new { assetId, employeeId, expectedReturnDate = (DateOnly?)null });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Approve_Twice_ReturnsConflictRatherThanAllocatingAgain()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int employeeId) = await ArrangeSpareAssetAsync("ALLOC-DOUBLE-APPROVE");

        int approvalId = await RequestAsync(client, assetId, employeeId);

        using HttpResponseMessage first = await client.PostAsJsonAsync(
            Url($"/api/allocations/requests/{approvalId}/approve"),
            new { });

        first.EnsureSuccessStatusCode();

        // The double-click case. The filtered unique index is what makes this
        // safe; the endpoint turns the violation into a readable conflict.
        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url($"/api/allocations/requests/{approvalId}/approve"),
            new { });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Approve_ForAnUnknownRequest_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/allocations/requests/999999/approve"),
            new { });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Reject_WithoutRemarks_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int employeeId) = await ArrangeSpareAssetAsync("ALLOC-REJECT-BLANK");

        int approvalId = await RequestAsync(client, assetId, employeeId);

        // A rejection with no reason is a support call in waiting.
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/allocations/requests/{approvalId}/reject"),
            new { remarks = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Reject_WithRemarks_Succeeds_AndTheAssetStaysFree()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int employeeId) = await ArrangeSpareAssetAsync("ALLOC-REJECT");

        int approvalId = await RequestAsync(client, assetId, employeeId);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/allocations/requests/{approvalId}/reject"),
            new { remarks = "Machine is reserved for the new joiner." });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>().AsNoTracking().FirstAsync(row => row.Id == assetId);

            asset.CurrentEmployeeId.ShouldBeNull();

            return true;
        });
    }

    [Fact]
    public async Task ReceiveReturn_ClosesTheAllocationAndReturnsTheAssetToStock()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int employeeId) = await ArrangeSpareAssetAsync("ALLOC-RETURN");

        int approvalId = await RequestAsync(client, assetId, employeeId);

        using HttpResponseMessage approve = await client.PostAsJsonAsync(
            Url($"/api/allocations/requests/{approvalId}/approve"),
            new { });

        approve.EnsureSuccessStatusCode();

        int allocationId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Allocations.Domain.AssetAllocation>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId && row.ReturnedOnUtc == null)
                .Select(row => row.Id)
                .FirstAsync());

        using HttpResponseMessage receive = await client.PostAsJsonAsync(
            Url($"/api/allocations/{allocationId}/receive-return"),
            new { });

        receive.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await factory.WithDbAsync(async db =>
        {
            var asset = await db.Set<Asset>()
                .AsNoTracking()
                .Where(row => row.Id == assetId)
                .Select(row => new { row.CurrentEmployeeId, StatusName = row.AssetStatus!.StatusName })
                .FirstAsync();

            asset.CurrentEmployeeId.ShouldBeNull();
            asset.StatusName.ShouldBe("In Stock");

            return true;
        });
    }

    [Fact]
    public async Task ReceiveReturn_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int employeeId) = await ArrangeSpareAssetAsync("ALLOC-RETURN-TWICE");

        int approvalId = await RequestAsync(client, assetId, employeeId);
        await client.PostAsJsonAsync(Url($"/api/allocations/requests/{approvalId}/approve"), new { });

        int allocationId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Allocations.Domain.AssetAllocation>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId)
                .Select(row => row.Id)
                .FirstAsync());

        await client.PostAsJsonAsync(Url($"/api/allocations/{allocationId}/receive-return"), new { });

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url($"/api/allocations/{allocationId}/receive-return"),
            new { });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PendingQueue_IsRefusedToSomeoneWithoutTheApproveCapability()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "alloc-technician",
            [TestRoles.Technician],
            allBranches: true);

        using HttpResponseMessage response = await client.GetAsync(
            Url("/api/allocations/pending"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    /// <summary>Creates an unallocated asset and returns it with an employee to issue it to.</summary>
    private async Task<(int AssetId, int EmployeeId)> ArrangeSpareAssetAsync(string assetNumber) =>
        await factory.WithDbAsync(async db =>
        {
            int categoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync();
            int statusId = await db.Set<AssetStatus>()
                .Where(row => row.StatusName == "In Stock")
                .Select(row => row.Id)
                .FirstAsync();
            int locationId = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .Select(row => row.Id)
                .FirstAsync();
            int employeeId = await db.Set<AMS.Api.Modules.Organization.Domain.Employee>()
                .Select(row => row.Id)
                .FirstAsync();

            // Its own asset, with a unique number. The suite shares a database,
            // so a test that allocated a seeded asset would break whichever
            // other test happened to run after it.
            Asset asset = new()
            {
                AssetNumber = assetNumber,
                AssetName = $"Fixture {assetNumber}",
                AssetCategoryId = categoryId,
                AssetStatusId = statusId,
                CurrentLocationId = locationId,
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return (asset.Id, employeeId);
        });

    /// <summary>
    /// Raises a request and returns its id.
    /// </summary>
    /// <remarks>
    /// Resolved by asset rather than by taking the first row of the pending
    /// queue: the suite shares a database, so that queue holds every other
    /// test's requests too, and "the first one" is whichever test happened to
    /// run before this one.
    /// </remarks>
    private async Task<int> RequestAsync(HttpClient client, int assetId, int employeeId)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/allocations/requests"),
            new { assetId, employeeId, expectedReturnDate = (DateOnly?)null });

        response.EnsureSuccessStatusCode();

        return await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Allocations.Domain.AssetAllocationApproval>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId)
                .OrderByDescending(row => row.Id)
                .Select(row => row.Id)
                .FirstAsync());
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
