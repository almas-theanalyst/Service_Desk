namespace AMS.Api.Modules.Discovery.Contracts;

/// <summary>What one alerting run raised.</summary>
public sealed record HealthAlertRunResult(int DevicesAlerting, int NotificationsRaised);

/// <summary>What one purge removed.</summary>
public sealed record HealthHistoryPurgeResult(int RowsRemoved);

/// <summary>
/// Raises notifications for machines currently in trouble.
/// </summary>
/// <remarks>
/// Published because the worker schedules it, and the worker is a different
/// assembly. Same rule as every other cross-boundary call: the scheduler gets an
/// interface, and the rule itself stays inside the module that owns the data.
/// </remarks>
public interface IDeviceHealthAlerting
{
    Task<HealthAlertRunResult> RunAsync(CancellationToken cancellationToken);
}

/// <summary>Trims health history past its retention window.</summary>
public interface IHealthHistoryPurge
{
    Task<HealthHistoryPurgeResult> RunAsync(CancellationToken cancellationToken);
}
