using System.Net.Http.Json;
using AMS.Api.Common.Persistence.Auditing;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Organization.Domain;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Infrastructure;

/// <summary>
/// The stamps every write leaves behind.
/// </summary>
/// <remarks>
/// This is the thing people reach for when the register and reality disagree,
/// and it is applied by an interceptor nothing calls directly — which means it
/// can stop working without a single test failing. It also has two entry points:
/// most of the application saves asynchronously, but anything that calls the
/// synchronous overload takes a different code path to the same stamps, and a
/// row saved through it with no CreatedBy is indistinguishable from one somebody
/// wrote by hand.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AuditStampTests(AmsApiFactory factory)
{
    private sealed record CreatedAsset(int Id, string AssetNumber);

    [Fact]
    public async Task ARowCreatedThroughTheApi_IsStampedWithTheSignedInUser()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await RegisterAsync(client, "AU-CREATE");

        (string? by, DateTime when) = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .AsNoTracking()
                .Where(asset => asset.Id == created.Id)
                .Select(asset => new ValueTuple<string?, DateTime>(asset.CreatedBy, asset.CreatedOnUtc))
                .FirstAsync());

        // The display name, not the username: this column is read by a person
        // asking who changed something, and "admin" answers that less well than
        // the name they would recognise. A row stamped "system" would mean the
        // interceptor never saw a principal at all.
        by.ShouldBe("Development Administrator");
        when.ShouldNotBe(default);
    }

    [Fact]
    public async Task ARowCreatedThroughTheApi_IsNotYetStampedAsModified()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await RegisterAsync(client, "AU-UNMODIFIED");

        string? modifiedBy = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .AsNoTracking()
                .Where(asset => asset.Id == created.Id)
                .Select(asset => asset.ModifiedBy)
                .FirstAsync());

        // Created and never touched since. Stamping both on insert would make
        // "when was this last changed" unanswerable.
        modifiedBy.ShouldBeNull();
    }

    [Fact]
    public async Task ASynchronousSave_StampsTheSameWayAnAsynchronousOneDoes()
    {
        string name = $"AU-SYNC-{Guid.NewGuid():N}"[..20];

        int departmentId = await factory.WithDbAsync(async db =>
        {
            Department department = new() { DepartmentName = name, IsActive = true };

            db.Add(department);

            // The synchronous overload, deliberately. It is a separate method on
            // the interceptor and takes its own path to the same stamps; a row
            // saved through it with no CreatedBy looks like one written by hand.
            // CA1849 is suppressed rather than obeyed: awaiting here would test
            // the path that is already covered and leave this one untouched.
#pragma warning disable CA1849
            db.SaveChanges();
#pragma warning restore CA1849

            return department.Id;
        });

        string? by = await factory.WithDbAsync(async db =>
            await db.Set<Department>()
                .AsNoTracking()
                .Where(department => department.Id == departmentId)
                .Select(department => department.CreatedBy)
                .FirstAsync());

        // No request behind this one, so "system" is the truthful answer — but
        // it has to be stamped with something.
        by.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task AChangeThroughTheApi_StampsWhoMadeItAndWhen()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await RegisterAsync(client, "AU-MODIFY");

        byte[]? rowVersion = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .AsNoTracking()
                .Where(asset => asset.Id == created.Id)
                .Select(asset => asset.RowVersion)
                .FirstAsync());

        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(category => category.Id).FirstAsync());

        using HttpResponseMessage update = await client.PutAsJsonAsync(
            new Uri($"/api/assets/{created.Id}", UriKind.Relative),
            new
            {
                assetName = "Renamed by the audit test",
                serialNumber = (string?)null,
                assetCategoryId = categoryId,
                acquisitionDate = (DateOnly?)null,
                calibrationStartDate = (DateOnly?)null,
                calibrationEndDate = (DateOnly?)null,
                remarks = (string?)null,
                rowVersion,
            });

        update.EnsureSuccessStatusCode();

        string? modifiedBy = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .AsNoTracking()
                .Where(asset => asset.Id == created.Id)
                .Select(asset => asset.ModifiedBy)
                .FirstAsync());

        modifiedBy.ShouldBe("Development Administrator");
    }

    [Fact]
    public async Task AChangedField_IsRecordedWithBothItsOldAndNewValue()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        CreatedAsset created = await RegisterAsync(client, "AU-FIELD");

        byte[]? rowVersion = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .AsNoTracking()
                .Where(asset => asset.Id == created.Id)
                .Select(asset => asset.RowVersion)
                .FirstAsync());

        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(category => category.Id).FirstAsync());

        using HttpResponseMessage update = await client.PutAsJsonAsync(
            new Uri($"/api/assets/{created.Id}", UriKind.Relative),
            new
            {
                assetName = "A different name entirely",
                serialNumber = (string?)null,
                assetCategoryId = categoryId,
                acquisitionDate = (DateOnly?)null,
                calibrationStartDate = (DateOnly?)null,
                calibrationEndDate = (DateOnly?)null,
                remarks = (string?)null,
                rowVersion,
            });

        update.EnsureSuccessStatusCode();

        AssetFieldAudit? entry = await factory.WithDbAsync(async db =>
            await db.Set<AssetFieldAudit>()
                .AsNoTracking()
                .Where(audit => audit.AssetId == created.Id && audit.FieldName == "AssetName")
                .OrderByDescending(audit => audit.Id)
                .FirstOrDefaultAsync());

        entry.ShouldNotBeNull();

        // Both values, not just the new one. "The name changed" is not something
        // anybody can act on a year later; "changed from X to Y" is.
        entry.OldValue.ShouldBe($"Fixture AU-FIELD");
        entry.NewValue.ShouldBe("A different name entirely");
        entry.ChangedBy.ShouldBe("Development Administrator");
    }

    private async Task<CreatedAsset> RegisterAsync(HttpClient client, string number)
    {
        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(category => category.Id).FirstAsync());

        int locationId = await factory.WithDbAsync(async db =>
            await db.Set<Location>().OrderBy(location => location.Id).Select(location => location.Id).FirstAsync());

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            new Uri("/api/assets", UriKind.Relative),
            new
            {
                assetNumber = number,
                assetName = $"Fixture {number}",
                assetCategoryId = categoryId,
                currentLocationId = locationId,
                serialNumber = (string?)null,
                acquisitionDate = (DateOnly?)null,
                make = (string?)null,
                model = (string?)null,
                processor = (string?)null,
                memoryGb = (int?)null,
                storageGb = (int?)null,
                operatingSystem = (string?)null,
                vendorId = (int?)null,
                purchaseOrderNumber = (string?)null,
                purchaseCost = (decimal?)null,
                warrantyStartDate = (DateOnly?)null,
                warrantyEndDate = (DateOnly?)null,
                remarks = (string?)null,
                customValues = (Dictionary<string, string?>?)null,
            });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CreatedAsset>())!;
    }
}
