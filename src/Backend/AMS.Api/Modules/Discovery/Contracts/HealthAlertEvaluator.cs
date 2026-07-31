namespace AMS.Api.Modules.Discovery.Contracts;

/// <summary>What a health reading is warning about.</summary>
public enum HealthAlertKind
{
    LowDisk = 0,
    HighMemory = 1,
    NoRecentReboot = 2,
    AgentSilent = 3,
}

/// <summary>One thing wrong with one machine, and how to say it.</summary>
public sealed record HealthAlert(HealthAlertKind Kind, string Message);

/// <summary>
/// Turns a health reading into the alerts worth raising.
/// </summary>
/// <remarks>
/// Pure, and shared by the device screen, the health report and the worker job
/// that raises tickets. One rule set in one place: a screen and an alerting job
/// that disagree about what "low disk" means teach people to distrust both.
/// <para>
/// It sits in <c>Contracts</c> rather than <c>Domain</c> because Reporting reads
/// the thresholds too, and a published rule is the only kind another module is
/// allowed to depend on.
/// </para>
/// <para>
/// Thresholds live here rather than in the database because they get tuned in
/// the first week of any rollout, and a stored flag would need every row
/// rewritten to change one number.
/// </para>
/// </remarks>
public static class HealthAlertEvaluator
{
    /// <summary>
    /// System-drive usage at or above this raises the alert. Windows needs
    /// headroom to stage an update, and a machine that cannot patch itself is a
    /// problem before it is full.
    /// </summary>
    public const decimal LowDiskPercent = 90m;

    public const decimal HighMemoryPercent = 85m;

    /// <summary>Thirty days. Patches that need a reboot are staged, not applied.</summary>
    public const int LongUptimeHours = 24 * 30;

    /// <summary>
    /// Days of silence before a machine is treated as possibly missing. A week
    /// absorbs annual leave and a long weekend; much less and every holiday
    /// fills the report with false positives nobody then reads.
    /// </summary>
    public const int SilentAfterDays = 7;

    /// <summary>Evaluates one reading.</summary>
    /// <param name="systemDrivePercent">Used percentage of the system drive.</param>
    /// <param name="memoryPercent">Used percentage of memory.</param>
    /// <param name="uptimeHours">Hours since the machine last booted.</param>
    /// <param name="lastSeenOnUtc">When the agent last reported.</param>
    /// <param name="utcNow">Now, from the caller's clock.</param>
    public static IReadOnlyCollection<HealthAlert> Evaluate(
        decimal systemDrivePercent,
        decimal memoryPercent,
        int uptimeHours,
        DateTime lastSeenOnUtc,
        DateTime utcNow)
    {
        List<HealthAlert> alerts = [];

        if (systemDrivePercent >= LowDiskPercent)
        {
            alerts.Add(new HealthAlert(
                HealthAlertKind.LowDisk,
                $"System drive is {systemDrivePercent:0.#}% full."));
        }

        if (memoryPercent >= HighMemoryPercent)
        {
            alerts.Add(new HealthAlert(
                HealthAlertKind.HighMemory,
                $"Memory is {memoryPercent:0.#}% used."));
        }

        if (uptimeHours >= LongUptimeHours)
        {
            alerts.Add(new HealthAlert(
                HealthAlertKind.NoRecentReboot,
                $"No reboot for {uptimeHours / 24} days."));
        }

        // Checked last so it reads last: a silent agent's other figures are
        // stale by definition, and listing them above the silence would present
        // week-old numbers as current.
        if (lastSeenOnUtc < utcNow.AddDays(-SilentAfterDays))
        {
            alerts.Add(new HealthAlert(
                HealthAlertKind.AgentSilent,
                $"No report since {lastSeenOnUtc:yyyy-MM-dd}."));
        }

        return alerts;
    }
}
