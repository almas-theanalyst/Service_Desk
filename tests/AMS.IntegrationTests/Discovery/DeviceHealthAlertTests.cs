using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Discovery.Contracts;
using AMS.Api.Modules.Discovery.Domain;
using AMS.Api.Modules.Notifications.Domain;
using AMS.Api.Modules.Organization.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AMS.IntegrationTests.Discovery;

/// <summary>
/// The scheduled health work: alerting, and trimming the history.
/// </summary>
/// <remarks>
/// Both run in the worker, but the rules live in the module — so they are tested
/// here, through the module's own services, rather than by starting a scheduler
/// and waiting for a cron to fire.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class DeviceHealthAlertTests(AmsApiFactory factory)
{
    [Fact]
    public async Task Alerting_NotifiesEverySupervisorAboutAMachineInTrouble()
    {
        await TestUsers.CreateAsync(
            factory,
            "health-alert-watcher",
            [TestRoles.SuperAdmin],
            allBranches: true);

        int assetId = await ArrangeAssetAsync("HEALTH-ALERT-0001");

        await ArrangeHealthAsync(assetId, "LT-ALERT-01", systemDrivePercent: 97m);

        HealthAlertRunResult result = await RunAlertingAsync();

        result.DevicesAlerting.ShouldBeGreaterThanOrEqualTo(1);
        result.NotificationsRaised.ShouldBeGreaterThanOrEqualTo(1);

        int watcherId = await factory.WithDbAsync(async db => await db
            .Set<AMS.Api.Modules.Identity.Domain.User>()
            .Where(user => user.Username == "health-alert-watcher")
            .Select(user => user.Id)
            .FirstAsync());

        List<Notification> raised = await factory.WithDbAsync(async db => await db.Set<Notification>()
            .AsNoTracking()
            .Where(row => row.UserId == watcherId && row.DeepLink == $"/devices/{assetId}")
            .ToListAsync());

        // One notification per device per run, listing everything wrong with it.
        // Four separate alerts about the same laptop is how people learn to
        // dismiss the whole category.
        raised.Count.ShouldBe(1);
        raised[0].Text.ShouldContain("97");
        raised[0].Text.ShouldContain("LT-ALERT-01");
    }

    [Fact]
    public async Task Alerting_SaysNothingAboutAHealthyMachine()
    {
        int assetId = await ArrangeAssetAsync("HEALTH-ALERT-0002");

        await ArrangeHealthAsync(
            assetId,
            "LT-HEALTHY-01",
            systemDrivePercent: 30m,
            memoryPercent: 40m,
            uptimeHours: 12);

        await RunAlertingAsync();

        bool anyAbout = await factory.WithDbAsync(async db => await db.Set<Notification>()
            .AnyAsync(row => row.DeepLink == $"/devices/{assetId}"));

        anyAbout.ShouldBeFalse();
    }

    [Fact]
    public async Task Alerting_UsesTheSameThresholdsAsEverythingElse()
    {
        int justUnder = await ArrangeAssetAsync("HEALTH-ALERT-0003");
        int exactly = await ArrangeAssetAsync("HEALTH-ALERT-0004");

        await ArrangeHealthAsync(
            justUnder,
            "LT-EDGE-UNDER",
            systemDrivePercent: HealthAlertEvaluator.LowDiskPercent - 0.1m);

        await ArrangeHealthAsync(
            exactly,
            "LT-EDGE-AT",
            systemDrivePercent: HealthAlertEvaluator.LowDiskPercent);

        await RunAlertingAsync();

        await factory.WithDbAsync(async db =>
        {
            (await db.Set<Notification>().AnyAsync(row => row.DeepLink == $"/devices/{justUnder}"))
                .ShouldBeFalse();

            (await db.Set<Notification>().AnyAsync(row => row.DeepLink == $"/devices/{exactly}"))
                .ShouldBeTrue();

            return true;
        });
    }

    [Fact]
    public async Task Purge_RemovesHistoryPastRetentionAndKeepsTheRest()
    {
        int assetId = await ArrangeAssetAsync("HEALTH-PURGE-0001");

        await ArrangeHistoryAsync(assetId, ageDays: 120);
        await ArrangeHistoryAsync(assetId, ageDays: 91);
        await ArrangeHistoryAsync(assetId, ageDays: 10);

        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            IHealthHistoryPurge purge = scope.ServiceProvider.GetRequiredService<IHealthHistoryPurge>();

            HealthHistoryPurgeResult result = await purge.RunAsync(CancellationToken.None);

            result.RowsRemoved.ShouldBeGreaterThanOrEqualTo(2);
        }

        List<AssetHealthHistory> remaining = await factory.WithDbAsync(async db =>
            await db.Set<AssetHealthHistory>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId)
                .ToListAsync());

        // Ninety days is enough to see a trend. What survives is what is still
        // inside that window, and nothing older.
        remaining.Count.ShouldBe(1);
        remaining[0].CapturedOnUtc.ShouldBeGreaterThan(factory.UtcNow.AddDays(-90));
    }

    private async Task<HealthAlertRunResult> RunAlertingAsync()
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        IDeviceHealthAlerting alerting = scope.ServiceProvider.GetRequiredService<IDeviceHealthAlerting>();

        return await alerting.RunAsync(CancellationToken.None);
    }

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
                AssetName = $"Health fixture {assetNumber}",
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

    private Task<int> ArrangeHealthAsync(
        int assetId,
        string hostname,
        decimal systemDrivePercent = 20m,
        decimal memoryPercent = 20m,
        int uptimeHours = 5) =>
        factory.WithDbAsync(async db =>
        {
            db.Add(new AssetHealth
            {
                AssetId = assetId,
                Hostname = hostname,
                CpuPercent = 10m,
                MemoryPercent = memoryPercent,
                SystemDrivePercent = systemDrivePercent,
                UptimeHours = uptimeHours,
                LastSeenOnUtc = factory.UtcNow.AddMinutes(-1),
            });

            return await db.SaveChangesAsync();
        });

    private Task<int> ArrangeHistoryAsync(int assetId, int ageDays) =>
        factory.WithDbAsync(async db =>
        {
            db.Add(new AssetHealthHistory
            {
                AssetId = assetId,
                CpuPercent = 10m,
                MemoryPercent = 20m,
                SystemDrivePercent = 30m,
                CapturedOnUtc = factory.UtcNow.AddDays(-ageDays),
            });

            return await db.SaveChangesAsync();
        });
}
