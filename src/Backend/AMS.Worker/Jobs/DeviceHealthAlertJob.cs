using AMS.Api.Modules.Discovery.Contracts;

namespace AMS.Worker.Jobs;

/// <summary>
/// Notifies the people who can act on a machine in trouble.
/// </summary>
/// <remarks>
/// Hourly. A disk filling up is a problem measured in days, so alerting every
/// five minutes would only mean the same laptop reported twelve times before
/// anybody read the first one.
/// </remarks>
internal sealed class DeviceHealthAlertJob(
    IDeviceHealthAlerting alerts,
    ILogger<DeviceHealthAlertJob> logger) : IRecurringJob
{
    public const string Id = "discovery:health-alerts";

    public const string Cron = "0 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        HealthAlertRunResult result = await alerts.RunAsync(cancellationToken).ConfigureAwait(false);

        if (result.DevicesAlerting > 0)
        {
            logger.LogInformation(
                "{Devices} devices alerting; {Notifications} notifications raised.",
                result.DevicesAlerting,
                result.NotificationsRaised);
        }
    }
}

/// <summary>
/// Trims the health history.
/// </summary>
/// <remarks>
/// Nightly, and the only job in the system that deletes anything. Every machine
/// writes a row every few minutes, so this is the one table that would otherwise
/// grow without bound.
/// </remarks>
internal sealed class HealthHistoryPurgeJob(
    IHealthHistoryPurge purge,
    ILogger<HealthHistoryPurgeJob> logger) : IRecurringJob
{
    public const string Id = "discovery:health-history-purge";

    /// <summary>03:30, after the SAP pull and well away from any working hour.</summary>
    public const string Cron = "30 3 * * *";

    /// <summary>Mirrors the module's own retention window, for the log line.</summary>
    private const int RetentionDays = 90;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        HealthHistoryPurgeResult result = await purge.RunAsync(cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Purged {Rows} health history rows older than {Days} days.",
            result.RowsRemoved,
            RetentionDays);
    }
}
