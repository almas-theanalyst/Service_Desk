using AMS.Api.Modules.Notifications.Contracts;

namespace AMS.Worker.Jobs;

/// <summary>
/// Sends what the outbox holds.
/// </summary>
/// <remarks>
/// Every minute, because an email about an approval is worth little an hour
/// after the approval. The work is bounded per run, so a backlog drains steadily
/// rather than in one long-running attempt that ties up the mail server.
/// </remarks>
internal sealed class EmailOutboxDrainJob(
    IEmailOutboxDrain drain,
    ILogger<EmailOutboxDrainJob> logger) : IRecurringJob
{
    public const string Id = "notifications:email-drain";

    public const string Cron = "* * * * *";

    /// <summary>Messages per run.</summary>
    private const int BatchSize = 50;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        EmailDrainResult result = await drain.RunAsync(BatchSize, cancellationToken).ConfigureAwait(false);

        if (result.Sent > 0 || result.Failed > 0)
        {
            logger.LogInformation(
                "Email drain sent {Sent} and failed {Failed}.",
                result.Sent,
                result.Failed);
        }
    }
}
