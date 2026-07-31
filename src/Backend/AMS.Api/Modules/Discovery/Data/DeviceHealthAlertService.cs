using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Discovery.Contracts;
using AMS.Api.Modules.Discovery.Domain;
using AMS.Api.Modules.Identity.Contracts;
using AMS.Api.Modules.Notifications.Contracts;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Discovery.Data;

/// <summary>
/// Turns health readings into notifications for the people who can act on them.
/// </summary>
/// <remarks>
/// Lives in the module rather than in the worker so the rule and the data stay
/// together: the worker's job is scheduling, and a job that reached into
/// <c>Discovery.Domain</c> directly would be the module boundary broken by the
/// one caller nothing tests.
/// <para>
/// One notification per device per run, listing everything wrong with it.
/// Four separate alerts about the same laptop is how people learn to dismiss
/// the whole category.
/// </para>
/// </remarks>
internal sealed class DeviceHealthAlertService(
    AmsDbContext db,
    IAssetDescriptorReads assets,
    IUserDirectory users,
    INotificationWriter notifications,
    IClock clock,
    ILogger<DeviceHealthAlertService> logger) : IDeviceHealthAlerting
{
    public async Task<HealthAlertRunResult> RunAsync(CancellationToken cancellationToken)
    {
        DateTime now = clock.UtcNow;

        List<AssetHealth> health = await db.Set<AssetHealth>()
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        List<(int AssetId, string Hostname, IReadOnlyCollection<HealthAlert> Alerts)> alerting =
        [
            .. health
                .Select(row => (
                    row.AssetId,
                    row.Hostname,
                    Alerts: HealthAlertEvaluator.Evaluate(
                        row.SystemDrivePercent,
                        row.MemoryPercent,
                        row.UptimeHours,
                        row.LastSeenOnUtc,
                        now)))
                .Where(row => row.Alerts.Count > 0)
        ];

        if (alerting.Count == 0)
        {
            return new HealthAlertRunResult(0, 0);
        }

        IReadOnlyCollection<int> recipients = await users
            .GetUserIdsWithCapabilityAsync(Capabilities.DeviceView, cancellationToken)
            .ConfigureAwait(false);

        if (recipients.Count == 0)
        {
            // Nothing to do, and worth saying: an estate full of alerts and
            // nobody holding the capability to see them is a configuration
            // problem that otherwise looks like silence.
            logger.LogWarning(
                "{Count} devices are alerting but no user holds {Capability}.",
                alerting.Count,
                Capabilities.DeviceView);

            return new HealthAlertRunResult(alerting.Count, 0);
        }

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([.. alerting.Select(row => row.AssetId)], cancellationToken)
            .ConfigureAwait(false);

        List<NotificationEntry> entries = [];

        foreach ((int assetId, string hostname, IReadOnlyCollection<HealthAlert> alerts) in alerting)
        {
            string assetNumber = descriptors.GetValueOrDefault(assetId)?.AssetNumber ?? hostname;
            string text = $"{assetNumber} ({hostname}): {string.Join(" ", alerts.Select(alert => alert.Message))}";

            entries.AddRange(recipients.Select(userId => new NotificationEntry(
                userId,
                text.Length > 500 ? text[..500] : text,
                $"/devices/{assetId}")));
        }

        await notifications.WriteAsync(entries, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new HealthAlertRunResult(alerting.Count, entries.Count);
    }
}

/// <summary>
/// Trims the health history.
/// </summary>
/// <remarks>
/// Every machine writes a row every few minutes, so the table grows by millions
/// a month and is the only one in the system that will. Ninety days is enough to
/// see a trend and to answer "was it like this last quarter"; keeping it forever
/// buys nothing and eventually makes the database restore the slow part of a
/// disaster recovery.
/// </remarks>
internal sealed class HealthHistoryPurgeService(AmsDbContext db, IClock clock) : IHealthHistoryPurge
{
    public const int RetentionDays = 90;

    public async Task<HealthHistoryPurgeResult> RunAsync(CancellationToken cancellationToken)
    {
        DateTime cutoff = clock.UtcNow.AddDays(-RetentionDays);

        // ExecuteDelete, not load-then-remove. Materialising a million rows to
        // delete them would be the job that runs out of memory.
        int removed = await db.Set<AssetHealthHistory>()
            .Where(row => row.CapturedOnUtc < cutoff)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return new HealthHistoryPurgeResult(removed);
    }
}
