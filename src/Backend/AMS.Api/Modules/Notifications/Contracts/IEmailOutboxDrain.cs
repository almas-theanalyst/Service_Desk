namespace AMS.Api.Modules.Notifications.Contracts;

/// <summary>What one drain run did.</summary>
public sealed record EmailDrainResult(int Sent, int Failed);

/// <summary>Sends what the outbox holds, in bounded batches.</summary>
/// <remarks>
/// Bounded because a backlog after a mail-server outage is exactly when the
/// queue is longest, and one unbounded run would hold a connection open for as
/// long as it took to clear it.
/// </remarks>
public interface IEmailOutboxDrain
{
    /// <summary>Sends up to <paramref name="batchSize"/> messages, oldest first.</summary>
    Task<EmailDrainResult> RunAsync(int batchSize, CancellationToken cancellationToken);
}
