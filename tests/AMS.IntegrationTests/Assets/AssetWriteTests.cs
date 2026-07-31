using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Assets;

/// <summary>Registering, editing, scrapping and tagging assets.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AssetWriteTests(AmsApiFactory factory)
{
    private sealed record CreatedAsset(int Id, string AssetNumber);

    private sealed record AssetDetail(
        int Id,
        string AssetNumber,
        string AssetName,
        string StatusName,
        string? LocationName,
        int? AgeInDays,
        string? QrCodeValue,
        int? MemoryGb,
        IReadOnlyDictionary<string, string?> CustomValues,
        IReadOnlyCollection<TimelineEntry> Timeline,
        byte[]? RowVersion);

    private sealed record TimelineEntry(long Id, string EventType, string Description);

    private sealed record QrAssignment(int AssetId, string QrCodeValue);

    private sealed record QrLabel(int AssetId, string AssetNumber, string QrCodeValue, string PngBase64);

    // ---------- create ----------

    [Fact]
    public async Task Create_RegistersTheAssetAndOpensItsTimeline()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-CREATE");

        using HttpResponseMessage detail = await client.GetAsync(Url($"/api/assets/{created.Id}"));

        detail.StatusCode.ShouldBe(HttpStatusCode.OK);

        AssetDetail? asset = await detail.Content.ReadFromJsonAsync<AssetDetail>();

        asset.ShouldNotBeNull();

        // Always In Stock at registration — an asset cannot be born allocated,
        // or the register and the allocation disagree from day one.
        asset.StatusName.ShouldBe("In Stock");

        // The timeline opens with the registration. An asset whose history
        // starts with a gap is one nobody can reconstruct later.
        asset.Timeline.ShouldContain(entry => entry.EventType == "Created");
    }

    [Fact]
    public async Task Create_WithSpecificationAndCustomValues_StoresBoth()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(
            client,
            "AW-FULL",
            memoryGb: 32,
            customValues: new Dictionary<string, string?> { ["battery_health"] = "94.5" });

        using HttpResponseMessage detail = await client.GetAsync(Url($"/api/assets/{created.Id}"));

        // Asserted before deserialising: a problem-details body maps onto this
        // record as all-nulls, so ShouldNotBeNull alone would pass on a 500.
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);

        AssetDetail? asset = await detail.Content.ReadFromJsonAsync<AssetDetail>();

        asset.ShouldNotBeNull();
        asset.CustomValues.ShouldContainKey("battery_health");

        // Asserted from the database as well as the response, so a failure says
        // whether the specification was never written or merely never read.
        int? storedMemory = await factory.WithDbAsync(async db =>
            await db.Set<AssetHardwareDetail>()
                .AsNoTracking()
                .Where(detail => detail.AssetId == created.Id)
                .Select(detail => detail.MemoryGb)
                .FirstOrDefaultAsync());

        storedMemory.ShouldBe(32);
        asset.MemoryGb.ShouldBe(32);
    }

    [Fact]
    public async Task Create_WithAnOperatingSystem_WritesTheSoftwareRow()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-OS", operatingSystem: "Windows 11 Pro");

        string? stored = await factory.WithDbAsync(async db =>
            await db.Set<AssetSoftwareDetail>()
                .AsNoTracking()
                .Where(detail => detail.AssetId == created.Id)
                .Select(detail => detail.OperatingSystem)
                .FirstOrDefaultAsync());

        // The software row is what the compliance report joins on. An asset
        // registered with an OS and no row is invisible to it, which reads as an
        // unlicensed machine rather than as missing data.
        stored.ShouldBe("Windows 11 Pro");
    }

    [Fact]
    public async Task Create_WithPurchaseDetails_WritesThePurchaseRow()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int vendorId = await VendorIdAsync();
        DateOnly warrantyEnd = new(2029, 3, 31);

        CreatedAsset created = await CreateAsync(
            client,
            "AW-PURCHASE",
            vendorId: vendorId,
            purchaseOrderNumber: "PO-2026-0184",
            purchaseCost: 84250.75m,
            warrantyEndDate: warrantyEnd);

        AssetPurchaseDetail? stored = await factory.WithDbAsync(async db =>
            await db.Set<AssetPurchaseDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(detail => detail.AssetId == created.Id));

        stored.ShouldNotBeNull();
        stored.VendorId.ShouldBe(vendorId);
        stored.PurchaseOrderNumber.ShouldBe("PO-2026-0184");

        // To the paisa. The book value report sums this column, and a cost
        // rounded on the way in is one nobody can reconcile against the invoice.
        stored.PurchaseCost.ShouldBe(84250.75m);

        // The expiry report is driven entirely by this date; losing it makes the
        // asset silently absent from every warranty chase.
        stored.WarrantyEndDate.ShouldBe(warrantyEnd);
    }

    [Fact]
    public async Task Create_WithAPurchaseCostAlone_StillWritesTheRow()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-COST", purchaseCost: 9_999.99m);

        decimal? stored = await factory.WithDbAsync(async db =>
            await db.Set<AssetPurchaseDetail>()
                .AsNoTracking()
                .Where(detail => detail.AssetId == created.Id)
                .Select(detail => detail.PurchaseCost)
                .FirstOrDefaultAsync());

        // Any one of the purchase fields is enough. Requiring the vendor too
        // would lose the cost of everything bought through a reseller nobody has
        // set up yet, which is most of what arrives in a hurry.
        stored.ShouldBe(9_999.99m);
    }

    [Fact]
    public async Task Create_WithNoSpecification_WritesNoDetailRowsAtAll()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-BARE");

        (int Hardware, int Software, int Purchase) counts = await factory.WithDbAsync(async db => (
            await db.Set<AssetHardwareDetail>().CountAsync(row => row.AssetId == created.Id),
            await db.Set<AssetSoftwareDetail>().CountAsync(row => row.AssetId == created.Id),
            await db.Set<AssetPurchaseDetail>().CountAsync(row => row.AssetId == created.Id)));

        // Empty rows would make every asset look like it has a specification,
        // and "unknown" and "recorded as blank" are different answers to an
        // auditor asking what this machine is.
        counts.Hardware.ShouldBe(0);
        counts.Software.ShouldBe(0);
        counts.Purchase.ShouldBe(0);
    }

    [Fact]
    public async Task Create_WithARejectedCustomValue_RollsTheWholeRegistrationBack()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets"),
            NewAsset("AW-ROLLBACK", customValues: new Dictionary<string, string?> { ["battery_health"] = "5000" }));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Nothing partially registered. A half-created asset with rejected
        // values is worse than no asset.
        bool exists = await factory.WithDbAsync(async db =>
            await db.Set<Asset>().AnyAsync(asset => asset.AssetNumber == "AW-ROLLBACK"));

        exists.ShouldBeFalse();
    }

    [Fact]
    public async Task Create_WithADuplicateNumber_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CreateAsync(client, "AW-DUPLICATE");

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/assets"), NewAsset("AW-DUPLICATE"));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_IntoABranchTheCallerCannotReach_IsRefused()
    {
        List<int> branches = await BranchIdsAsync();

        using HttpClient scoped = await TestUsers.CreateAndSignInAsync(
            factory, "aw-scoped-create", [TestRoles.BranchAdmin], branchIds: [branches[0]]);

        using HttpResponseMessage response = await scoped.PostAsJsonAsync(
            Url("/api/assets"), NewAsset("AW-FOREIGN-BRANCH", locationId: branches[1]));

        // Otherwise a scoped administrator could file rows into a branch they
        // can never look at again.
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("", "Named")]
    [InlineData("AW-BLANK-NAME", "")]
    public async Task Create_WithoutNumberOrName_ReturnsBadRequest(string number, string name)
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets"),
            NewAsset(number) with { AssetName = name });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithWarrantyEndingBeforeItStarts_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets"),
            NewAsset("AW-BAD-WARRANTY") with
            {
                WarrantyStartDate = new DateOnly(2026, 6, 1),
                WarrantyEndDate = new DateOnly(2026, 1, 1),
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithAnUnknownCategory_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets"),
            NewAsset("AW-BAD-CATEGORY") with { AssetCategoryId = 999999 });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithoutTheEditCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "aw-technician", [TestRoles.Technician], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets"), NewAsset("AW-NO-RIGHTS"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- read ----------

    [Fact]
    public async Task Get_ForAnUnknownAsset_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (await client.GetAsync(Url("/api/assets/999999"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_ForAnAssetInAnotherBranch_ReadsAsNotFound()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();
        List<int> branches = await BranchIdsAsync();

        CreatedAsset created = await CreateAsync(admin, "AW-HIDDEN", locationId: branches[1]);

        using HttpClient scoped = await TestUsers.CreateAndSignInAsync(
            factory, "aw-scoped-read", [TestRoles.BranchAdmin], branchIds: [branches[0]]);

        (await scoped.GetAsync(Url($"/api/assets/{created.Id}"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_ComputesAgeFromTheAcquisitionDate()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(
            client, "AW-AGE", acquisitionDate: DateOnly.FromDateTime(factory.UtcNow).AddDays(-400));

        AssetDetail? asset = await (await client.GetAsync(Url($"/api/assets/{created.Id}")))
            .Content.ReadFromJsonAsync<AssetDetail>();

        asset.ShouldNotBeNull();
        asset.AgeInDays.ShouldBe(400);
    }

    // ---------- update ----------

    [Fact]
    public async Task Update_ChangesTheEditableFields()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-UPDATE");

        AssetDetail? before = await (await client.GetAsync(Url($"/api/assets/{created.Id}")))
            .Content.ReadFromJsonAsync<AssetDetail>();

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/assets/{created.Id}"),
            new
            {
                assetName = "Renamed by the test",
                serialNumber = "AW-UPDATE-SN",
                assetCategoryId = await CategoryIdAsync("Laptop"),
                acquisitionDate = (DateOnly?)null,
                calibrationStartDate = (DateOnly?)null,
                calibrationEndDate = (DateOnly?)null,
                remarks = "edited",
                rowVersion = before!.RowVersion,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        AssetDetail? after = await (await client.GetAsync(Url($"/api/assets/{created.Id}")))
            .Content.ReadFromJsonAsync<AssetDetail>();

        after!.AssetName.ShouldBe("Renamed by the test");
    }

    [Fact]
    public async Task Update_WithAStaleRowVersion_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-STALE");

        AssetDetail? snapshot = await (await client.GetAsync(Url($"/api/assets/{created.Id}")))
            .Content.ReadFromJsonAsync<AssetDetail>();

        int categoryId = await CategoryIdAsync("Laptop");

        // Somebody else edits first.
        await client.PutAsJsonAsync(
            Url($"/api/assets/{created.Id}"),
            NewUpdate("First writer wins", categoryId, snapshot!.RowVersion));

        // We submit with the version we read before that happened.
        using HttpResponseMessage second = await client.PutAsJsonAsync(
            Url($"/api/assets/{created.Id}"),
            NewUpdate("Second writer should lose", categoryId, snapshot.RowVersion));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Update_OnAnAssetMasteredInSap_IsRefused()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-SAP-OWNED");

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>().FirstAsync(row => row.Id == created.Id);
            asset.SapAssetNumber = "SAP-000123";

            return await db.SaveChangesAsync();
        });

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/assets/{created.Id}"),
            NewUpdate("Trying to edit a SAP-mastered asset", await CategoryIdAsync("Laptop"), null));

        // Editing here would be silently reverted by the next inbound pull, and
        // nobody would learn why their change vanished.
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Update_ForAnUnknownAsset_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url("/api/assets/999999"),
            NewUpdate("Nobody", await CategoryIdAsync("Laptop"), null));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- scrap ----------

    [Fact]
    public async Task Scrap_MovesTheAssetToScrappedAndRecordsWhy()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-SCRAP");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/assets/{created.Id}/scrap"),
            new { reason = "Water damage beyond economic repair" });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        AssetDetail? asset = await (await client.GetAsync(Url($"/api/assets/{created.Id}")))
            .Content.ReadFromJsonAsync<AssetDetail>();

        asset!.StatusName.ShouldBe("Scrapped");
        asset.Timeline.ShouldContain(entry => entry.EventType == "Scrapped" && entry.Description.Contains("Water damage"));
    }

    [Fact]
    public async Task Scrap_WithoutAReason_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-SCRAP-NO-REASON");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/assets/{created.Id}/scrap"), new { reason = "  " });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Scrap_WhileStillAllocated_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-SCRAP-HELD");

        int employeeId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Employee>()
                .Select(employee => employee.Id).FirstAsync());

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>().FirstAsync(row => row.Id == created.Id);
            asset.CurrentEmployeeId = employeeId;

            return await db.SaveChangesAsync();
        });

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/assets/{created.Id}/scrap"), new { reason = "Trying to scrap a held asset" });

        // Otherwise an employee is left holding something the register says no
        // longer exists, and the allocation never closes.
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Scrap_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-SCRAP-TWICE");

        await client.PostAsJsonAsync(Url($"/api/assets/{created.Id}/scrap"), new { reason = "First" });

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url($"/api/assets/{created.Id}/scrap"), new { reason = "Second" });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Scrap_WithoutTheScrapCapability_ReturnsForbidden()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(admin, "AW-SCRAP-FORBIDDEN");

        using HttpClient technician = await TestUsers.CreateAndSignInAsync(
            factory, "aw-scrap-tech", [TestRoles.Technician], allBranches: true);

        using HttpResponseMessage response = await technician.PostAsJsonAsync(
            Url($"/api/assets/{created.Id}/scrap"), new { reason = "Should be refused" });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- QR ----------

    [Fact]
    public async Task AssignQr_ThenScanIt_ResolvesToTheSameAsset()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-QR");

        using HttpResponseMessage assign = await client.PostAsJsonAsync(
            Url($"/api/assets/{created.Id}/qr"), new { });

        assign.StatusCode.ShouldBe(HttpStatusCode.OK);

        QrAssignment? assignment = await assign.Content.ReadFromJsonAsync<QrAssignment>();

        assignment.ShouldNotBeNull();
        assignment.QrCodeValue.ShouldNotBeNullOrWhiteSpace();

        // The scan path a technician actually uses, standing in a stock room.
        AssetDetail? scanned = await (await client.GetAsync(Url($"/api/assets/by-qr/{assignment.QrCodeValue}")))
            .Content.ReadFromJsonAsync<AssetDetail>();

        scanned!.Id.ShouldBe(created.Id);
    }

    [Fact]
    public async Task AssignQr_Regenerating_RecordsTheOldValueOnTheTimeline()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-QR-RETAG");

        QrAssignment? first = await (await client.PostAsJsonAsync(Url($"/api/assets/{created.Id}/qr"), new { }))
            .Content.ReadFromJsonAsync<QrAssignment>();

        QrAssignment? second = await (await client.PostAsJsonAsync(Url($"/api/assets/{created.Id}/qr"), new { }))
            .Content.ReadFromJsonAsync<QrAssignment>();

        second!.QrCodeValue.ShouldNotBe(first!.QrCodeValue);

        AssetDetail? asset = await (await client.GetAsync(Url($"/api/assets/{created.Id}")))
            .Content.ReadFromJsonAsync<AssetDetail>();

        // Replacing a damaged label has to be traceable, or a re-tag is
        // indistinguishable from a swap.
        asset!.Timeline.ShouldContain(entry => entry.EventType == "Retagged");
    }

    [Fact]
    public async Task ScanningAnUnknownValue_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (await client.GetAsync(Url("/api/assets/by-qr/no-such-label")))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Labels_RenderARealPngForEachTaggedAsset()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await CreateAsync(client, "AW-LABEL");
        await client.PostAsJsonAsync(Url($"/api/assets/{created.Id}/qr"), new { });

        using HttpResponseMessage response = await client.GetAsync(Url("/api/assets/qr-labels?take=200"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<QrLabel>? labels =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<QrLabel>>();

        labels.ShouldNotBeNull();

        QrLabel label = labels.First(row => row.AssetId == created.Id);

        byte[] png = Convert.FromBase64String(label.PngBase64);

        // The PNG magic number. Asserting it is a real image rather than a
        // non-empty string is the difference between this test and a placebo.
        png.Length.ShouldBeGreaterThan(8);
        png[..4].ShouldBe(new byte[] { 0x89, 0x50, 0x4E, 0x47 });
    }

    [Fact]
    public async Task Labels_WithoutThePrintCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "aw-label-employee", [TestRoles.Employee], allBranches: true);

        (await client.GetAsync(Url("/api/assets/qr-labels"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- helpers ----------

    private sealed record NewAssetBody(
        string AssetNumber,
        string AssetName,
        int AssetCategoryId,
        int? CurrentLocationId,
        string? SerialNumber,
        DateOnly? AcquisitionDate,
        string? Make,
        string? Model,
        string? Processor,
        int? MemoryGb,
        int? StorageGb,
        string? OperatingSystem,
        int? VendorId,
        string? PurchaseOrderNumber,
        decimal? PurchaseCost,
        DateOnly? WarrantyStartDate,
        DateOnly? WarrantyEndDate,
        string? Remarks,
        IReadOnlyDictionary<string, string?>? CustomValues);

    private static NewAssetBody NewAsset(
        string number,
        int categoryId = 1,
        int? locationId = null,
        int? memoryGb = null,
        DateOnly? acquisitionDate = null,
        IReadOnlyDictionary<string, string?>? customValues = null,
        string? operatingSystem = null,
        int? vendorId = null,
        string? purchaseOrderNumber = null,
        decimal? purchaseCost = null,
        DateOnly? warrantyEndDate = null) =>
        new(number, $"Fixture {number}", categoryId, locationId, null, acquisitionDate,
            null, null, null, memoryGb, null, operatingSystem, vendorId, purchaseOrderNumber,
            purchaseCost, null, warrantyEndDate, null, customValues);

    private static object NewUpdate(string name, int categoryId, byte[]? rowVersion) => new
    {
        assetName = name,
        serialNumber = (string?)null,
        assetCategoryId = categoryId,
        acquisitionDate = (DateOnly?)null,
        calibrationStartDate = (DateOnly?)null,
        calibrationEndDate = (DateOnly?)null,
        remarks = (string?)null,
        rowVersion,
    };

    private async Task<CreatedAsset> CreateAsync(
        HttpClient client,
        string number,
        int? locationId = null,
        int? memoryGb = null,
        DateOnly? acquisitionDate = null,
        IReadOnlyDictionary<string, string?>? customValues = null,
        string? operatingSystem = null,
        int? vendorId = null,
        string? purchaseOrderNumber = null,
        decimal? purchaseCost = null,
        DateOnly? warrantyEndDate = null)
    {
        int categoryId = await CategoryIdAsync("Laptop");
        int branch = locationId ?? (await BranchIdsAsync())[0];

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets"),
            NewAsset(number, categoryId, branch, memoryGb, acquisitionDate, customValues,
                operatingSystem, vendorId, purchaseOrderNumber, purchaseCost, warrantyEndDate));

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CreatedAsset>())!;
    }

    private async Task<int> VendorIdAsync() =>
        await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Vendor>()
                .OrderBy(vendor => vendor.Id)
                .Select(vendor => vendor.Id)
                .FirstAsync());

    private async Task<int> CategoryIdAsync(string name) =>
        await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>()
                .Where(category => category.CategoryName == name)
                .Select(category => category.Id)
                .FirstAsync());

    private async Task<List<int>> BranchIdsAsync() =>
        await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .OrderBy(location => location.Id)
                .Select(location => location.Id)
                .Take(2)
                .ToListAsync());

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
