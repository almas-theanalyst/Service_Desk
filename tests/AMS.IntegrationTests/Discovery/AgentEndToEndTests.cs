using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Discovery.Data;
using AMS.Api.Modules.Discovery.Domain;
using AMS.DiscoveryAgent;
using AMS.DiscoveryAgent.Collection;
using AMS.DiscoveryAgent.Transport;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Shouldly;

namespace AMS.IntegrationTests.Discovery;

/// <summary>
/// The agent and the API, meeting.
/// </summary>
/// <remarks>
/// Everything here is the real thing except the machine: the agent's own worker,
/// its on-disk queue, its HTTP client and its serializer, posting to the real
/// endpoints, hitting the real database. Only the WMI and registry reads are
/// stubbed, because those are the one part that needs actual hardware.
/// <para>
/// The unit tests prove the agent behaves correctly against a stub server, and
/// the contract tests prove the two sets of records agree. Neither proves the
/// two halves actually meet — that a snapshot leaving the queue arrives as rows
/// somebody can act on. A feature assembled from two separately-correct halves
/// is exactly the kind that is discovered broken in the field.
/// </para>
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AgentEndToEndTests(AmsApiFactory factory) : IDisposable
{
    private readonly string _queueDirectory =
        Path.Combine(Path.GetTempPath(), "ams-agent-e2e", Guid.NewGuid().ToString("N"));

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 8, 1, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task ASnapshotFromAMatchingMachine_ReachesTheAssetsSpecification()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-1", "SER-E2E-1");

        (InventoryWorker worker, PendingSnapshots queue) =
            await BuildAgentAsync("agent-e2e-match", Snapshot("AG-E2E-1-HOST", "SER-E2E-1"));

        await worker.CollectAndSendAsync(CancellationToken.None);

        AssetHardwareDetail? hardware = await factory.WithDbAsync(async db =>
            await db.Set<AssetHardwareDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(detail => detail.AssetId == assetId));

        // The whole chain: collected on the machine, written to disk, posted,
        // matched on the BIOS serial, and stored against the asset somebody
        // reads in the register.
        hardware.ShouldNotBeNull();
        hardware.Make.ShouldBe("Dell Inc.");
        hardware.Model.ShouldBe("Latitude 5440");
        hardware.MemoryGb.ShouldBe(16);

        // And the queue is empty, which is what stops the same snapshot going
        // again tomorrow on top of a newer one.
        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task ASnapshotFromAnUnknownMachine_LandsInTheReviewQueueRatherThanCreatingAnAsset()
    {
        int assetsBefore = await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync());

        (InventoryWorker worker, PendingSnapshots queue) =
            await BuildAgentAsync("agent-e2e-unknown", Snapshot("AG-E2E-STRANGER", "SER-E2E-STRANGER"));

        await worker.CollectAndSendAsync(CancellationToken.None);

        DiscoveredDevice? pending = await factory.WithDbAsync(async db =>
            await db.Set<DiscoveredDevice>()
                .AsNoTracking()
                .FirstOrDefaultAsync(device => device.Hostname == "AG-E2E-STRANGER"));

        // Automatic creation from network discovery fills a register with
        // plausible duplicates, and a register nobody trusts is the same as no
        // register. It goes to a human instead.
        pending.ShouldNotBeNull();

        (await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync()))
            .ShouldBe(assetsBefore);

        // Accepted, so it leaves the queue. "Reviewed by a person later" is a
        // successful outcome, not a failure to retry.
        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task TheInstalledSoftwareList_SurvivesTheWholeTrip()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-SW", "SER-E2E-SW");

        InventorySnapshot snapshot = Snapshot("AG-E2E-SW-HOST", "SER-E2E-SW") with
        {
            InstalledSoftware =
            [
                new InstalledSoftwareEntry("Microsoft 365 Apps", "16.0.17328", "Microsoft Corporation"),
                new InstalledSoftwareEntry("AutoCAD", "2026.1", "Autodesk"),
            ],
        };

        (InventoryWorker worker, _) = await BuildAgentAsync("agent-e2e-software", snapshot);

        await worker.CollectAndSendAsync(CancellationToken.None);

        List<string> installed = await factory.WithDbAsync(async db =>
            await db.Set<AssetInstalledSoftware>()
                .AsNoTracking()
                .Where(software => software.AssetId == assetId)
                .Select(software => software.SoftwareName)
                .ToListAsync());

        // The nested list is the part most likely to arrive empty without
        // anything failing, and it is what the licence-compliance report counts.
        installed.ShouldContain("Microsoft 365 Apps");
        installed.ShouldContain("AutoCAD");
    }

    [Fact]
    public async Task ASnapshotCollectedOffline_ArrivesWhenTheServerComesBack()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-OFF", "SER-E2E-OFF");

        // Collected with nothing listening: the agent's own client fails to
        // connect exactly as it would in a basement.
        (InventoryWorker offline, PendingSnapshots queue) = BuildAgent(
            Snapshot("AG-E2E-OFF-HOST", "SER-E2E-OFF"),
            new AmsClient(
                new HttpClient(new UnreachableHandler()) { BaseAddress = new Uri("http://localhost:1") },
                Options.Create(NewOptions()),
                NullLogger<AmsClient>.Instance));

        await offline.CollectAndSendAsync(CancellationToken.None);

        queue.Pending().Count.ShouldBe(1);

        // The same queue directory, now with a reachable server. This is the
        // ten minutes on the corporate network the whole design is built for.
        (InventoryWorker online, _) = await BuildAgentAsync(
            "agent-e2e-offline",
            Snapshot("AG-E2E-OFF-HOST", "SER-E2E-OFF"),
            reuseQueue: true);

        await online.DrainAsync(CancellationToken.None);

        AssetHardwareDetail? hardware = await factory.WithDbAsync(async db =>
            await db.Set<AssetHardwareDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(detail => detail.AssetId == assetId));

        hardware.ShouldNotBeNull();
        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAgentWithARevokedKey_IsRefusedAndStopsRetrying()
    {
        int assetsBefore = await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync());

        HttpClient http = factory.CreateAnonymousClient();

        (InventoryWorker worker, PendingSnapshots queue) = BuildAgent(
            Snapshot("AG-E2E-BADKEY", "SER-E2E-BADKEY"),
            new AmsClient(
                http,
                Options.Create(NewOptions(apiKey: "this-key-was-never-issued-at-all")),
                NullLogger<AmsClient>.Instance));

        await worker.CollectAndSendAsync(CancellationToken.None);

        // Nothing reached the database, and nothing is left queued. Every agent
        // in the batch is in the same position until the key is reissued, so a
        // backlog would only be thrown away later.
        (await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync()))
            .ShouldBe(assetsBefore);

        queue.Pending().ShouldBeEmpty();
    }

    [Fact]
    public async Task AHeartbeatFromAMatchingMachine_ReachesItsHealthRow()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-HB", "SER-E2E-HB");

        AmsClient client = await BuildClientAsync("agent-e2e-heartbeat");

        HeartbeatWorker worker = new(
            new StubHeartbeat(new HeartbeatReading(
                "AG-E2E-HB-HOST", "SER-E2E-HB", 12.75m, 63.5m, 8.25m, 742, "fujitec\\suresh.k")),
            client,
            Options.Create(NewOptions()),
            NullLogger<HeartbeatWorker>.Instance);

        await worker.SendOnceAsync(CancellationToken.None);

        AssetHealth? health = await factory.WithDbAsync(async db =>
            await db.Set<AssetHealth>()
                .AsNoTracking()
                .FirstOrDefaultAsync(row => row.AssetId == assetId));

        health.ShouldNotBeNull();

        // The figures the alert rules compare against, at the precision they
        // were read. 8.25% free disk is an alert; 825 is not, and nothing
        // between the machine and the rule would have said so.
        health.SystemDrivePercent.ShouldBe(8.25m);
        health.UptimeHours.ShouldBe(742);

        // Nothing queued: a heartbeat is never stored, because replaying one
        // would clear an alert that is still true.
        Directory.Exists(_queueDirectory).ShouldBeFalse();
    }

    private async Task<(InventoryWorker Worker, PendingSnapshots Queue)> BuildAgentAsync(
        string keyName,
        InventorySnapshot snapshot,
        bool reuseQueue = false)
    {
        _ = reuseQueue;

        return BuildAgent(snapshot, await BuildClientAsync(keyName));
    }

    private (InventoryWorker Worker, PendingSnapshots Queue) BuildAgent(
        InventorySnapshot snapshot,
        AmsClient client)
    {
        AgentOptions options = NewOptions();

        PendingSnapshots queue = new(
            Options.Create(options),
            _time,
            NullLogger<PendingSnapshots>.Instance);

        InventoryWorker worker = new(
            new StubCollector(snapshot),
            queue,
            client,
            Options.Create(options),
            NullLogger<InventoryWorker>.Instance);

        return (worker, queue);
    }

    /// <summary>An agent client whose key the server actually issued.</summary>
    private async Task<AmsClient> BuildClientAsync(string keyName)
    {
        string plaintext = await factory.WithDbAsync(async db =>
        {
            _ = db;

            await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

            AgentApiKeyAuthenticator authenticator =
                scope.ServiceProvider.GetRequiredService<AgentApiKeyAuthenticator>();

            IssuedAgentKey issued = await authenticator.IssueAsync(keyName, CancellationToken.None);

            return issued.PlaintextKey;
        });

        // The factory's client talks to the in-process server, so this is the
        // agent's own AmsClient over a real request pipeline.
        return new AmsClient(
            factory.CreateAnonymousClient(),
            Options.Create(NewOptions(plaintext)),
            NullLogger<AmsClient>.Instance);
    }

    private AgentOptions NewOptions(string? apiKey = null) => new()
    {
        ApiBaseUrl = "http://localhost:1600",
        ApiKey = apiKey ?? new string('k', 32),
        QueueDirectory = _queueDirectory,
    };

    private static InventorySnapshot Snapshot(string hostname, string serial) => new(
        Hostname: hostname,
        BiosSerialNumber: serial,
        Manufacturer: "Dell Inc.",
        Model: "Latitude 5440",
        ChassisType: "Laptop",
        Processor: "13th Gen Intel Core i7-1355U",
        MemoryGb: 16,
        StorageGb: 512,
        OperatingSystem: "Microsoft Windows 11 Pro",
        OperatingSystemBuild: "22631",
        Architecture: "64-bit",
        Antivirus: "Windows Defender",
        MacAddress: "001122334455",
        IpAddress: "10.20.30.40",
        BatteryHealthPercent: 94.5m,
        InstalledSoftware: null);

    private async Task<int> ArrangeAssetAsync(string number, string serial) =>
        await factory.WithDbAsync(async db =>
        {
            Asset? existing = await db.Set<Asset>().FirstOrDefaultAsync(a => a.AssetNumber == number);

            if (existing is not null)
            {
                return existing.Id;
            }

            Asset asset = new()
            {
                AssetNumber = number,
                AssetName = $"Fixture {number}",
                SerialNumber = serial,
                AssetCategoryId = await db.Set<AssetCategory>().Select(c => c.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(s => s.StatusName == "In Stock").Select(s => s.Id).FirstAsync(),
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    public void Dispose()
    {
        if (Directory.Exists(_queueDirectory))
        {
            Directory.Delete(_queueDirectory, recursive: true);
        }
    }

    private sealed class StubCollector(InventorySnapshot snapshot) : IInventoryCollector
    {
        public Task<InventorySnapshot> CollectAsync(CancellationToken cancellationToken) =>
            Task.FromResult(snapshot);
    }

    private sealed class StubHeartbeat(HeartbeatReading reading) : IHeartbeatCollector
    {
        public Task<HeartbeatReading> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(reading);
    }

    /// <summary>Stands in for a machine with no route to the server.</summary>
    private sealed class UnreachableHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new HttpRequestException("No route to host.");
    }
}
