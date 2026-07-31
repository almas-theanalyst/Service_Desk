using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Discovery.Data;
using AMS.Api.Modules.Discovery.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AMS.IntegrationTests.Discovery;

/// <summary>
/// The agent intake path: API-key authentication, matching, and the rule that
/// agent data is advisory.
/// </summary>
/// <remarks>
/// The most important assertions here are the ones about what the agent
/// <em>cannot</em> do. A machine reporting its own hostname is not evidence
/// about who owns it, and an inventory post that could change ownership or
/// create an asset would quietly fill the registry with plausible rows nobody
/// entered.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AgentIntakeTests(AmsApiFactory factory)
{
    private sealed record IntakeResponse(bool Matched, int? AssetId, string Outcome);

    [Fact]
    public async Task Inventory_WithoutAKey_ReturnsUnauthorized()
    {
        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/agent/inventory"),
            NewInventory("LT-NOKEY", "SER-NOKEY"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Inventory_WithAnInvalidKey_ReturnsUnauthorized()
    {
        using HttpClient client = factory.CreateAnonymousClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "abcdefgh-this-key-was-never-issued");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/agent/inventory"),
            NewInventory("LT-BADKEY", "SER-BADKEY"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Inventory_ForAMatchingSerial_UpdatesTheSpecificationAndTimeline()
    {
        using HttpClient agent = await CreateAgentClientAsync("agent-match");

        int assetId = await ArrangeAssetAsync("AGENT-MATCH", "SER-AGENT-MATCH");

        using HttpResponseMessage response = await agent.PostAsJsonAsync(
            Url("/api/agent/inventory"),
            NewInventory("LT-MATCH-01", "SER-AGENT-MATCH", memoryGb: 16, processor: "Intel i7-1265U"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IntakeResponse? payload = await response.Content.ReadFromJsonAsync<IntakeResponse>();

        payload.ShouldNotBeNull();
        payload.Matched.ShouldBeTrue();
        payload.AssetId.ShouldBe(assetId);

        await factory.WithDbAsync(async db =>
        {
            AssetHardwareDetail? hardware = await db.Set<AssetHardwareDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(detail => detail.AssetId == assetId);

            hardware.ShouldNotBeNull();
            hardware.MemoryGb.ShouldBe(16);
            hardware.Processor.ShouldBe("Intel i7-1265U");

            List<AssetEvent> events = await db.Set<AssetEvent>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId && row.EventType == "AgentInventory")
                .ToListAsync();

            events.ShouldNotBeEmpty();

            return true;
        });
    }

    [Fact]
    public async Task Inventory_NeverChangesOwnershipOrStatus()
    {
        using HttpClient agent = await CreateAgentClientAsync("agent-advisory");

        int assetId = await ArrangeAssetAsync("AGENT-ADVISORY", "SER-ADVISORY");

        (int? holderBefore, string statusBefore) = await ReadOwnershipAsync(assetId);

        using HttpResponseMessage response = await agent.PostAsJsonAsync(
            Url("/api/agent/inventory"),
            NewInventory("LT-ADVISORY", "SER-ADVISORY", memoryGb: 32));

        response.EnsureSuccessStatusCode();

        (int? holderAfter, string statusAfter) = await ReadOwnershipAsync(assetId);

        // The whole rule in two assertions. Agent data updates specification and
        // health, and touches nothing about who holds the machine or what state
        // the business considers it to be in.
        holderAfter.ShouldBe(holderBefore);
        statusAfter.ShouldBe(statusBefore);
    }

    [Fact]
    public async Task Inventory_ForAnUnknownMachine_QueuesItForReviewInsteadOfCreatingAnAsset()
    {
        using HttpClient agent = await CreateAgentClientAsync("agent-unknown");

        int assetsBefore = await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync());

        using HttpResponseMessage response = await agent.PostAsJsonAsync(
            Url("/api/agent/inventory"),
            NewInventory("DT-UNKNOWN-17", "MXL2340PQR"));

        response.EnsureSuccessStatusCode();

        IntakeResponse? payload = await response.Content.ReadFromJsonAsync<IntakeResponse>();

        payload.ShouldNotBeNull();
        payload.Matched.ShouldBeFalse();

        await factory.WithDbAsync(async db =>
        {
            // No asset invented.
            (await db.Set<Asset>().CountAsync()).ShouldBe(assetsBefore);

            DiscoveredDevice? queued = await db.Set<DiscoveredDevice>()
                .AsNoTracking()
                .FirstOrDefaultAsync(device => device.SerialNumber == "MXL2340PQR");

            queued.ShouldNotBeNull();
            queued.Status.ShouldBe(DiscoveredDeviceStatus.Pending);

            // The raw payload is kept so a reviewer sees what the agent saw.
            queued.RawPayloadJson.ShouldNotBeNullOrWhiteSpace();

            return true;
        });
    }

    [Fact]
    public async Task Inventory_ForTheSameUnknownMachineTwice_DoesNotDuplicateTheQueueRow()
    {
        using HttpClient agent = await CreateAgentClientAsync("agent-repeat");

        await agent.PostAsJsonAsync(Url("/api/agent/inventory"), NewInventory("DT-REPEAT", "SER-REPEAT"));
        await agent.PostAsJsonAsync(Url("/api/agent/inventory"), NewInventory("DT-REPEAT", "SER-REPEAT"));

        int rows = await factory.WithDbAsync(async db =>
            await db.Set<DiscoveredDevice>().CountAsync(device => device.SerialNumber == "SER-REPEAT"));

        // A machine reporting daily must update its row, not fill the review
        // queue with copies of itself.
        rows.ShouldBe(1);
    }

    [Fact]
    public async Task Inventory_ForAnIgnoredMachine_DoesNotReturnItToThePendingQueue()
    {
        using HttpClient agent = await CreateAgentClientAsync("agent-ignored");

        await agent.PostAsJsonAsync(Url("/api/agent/inventory"), NewInventory("DT-IGNORED", "SER-IGNORED"));

        await factory.WithDbAsync(async db =>
        {
            DiscoveredDevice device = await db.Set<DiscoveredDevice>()
                .FirstAsync(row => row.SerialNumber == "SER-IGNORED");

            device.Status = DiscoveredDeviceStatus.Ignored;

            return await db.SaveChangesAsync();
        });

        await agent.PostAsJsonAsync(Url("/api/agent/inventory"), NewInventory("DT-IGNORED", "SER-IGNORED"));

        DiscoveredDeviceStatus status = await factory.WithDbAsync(async db =>
            await db.Set<DiscoveredDevice>()
                .AsNoTracking()
                .Where(row => row.SerialNumber == "SER-IGNORED")
                .Select(row => row.Status)
                .FirstAsync());

        // An administrator said no once. Resurrecting it every morning is how a
        // review queue becomes something nobody reads.
        status.ShouldBe(DiscoveredDeviceStatus.Ignored);
    }

    [Fact]
    public async Task Heartbeat_ForAMatchingMachine_RecordsHealthAndHistory()
    {
        using HttpClient agent = await CreateAgentClientAsync("agent-heartbeat");

        int assetId = await ArrangeAssetAsync("AGENT-HEARTBEAT", "SER-HEARTBEAT");

        using HttpResponseMessage response = await agent.PostAsJsonAsync(
            Url("/api/agent/heartbeat"),
            new
            {
                hostname = "LT-HEARTBEAT",
                biosSerialNumber = "SER-HEARTBEAT",
                cpuPercent = 34.5m,
                memoryPercent = 62.0m,
                systemDrivePercent = 41.25m,
                uptimeHours = 72,
                loggedInUser = "arun.p",
            });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        await factory.WithDbAsync(async db =>
        {
            AssetHealth? health = await db.Set<AssetHealth>()
                .AsNoTracking()
                .FirstOrDefaultAsync(row => row.AssetId == assetId);

            health.ShouldNotBeNull();
            health.CpuPercent.ShouldBe(34.5m);
            health.UptimeHours.ShouldBe(72);

            (await db.Set<AssetHealthHistory>().CountAsync(row => row.AssetId == assetId))
                .ShouldBeGreaterThan(0);

            return true;
        });
    }

    [Fact]
    public async Task Heartbeat_ForAnUnknownMachine_IsDroppedRatherThanQueued()
    {
        using HttpClient agent = await CreateAgentClientAsync("agent-hb-unknown");

        int queuedBefore = await factory.WithDbAsync(async db => await db.Set<DiscoveredDevice>().CountAsync());

        using HttpResponseMessage response = await agent.PostAsJsonAsync(
            Url("/api/agent/heartbeat"),
            new
            {
                hostname = "LT-GHOST",
                biosSerialNumber = "SER-GHOST",
                cpuPercent = 5m,
                memoryPercent = 5m,
                systemDrivePercent = 5m,
                uptimeHours = 1,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        int queuedAfter = await factory.WithDbAsync(async db => await db.Set<DiscoveredDevice>().CountAsync());

        // Heartbeats carry almost none of what a reviewer needs, and arrive
        // every five minutes. The inventory post is what queues a machine.
        queuedAfter.ShouldBe(queuedBefore);
    }

    /// <summary>Issues a real key and returns a client presenting it.</summary>
    private async Task<HttpClient> CreateAgentClientAsync(string keyName)
    {
        string plaintext = await IssueKeyAsync(keyName);

        HttpClient client = factory.CreateAnonymousClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", plaintext);

        return client;
    }

    private async Task<string> IssueKeyAsync(string keyName)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        AgentApiKeyAuthenticator authenticator =
            scope.ServiceProvider.GetRequiredService<AgentApiKeyAuthenticator>();

        IssuedAgentKey issued = await authenticator.IssueAsync(keyName, CancellationToken.None);

        return issued.PlaintextKey;
    }

    private async Task<int> ArrangeAssetAsync(string assetNumber, string serial) =>
        await factory.WithDbAsync(async db =>
        {
            Asset? existing = await db.Set<Asset>()
                .FirstOrDefaultAsync(asset => asset.AssetNumber == assetNumber);

            if (existing is not null)
            {
                return existing.Id;
            }

            Asset asset = new()
            {
                AssetNumber = assetNumber,
                AssetName = $"Agent fixture {assetNumber}",
                SerialNumber = serial,
                AssetCategoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == "In Stock")
                    .Select(row => row.Id)
                    .FirstAsync(),
                CurrentLocationId = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                    .Select(row => row.Id)
                    .FirstAsync(),
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    private async Task<(int? Holder, string Status)> ReadOwnershipAsync(int assetId) =>
        await factory.WithDbAsync(async db =>
        {
            var row = await db.Set<Asset>()
                .AsNoTracking()
                .Where(asset => asset.Id == assetId)
                .Select(asset => new { asset.CurrentEmployeeId, StatusName = asset.AssetStatus!.StatusName })
                .FirstAsync();

            return (row.CurrentEmployeeId, row.StatusName);
        });

    private static object NewInventory(
        string hostname,
        string serial,
        int? memoryGb = null,
        string? processor = null) =>
        new
        {
            hostname,
            biosSerialNumber = serial,
            manufacturer = "Dell Inc.",
            model = "Latitude 5440",
            chassisType = "Laptop",
            processor,
            memoryGb,
            storageGb = 512,
            operatingSystem = "Windows 11 Pro",
            operatingSystemBuild = "22631",
            architecture = "x64",
            antivirus = "Defender",
            macAddress = "00-11-22-33-44-55",
            ipAddress = "10.0.0.10",
            batteryHealthPercent = 92.5m,
            installedSoftware = new[]
            {
                new { name = "7-Zip", version = "23.01", publisher = "Igor Pavlov" },
            },
        };

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
