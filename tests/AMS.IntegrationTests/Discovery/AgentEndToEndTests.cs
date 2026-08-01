using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Discovery.Data;
using AMS.Api.Modules.Discovery.Domain;
using AMS.IntegrationTests.Infrastructure;
using AssetDiscoveryAgent.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AMS.IntegrationTests.Discovery;

/// <summary>
/// The agent's payload against the real endpoint.
/// </summary>
/// <remarks>
/// The unit tests show the agent behaves correctly, and the wire-contract tests
/// show its payload binds. Neither shows that a snapshot becomes rows somebody
/// can act on, which is the only thing the feature is for.
/// <para>
/// This is not a hypothetical gap. Until the projection this exercises existed,
/// the agent posted its nested snapshot straight to the endpoint, the binder
/// matched nothing but the hostname, and the server answered 200 — a machine
/// reporting in with no serial, no specification and no software, and nothing
/// anywhere saying so.
/// </para>
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AgentEndToEndTests(AmsApiFactory factory)
{
    [Fact]
    public async Task ASnapshotFromAMatchingMachine_ReachesTheAssetsSpecification()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-1", "SER-E2E-1");

        using HttpClient agent = await AgentClientAsync("e2e-match");

        using HttpResponseMessage response = await PostInventoryAsync(
            agent, Snapshot("AG-E2E-1-HOST", "SER-E2E-1"));

        response.EnsureSuccessStatusCode();

        AssetHardwareDetail? hardware = await factory.WithDbAsync(async db =>
            await db.Set<AssetHardwareDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(detail => detail.AssetId == assetId));

        // The whole chain: collected as a nested snapshot, projected onto the
        // wire shape, matched on the BIOS serial, and stored against the asset
        // somebody reads in the register.
        hardware.ShouldNotBeNull();
        hardware.Make.ShouldBe("Dell Inc.");
        hardware.Model.ShouldBe("Latitude 5440");
        hardware.MemoryGb.ShouldBe(16);
    }

    [Fact]
    public async Task TheOperatingSystemAndAntivirus_ReachTheirRow()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-OS", "SER-E2E-OS");

        using HttpClient agent = await AgentClientAsync("e2e-os");

        using HttpResponseMessage response = await PostInventoryAsync(
            agent, Snapshot("AG-E2E-OS-HOST", "SER-E2E-OS"));

        response.EnsureSuccessStatusCode();

        AssetSoftwareDetail? software = await factory.WithDbAsync(async db =>
            await db.Set<AssetSoftwareDetail>()
                .AsNoTracking()
                .FirstOrDefaultAsync(detail => detail.AssetId == assetId));

        // The antivirus column is what the security review reads. Blank across
        // the fleet reads as nothing being protected.
        software.ShouldNotBeNull();
        software.OperatingSystem.ShouldBe("Microsoft Windows 11 Pro");
        software.Antivirus.ShouldBe("Windows Defender");
    }

    [Fact]
    public async Task TheInstalledSoftwareList_SurvivesTheWholeTrip()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-SW", "SER-E2E-SW");

        AssetInventory inventory = Snapshot("AG-E2E-SW-HOST", "SER-E2E-SW");

        inventory.Software.Add(new InstalledSoftware
        {
            Name = "AutoCAD",
            Version = "2026.1",
            Publisher = "Autodesk",
        });

        using HttpClient agent = await AgentClientAsync("e2e-software");

        using HttpResponseMessage response = await PostInventoryAsync(agent, inventory);

        response.EnsureSuccessStatusCode();

        List<string> installed = await factory.WithDbAsync(async db =>
            await db.Set<AssetInstalledSoftware>()
                .AsNoTracking()
                .Where(software => software.AssetId == assetId)
                .Select(software => software.SoftwareName)
                .ToListAsync());

        // What the licence-compliance report counts. An empty list reads as a
        // machine with nothing installed rather than one that failed to report.
        installed.ShouldContain("Microsoft 365 Apps");
        installed.ShouldContain("AutoCAD");
    }

    [Fact]
    public async Task ASnapshotFromAnUnknownMachine_LandsInTheReviewQueue()
    {
        int assetsBefore = await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync());

        using HttpClient agent = await AgentClientAsync("e2e-unknown");

        using HttpResponseMessage response = await PostInventoryAsync(
            agent, Snapshot("AG-E2E-STRANGER", "SER-E2E-STRANGER"));

        response.EnsureSuccessStatusCode();

        DiscoveredDevice? pending = await factory.WithDbAsync(async db =>
            await db.Set<DiscoveredDevice>()
                .AsNoTracking()
                .FirstOrDefaultAsync(device => device.Hostname == "AG-E2E-STRANGER"));

        // Automatic creation from network discovery fills a register with
        // plausible duplicates, and a register nobody trusts is the same as no
        // register. It goes to a person instead.
        pending.ShouldNotBeNull();

        (await factory.WithDbAsync(async db => await db.Set<Asset>().CountAsync()))
            .ShouldBe(assetsBefore);
    }

    [Fact]
    public async Task AHeartbeat_ReachesTheHealthRowAtTheFiguresTheAlertsRead()
    {
        int assetId = await ArrangeAssetAsync("AG-E2E-HB", "SER-E2E-HB");

        MonitoringSnapshot reading = new()
        {
            Hostname = "AG-E2E-HB-HOST",
            BiosSerialNumber = "SER-E2E-HB",
            CpuUsagePercent = 12.75m,
            MemoryUsagePercent = 63.5m,
            UptimeHours = 742.6m,
            LoggedInUser = "fujitec\\suresh.k",
        };

        reading.Drives.Add(new DriveUsage { Drive = "C:", UsedPercent = 91.75m });

        using HttpClient agent = await AgentClientAsync("e2e-heartbeat");

        using HttpResponseMessage response = await agent.PostAsJsonAsync(
            Url("/api/agent/heartbeat"), reading.ToRequest());

        response.EnsureSuccessStatusCode();

        AssetHealth? health = await factory.WithDbAsync(async db =>
            await db.Set<AssetHealth>()
                .AsNoTracking()
                .FirstOrDefaultAsync(row => row.AssetId == assetId));

        health.ShouldNotBeNull();

        // 91.75% used is over the 90% low-disk threshold. A zero here — which is
        // what a mis-bound payload produces — reads as an empty disk and clears
        // an alert that is still true.
        health.SystemDrivePercent.ShouldBe(91.75m);
        health.CpuPercent.ShouldBe(12.75m);
        health.MemoryPercent.ShouldBe(63.5m);

        // Truncated rather than rounded, so a machine at 742.6 hours is not
        // reported as having crossed a threshold it has not.
        health.UptimeHours.ShouldBe(742);
    }

    private Task<HttpResponseMessage> PostInventoryAsync(HttpClient agent, AssetInventory inventory) =>
        agent.PostAsJsonAsync(Url("/api/agent/inventory"), inventory.ToRequest());

    /// <summary>A snapshot shaped the way the collectors build one.</summary>
    private static AssetInventory Snapshot(string hostname, string serial)
    {
        AssetInventory inventory = new()
        {
            Hostname = hostname,
            Hardware =
            {
                Manufacturer = "Dell Inc.",
                Model = "Latitude 5440",
                BiosSerialNumber = serial,
                SystemType = "Laptop",
                ProcessorName = "13th Gen Intel Core i7-1355U",
                TotalMemoryGB = 15.87m,
                TotalStorageGB = 512m,
            },
            Os =
            {
                Caption = "Microsoft Windows 11 Pro",
                BuildNumber = "22631",
                Architecture = "64-bit",
            },
            Battery = new BatteryInfo { HealthPercent = 94.5m },
        };

        inventory.Software.Add(new InstalledSoftware
        {
            Name = "Microsoft 365 Apps",
            Version = "16.0.17328",
            Publisher = "Microsoft Corporation",
        });

        inventory.AntivirusProducts.Add("Windows Defender");

        return inventory;
    }

    private async Task<HttpClient> AgentClientAsync(string keyName)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        AgentApiKeyAuthenticator authenticator =
            scope.ServiceProvider.GetRequiredService<AgentApiKeyAuthenticator>();

        IssuedAgentKey issued = await authenticator.IssueAsync(keyName, CancellationToken.None);

        HttpClient client = factory.CreateAnonymousClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", issued.PlaintextKey);

        return client;
    }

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

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
