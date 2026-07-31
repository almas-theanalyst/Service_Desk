namespace AMS.Api.Modules.Notifications.Contracts;

/// <summary>One email to queue.</summary>
/// <param name="ToAddress">Recipient. Entries with no address are dropped.</param>
/// <param name="Subject">Subject line.</param>
/// <param name="Body">Body, plain text unless <paramref name="IsHtml"/> is set.</param>
/// <param name="IsHtml">Whether the body is HTML.</param>
public sealed record EmailMessage(string? ToAddress, string Subject, string Body, bool IsHtml = false);

/// <summary>
/// Queues outbound email.
/// </summary>
/// <remarks>
/// Adds rows and never saves, exactly like <see cref="INotificationWriter"/>: an
/// email about an approval commits with the approval or not at all. Sending
/// happens later, in the drain — nobody should wait on SMTP to learn whether
/// their allocation went through, and an approval must not fail because a mail
/// server is down.
/// </remarks>
public interface IEmailDispatcher
{
    /// <summary>Queues messages. Silently drops any with no recipient address.</summary>
    Task QueueAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken);
}
