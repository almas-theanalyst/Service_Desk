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
/// Resolving the unregistered-device queue.
/// </summary>
/// <remarks>
/// The queue only earns its keep if working it actually removes machines from
/// it. Every test here checks both halves: the decision took effect on the
/// asset, and the device stopped being pending.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class DeviceReviewTests(AmsApiFactory factory)
{
    [Fact]
    public async Task Link_StampsTheIdentityOntoTheAssetAndClearsTheQueueRow()
    {
        using HttpClient admin = await SignInAsync("device-review-link");

        int assetId = await ArrangeAssetAsync("REVIEW-LINK-01", serial: null);
        int deviceId = await ArrangeDeviceAsync("LT-LINK-01", "SER-LINK-01");

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/link"),
            new { assetId });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>().AsNoTracking().FirstAsync(row => row.Id == assetId);

            // Without the serial and hostname on the asset the agent keeps
            // failing to match, and the machine is back in the queue tomorrow.
            asset.SerialNumber.ShouldBe("SER-LINK-01");
            asset.Hostname.ShouldBe("LT-LINK-01");

            DiscoveredDevice device = await db.Set<DiscoveredDevice>()
                .AsNoTracking()
                .FirstAsync(row => row.Id == deviceId);

            device.Status.ShouldBe(DiscoveredDeviceStatus.Linked);
            device.LinkedAssetId.ShouldBe(assetId);

            List<AssetEvent> events = await db.Set<AssetEvent>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId && row.EventType == "AgentLinked")
                .ToListAsync();

            events.ShouldNotBeEmpty();

            return true;
        });
    }

    [Fact]
    public async Task Link_DoesNotOverwriteASerialSomebodyTyped()
    {
        using HttpClient admin = await SignInAsync("device-review-keep-serial");

        int assetId = await ArrangeAssetAsync("REVIEW-KEEP-01", serial: "TYPED-BY-HAND");
        int deviceId = await ArrangeDeviceAsync("LT-KEEP-01", "REPORTED-BY-AGENT");

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/link"),
            new { assetId });

        response.EnsureSuccessStatusCode();

        string? serial = await factory.WithDbAsync(async db => await db.Set<Asset>()
            .AsNoTracking()
            .Where(row => row.Id == assetId)
            .Select(row => row.SerialNumber)
            .FirstAsync());

        // A serial somebody read off the chassis is evidence; one a machine
        // reported is a claim. Letting the claim win means a mislabelled PC
        // quietly rewrites the register.
        serial.ShouldBe("TYPED-BY-HAND");
    }

    [Fact]
    public async Task Link_ToAnAssetOutsideTheCallersBranches_ReturnsNotFound()
    {
        int otherBranchId = await ArrangeBranchAsync("REVIEW-OTHER");
        int assetId = await ArrangeAssetAsync("REVIEW-FOREIGN-01", serial: null, locationId: otherBranchId);
        int homeBranchId = await ArrangeBranchAsync("REVIEW-HOME");
        int deviceId = await ArrangeDeviceAsync("LT-FOREIGN-01", "SER-FOREIGN-01");

        using HttpClient admin = await SignInAsync(
            "device-review-foreign",
            allBranches: false,
            branchIds: [homeBranchId]);

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/link"),
            new { assetId });

        // Not found rather than forbidden: confirming an asset exists in a
        // branch the caller cannot see is itself a disclosure.
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Link_ToAnAlreadyResolvedDevice_ReturnsConflict()
    {
        using HttpClient admin = await SignInAsync("device-review-twice");

        int assetId = await ArrangeAssetAsync("REVIEW-TWICE-01", serial: null);
        int deviceId = await ArrangeDeviceAsync("LT-TWICE-01", "SER-TWICE-01");

        using HttpResponseMessage first = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/link"),
            new { assetId });

        first.EnsureSuccessStatusCode();

        int secondAssetId = await ArrangeAssetAsync("REVIEW-TWICE-02", serial: null);

        using HttpResponseMessage second = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/link"),
            new { assetId = secondAssetId });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Register_CreatesTheAssetInStockAndNeverAllocated()
    {
        using HttpClient admin = await SignInAsync("device-review-register");

        int branchId = await ArrangeBranchAsync("REVIEW-REG");
        int deviceId = await ArrangeDeviceAsync("LT-REG-01", "SER-REG-01");
        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync());

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/register"),
            new { assetNumber = "DISC-REG-0001", assetCategoryId = categoryId, locationId = branchId });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>()
                .AsNoTracking()
                .Include(row => row.AssetStatus)
                .FirstAsync(row => row.AssetNumber == "DISC-REG-0001");

            asset.SerialNumber.ShouldBe("SER-REG-01");
            asset.Hostname.ShouldBe("LT-REG-01");
            asset.CurrentLocationId.ShouldBe(branchId);

            // What a machine reports says nothing about who holds it. Guessing
            // would put a holder on the record that nobody approved.
            asset.CurrentEmployeeId.ShouldBeNull();
            asset.AssetStatus!.StatusName.ShouldBe("In Stock");

            AssetSoftwareDetail? software = await db.Set<AssetSoftwareDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(row => row.AssetId == asset.Id);

            software.ShouldNotBeNull();
            software.OperatingSystem.ShouldBe("Windows 11 Pro");

            DiscoveredDevice device = await db.Set<DiscoveredDevice>()
                .AsNoTracking()
                .FirstAsync(row => row.Id == deviceId);

            device.Status.ShouldBe(DiscoveredDeviceStatus.Registered);
            device.LinkedAssetId.ShouldBe(asset.Id);

            return true;
        });
    }

    [Fact]
    public async Task Register_WithAnAssetNumberAlreadyInUse_ReturnsConflictAndLeavesTheDevicePending()
    {
        using HttpClient admin = await SignInAsync("device-review-dupe");

        int branchId = await ArrangeBranchAsync("REVIEW-DUPE");
        await ArrangeAssetAsync("DISC-DUPE-0001", serial: null, locationId: branchId);
        int deviceId = await ArrangeDeviceAsync("LT-DUPE-01", "SER-DUPE-01");
        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync());

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/register"),
            new { assetNumber = "DISC-DUPE-0001", assetCategoryId = categoryId, locationId = branchId });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        DiscoveredDeviceStatus status = await factory.WithDbAsync(async db => await db.Set<DiscoveredDevice>()
            .AsNoTracking()
            .Where(row => row.Id == deviceId)
            .Select(row => row.Status)
            .FirstAsync());

        // The transaction rolled back, so the device is still waiting for
        // somebody to give it a number that is free.
        status.ShouldBe(DiscoveredDeviceStatus.Pending);
    }

    [Fact]
    public async Task Register_WithoutAnAssetNumber_ReturnsBadRequest()
    {
        using HttpClient admin = await SignInAsync("device-review-noname");

        int branchId = await ArrangeBranchAsync("REVIEW-NONAME");
        int deviceId = await ArrangeDeviceAsync("LT-NONAME-01", "SER-NONAME-01");
        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync());

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/register"),
            new { assetNumber = "   ", assetCategoryId = categoryId, locationId = branchId });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Register_IntoABranchTheCallerCannotReach_ReturnsNotFound()
    {
        int homeBranchId = await ArrangeBranchAsync("REVIEW-RHOME");
        int foreignBranchId = await ArrangeBranchAsync("REVIEW-RFOREIGN");
        int deviceId = await ArrangeDeviceAsync("LT-RFOREIGN-01", "SER-RFOREIGN-01");
        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync());

        using HttpClient admin = await SignInAsync(
            "device-review-rforeign",
            allBranches: false,
            branchIds: [homeBranchId]);

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/register"),
            new { assetNumber = "DISC-RFOREIGN-1", assetCategoryId = categoryId, locationId = foreignBranchId });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Review_WithoutDeviceManage_IsForbidden()
    {
        int deviceId = await ArrangeDeviceAsync("LT-NOPERM-01", "SER-NOPERM-01");
        int assetId = await ArrangeAssetAsync("REVIEW-NOPERM-01", serial: null);

        using HttpClient viewer = await SignInAsync(
            "device-review-viewer",
            denied: [AMS.Api.Common.Auth.Capabilities.DeviceManage]);

        using HttpResponseMessage response = await viewer.PostAsJsonAsync(
            Url($"/api/devices/discovered/{deviceId}/link"),
            new { assetId });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RevokeKey_StopsTheAgentImmediatelyAndKeepsTheRow()
    {
        using HttpClient admin = await SignInAsync("device-review-revoke");

        using HttpResponseMessage issued = await admin.PostAsJsonAsync(
            Url("/api/devices/keys"),
            "review-revoke-batch");

        issued.EnsureSuccessStatusCode();

        IssuedKey? key = await issued.Content.ReadFromJsonAsync<IssuedKey>();

        key.ShouldNotBeNull();

        using HttpClient agent = factory.CreateAnonymousClient();
        agent.DefaultRequestHeaders.Add("X-Api-Key", key.PlaintextKey);

        using HttpResponseMessage beforeRevoke = await agent.PostAsJsonAsync(
            Url("/api/agent/heartbeat"),
            Heartbeat("LT-REVOKE-01", "SER-REVOKE-01"));

        beforeRevoke.StatusCode.ShouldBe(HttpStatusCode.OK);

        using HttpResponseMessage revoke = await admin.PostAsJsonAsync(
            Url($"/api/devices/keys/{key.Id}/revoke"),
            new { });

        revoke.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using HttpResponseMessage afterRevoke = await agent.PostAsJsonAsync(
            Url("/api/agent/heartbeat"),
            Heartbeat("LT-REVOKE-01", "SER-REVOKE-01"));

        // The point of a revocable key: one row changes and every machine
        // carrying it stops, rather than a reinstall across the estate.
        afterRevoke.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        await factory.WithDbAsync(async db =>
        {
            AgentApiKey row = await db.Set<AgentApiKey>().AsNoTracking().FirstAsync(entry => entry.Id == key.Id);

            // Kept, not deleted — the audit has to show the key existed and when
            // it stopped.
            row.IsActive.ShouldBeFalse();
            row.RevokedOnUtc.ShouldNotBeNull();

            return true;
        });
    }

    [Fact]
    public async Task RevokeKey_Twice_ReturnsConflict()
    {
        using HttpClient admin = await SignInAsync("device-review-revoke-twice");

        using HttpResponseMessage issued = await admin.PostAsJsonAsync(
            Url("/api/devices/keys"),
            "review-revoke-twice-batch");

        IssuedKey? key = await issued.Content.ReadFromJsonAsync<IssuedKey>();

        key.ShouldNotBeNull();

        using HttpResponseMessage first = await admin.PostAsJsonAsync(
            Url($"/api/devices/keys/{key.Id}/revoke"),
            new { });

        first.EnsureSuccessStatusCode();

        using HttpResponseMessage second = await admin.PostAsJsonAsync(
            Url($"/api/devices/keys/{key.Id}/revoke"),
            new { });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RevokeKey_ThatDoesNotExist_ReturnsNotFound()
    {
        using HttpClient admin = await SignInAsync("device-review-revoke-missing");

        using HttpResponseMessage response = await admin.PostAsJsonAsync(
            Url("/api/devices/keys/987654/revoke"),
            new { });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private sealed record IssuedKey(int Id, string KeyName, string PlaintextKey);

    private Task<HttpClient> SignInAsync(
        string username,
        bool allBranches = true,
        IReadOnlyCollection<int>? branchIds = null,
        IReadOnlyCollection<string>? denied = null) =>
        TestUsers.CreateAndSignInAsync(
            factory,
            username,
            [TestRoles.SuperAdmin],
            branchIds: branchIds,
            allBranches: allBranches,
            denied: denied);

    private Task<int> ArrangeBranchAsync(string code) =>
        factory.WithDbAsync(async db =>
        {
            Location? existing = await db.Set<Location>()
                .FirstOrDefaultAsync(row => row.LocationCode == code);

            if (existing is not null)
            {
                return existing.Id;
            }

            Location location = new() { LocationCode = code, LocationName = $"Branch {code}" };

            db.Add(location);
            await db.SaveChangesAsync();

            return location.Id;
        });

    private Task<int> ArrangeAssetAsync(string assetNumber, string? serial, int? locationId = null) =>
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
                AssetName = $"Review fixture {assetNumber}",
                SerialNumber = serial,
                AssetCategoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == "In Stock")
                    .Select(row => row.Id)
                    .FirstAsync(),
                CurrentLocationId = locationId
                    ?? await db.Set<Location>().Select(row => row.Id).FirstAsync(),
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    private Task<int> ArrangeDeviceAsync(string hostname, string serial) =>
        factory.WithDbAsync(async db =>
        {
            DiscoveredDevice? existing = await db.Set<DiscoveredDevice>()
                .FirstOrDefaultAsync(row => row.SerialNumber == serial);

            if (existing is not null)
            {
                return existing.Id;
            }

            DateTime seen = factory.UtcNow;

            DiscoveredDevice device = new()
            {
                Hostname = hostname,
                SerialNumber = serial,
                Manufacturer = "Dell Inc.",
                Model = "Latitude 5440",
                OperatingSystem = "Windows 11 Pro",
                Status = DiscoveredDeviceStatus.Pending,
                FirstSeenOnUtc = seen,
                LastSeenOnUtc = seen,
            };

            db.Add(device);
            await db.SaveChangesAsync();

            return device.Id;
        });

    private static object Heartbeat(string hostname, string serial) => new
    {
        hostname,
        biosSerialNumber = serial,
        cpuPercent = 10m,
        memoryPercent = 20m,
        systemDrivePercent = 30m,
        uptimeHours = 5,
    };

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
