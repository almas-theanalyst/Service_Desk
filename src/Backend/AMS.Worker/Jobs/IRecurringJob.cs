namespace AMS.Worker.Jobs;

/// <summary>
/// A job the worker runs on a schedule.
/// </summary>
/// <remarks>
/// The interface exists for the shape and for tests; the schedule itself lives
/// on each implementation as a constant, because Hangfire registers jobs from
/// an expression tree and reads the cron at registration time, not from an
/// instance.
/// </remarks>
internal interface IRecurringJob
{
    /// <summary>Does the work. Must be safe to run twice — Hangfire makes no once-only promise.</summary>
    Task RunAsync(CancellationToken cancellationToken);
}
