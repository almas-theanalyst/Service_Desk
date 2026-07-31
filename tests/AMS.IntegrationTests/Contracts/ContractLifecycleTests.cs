using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Contracts.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Contracts;

/// <summary>Contract editing, retirement and asset coverage; plus PV cycles.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class ContractLifecycleTests(AmsApiFactory factory)
{
    private sealed record ContractDetail(
        int Id,
        string ContractNumber,
        string ContractName,
        DateOnly EndDate,
        int RenewalCount,
        IReadOnlyCollection<CoveredAsset> CoveredAssets,
        byte[]? RowVersion);

    private sealed record CoveredAsset(int AssetId, string AssetNumber, string AssetName);

    private sealed record ContractListItem(int Id, string ContractNumber, int DaysToExpiry, int CoveredAssetCount);

    /// <summary>Stands in for an asset id that cannot exist.</summary>
    private static readonly int[] UnknownAssetIds = [999999];

    private sealed record CycleRow(
        int Id,
        string CycleName,
        DateOnly StartDate,
        DateOnly? EndDate,
        bool IsActive,
        DateTime? ClosedOnUtc,
        int VerifiedCount);

    // ---------- contract lifecycle ----------

    [Fact]
    public async Task Update_ChangesTheContractAndKeepsConcurrencySafe()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-UPDATE");

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/contracts/{contract.Id}"),
            NewUpdate("Renamed AMC", contract.EndDate, contract.RowVersion));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        ContractDetail after = await GetContractAsync(client, contract.Id);

        after.ContractName.ShouldBe("Renamed AMC");
    }

    [Fact]
    public async Task Update_WithAStaleRowVersion_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-STALE");

        await client.PutAsJsonAsync(
            Url($"/api/contracts/{contract.Id}"),
            NewUpdate("First writer", contract.EndDate, contract.RowVersion));

        using HttpResponseMessage second = await client.PutAsJsonAsync(
            Url($"/api/contracts/{contract.Id}"),
            NewUpdate("Second writer", contract.EndDate, contract.RowVersion));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Update_MovingTheEndDate_ClearsTheReminderLog()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-REMINDER-RESET");

        // Pretend the 30-day reminder already went out.
        await factory.WithDbAsync(async db =>
        {
            db.Add(new ContractReminderLog
            {
                ContractId = contract.Id,
                DaysBeforeExpiry = 30,
                SentOnDate = DateOnly.FromDateTime(factory.UtcNow),
            });

            return await db.SaveChangesAsync();
        });

        await client.PutAsJsonAsync(
            Url($"/api/contracts/{contract.Id}"),
            NewUpdate(contract.ContractName, contract.EndDate.AddYears(1), contract.RowVersion));

        int remaining = await factory.WithDbAsync(async db =>
            await db.Set<ContractReminderLog>().CountAsync(log => log.ContractId == contract.Id));

        // Extending by editing rather than renewing would otherwise guarantee
        // no further warnings for the new window — silently.
        remaining.ShouldBe(0);
    }

    [Fact]
    public async Task Delete_RetiresTheContractAndHidesItFromTheList()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-RETIRE");

        (await client.DeleteAsync(Url($"/api/contracts/{contract.Id}")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        IReadOnlyCollection<ContractListItem>? list = await (await client.GetAsync(Url("/api/contracts")))
            .Content.ReadFromJsonAsync<IReadOnlyCollection<ContractListItem>>();

        // Soft delete plus the global query filter. The row survives so an
        // asset's history can still name the contract that covered it.
        list!.ShouldNotContain(row => row.Id == contract.Id);
    }

    [Fact]
    public async Task Get_ForAnUnknownContract_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (await client.GetAsync(Url("/api/contracts/999999"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_WithEndBeforeStart_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-BACKWARDS");

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/contracts/{contract.Id}"),
            new
            {
                contractName = contract.ContractName,
                vendorId = (int?)null,
                startDate = new DateOnly(2026, 6, 1),
                endDate = new DateOnly(2026, 1, 1),
                contractValue = (decimal?)null,
                licensedSeats = (int?)null,
                autoRenew = false,
                remarks = (string?)null,
                rowVersion = contract.RowVersion,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    // ---------- asset coverage ----------

    [Fact]
    public async Task LinkAssets_CoversThemAndRecordsItOnEachTimeline()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-LINK");
        int assetId = await ArrangeAssetAsync("CT-LINK-ASSET");

        (await client.PostAsJsonAsync(
            Url($"/api/contracts/{contract.Id}/assets"),
            new { assetIds = new[] { assetId } }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        ContractDetail after = await GetContractAsync(client, contract.Id);

        after.CoveredAssets.ShouldContain(asset => asset.AssetId == assetId);

        bool onTimeline = await factory.WithDbAsync(async db =>
            await db.Set<AssetEvent>()
                .AnyAsync(entry => entry.AssetId == assetId && entry.EventType == "ContractLinked"));

        onTimeline.ShouldBeTrue();
    }

    [Fact]
    public async Task LinkAssets_Twice_IsAcceptedWithoutDuplicating()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-RELINK");
        int assetId = await ArrangeAssetAsync("CT-RELINK-ASSET");

        await client.PostAsJsonAsync(
            Url($"/api/contracts/{contract.Id}/assets"), new { assetIds = new[] { assetId } });

        // Same end state, so a bulk caller does not have to diff the list first.
        (await client.PostAsJsonAsync(
            Url($"/api/contracts/{contract.Id}/assets"), new { assetIds = new[] { assetId } }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        ContractDetail after = await GetContractAsync(client, contract.Id);

        after.CoveredAssets.Count(asset => asset.AssetId == assetId).ShouldBe(1);
    }

    [Fact]
    public async Task LinkAssets_WithAnUnknownAsset_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-BAD-ASSET");

        (await client.PostAsJsonAsync(
            Url($"/api/contracts/{contract.Id}/assets"), new { assetIds = UnknownAssetIds }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task LinkAssets_WithAnEmptyList_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-EMPTY-LINK");

        (await client.PostAsJsonAsync(
            Url($"/api/contracts/{contract.Id}/assets"), new { assetIds = Array.Empty<int>() }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unlink_RemovesCoverage_AndUnlinkingAgainIsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        ContractDetail contract = await CreateContractAsync(client, "CT-UNLINK");
        int assetId = await ArrangeAssetAsync("CT-UNLINK-ASSET");

        await client.PostAsJsonAsync(
            Url($"/api/contracts/{contract.Id}/assets"), new { assetIds = new[] { assetId } });

        (await client.DeleteAsync(Url($"/api/contracts/{contract.Id}/assets/{assetId}")))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.DeleteAsync(Url($"/api/contracts/{contract.Id}/assets/{assetId}")))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- verification cycles ----------

    [Fact]
    public async Task CreateCycle_ThenCloseIt_Succeeds()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CloseAnyOpenCycleAsync(client);

        CycleRow cycle = await CreateCycleAsync(client, "CT FY26 Cycle");

        cycle.IsActive.ShouldBeTrue();

        (await client.PostAsJsonAsync(Url($"/api/verification/cycles/{cycle.Id}/close"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task CreateCycle_WhileAnotherIsOpen_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CloseAnyOpenCycleAsync(client);
        await CreateCycleAsync(client, "CT Occupying Cycle");

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/verification/cycles"),
            new { cycleName = "CT Second Cycle", startDate = Today(), endDate = (DateOnly?)null });

        // Two open cycles split the captures across campaigns with neither
        // complete, and that is only discovered at the end.
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CloseCycle_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CloseAnyOpenCycleAsync(client);
        CycleRow cycle = await CreateCycleAsync(client, "CT Close Twice Cycle");

        await client.PostAsJsonAsync(Url($"/api/verification/cycles/{cycle.Id}/close"), new { });

        (await client.PostAsJsonAsync(Url($"/api/verification/cycles/{cycle.Id}/close"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CreateCycle_EndingBeforeItStarts_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/verification/cycles"),
            new
            {
                cycleName = "CT Backwards Cycle",
                startDate = new DateOnly(2026, 6, 1),
                endDate = new DateOnly(2026, 1, 1),
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateCycle_WithoutTheCycleCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "ct-technician", [TestRoles.Technician], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/verification/cycles"),
            new { cycleName = "CT Refused Cycle", startDate = Today(), endDate = (DateOnly?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CloseCycle_ForAnUnknownCycle_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (await client.PostAsJsonAsync(Url("/api/verification/cycles/999999/close"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- helpers ----------

    private DateOnly Today() => DateOnly.FromDateTime(factory.UtcNow);

    private static object NewUpdate(string name, DateOnly endDate, byte[]? rowVersion) => new
    {
        contractName = name,
        vendorId = (int?)null,
        startDate = new DateOnly(2026, 1, 1),
        endDate,
        contractValue = 100000m,
        licensedSeats = (int?)null,
        autoRenew = false,
        remarks = (string?)null,
        rowVersion,
    };

    private async Task<ContractDetail> CreateContractAsync(HttpClient client, string number)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/contracts"),
            new
            {
                contractNumber = number,
                contractName = $"Contract {number}",
                contractType = "AMC",
                vendorId = (int?)null,
                startDate = new DateOnly(2026, 1, 1),
                endDate = new DateOnly(2027, 1, 1),
                contractValue = 100000m,
                autoRenew = false,
            });

        response.EnsureSuccessStatusCode();

        int contractId = await factory.WithDbAsync(async db =>
            await db.Set<Contract>()
                .Where(contract => contract.ContractNumber == number)
                .Select(contract => contract.Id)
                .FirstAsync());

        return await GetContractAsync(client, contractId);
    }

    private static async Task<ContractDetail> GetContractAsync(HttpClient client, int contractId)
    {
        using HttpResponseMessage response = await client.GetAsync(Url($"/api/contracts/{contractId}"));

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<ContractDetail>())!;
    }

    private async Task<CycleRow> CreateCycleAsync(HttpClient client, string name)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/verification/cycles"),
            new { cycleName = name, startDate = Today(), endDate = (DateOnly?)null });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CycleRow>())!;
    }

    /// <summary>Closes whatever cycle happens to be open, so a test can open its own.</summary>
    private async Task CloseAnyOpenCycleAsync(HttpClient client)
    {
        List<int> open = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Verification.Domain.PhysicalVerificationCycle>()
                .Where(cycle => cycle.IsActive)
                .Select(cycle => cycle.Id)
                .ToListAsync());

        foreach (int cycleId in open)
        {
            await client.PostAsJsonAsync(Url($"/api/verification/cycles/{cycleId}/close"), new { });
        }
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
                AssetName = $"Contract fixture {number}",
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

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
