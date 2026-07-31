using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.Notifications.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Notifications.Data;

/// <summary>Implements the queue port.</summary>
internal sealed class EmailDispatcher(AmsDbContext db, IClock clock) : IEmailDispatcher
{
    public Task QueueAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(messages);

        foreach (EmailMessage message in messages)
        {
            if (string.IsNullOrWhiteSpace(message.ToAddress))
            {
                // An employee with no email address on file is normal, not an
                // error. Throwing here would fail the allocation that triggered
                // the notification, which is a far worse outcome than a person
                // not receiving an email they were never going to receive.
                continue;
            }

            db.Add(new EmailOutbox
            {
                ToAddress = message.ToAddress,
                Subject = message.Subject,
                Body = message.Body,
                IsHtml = message.IsHtml,
                Status = EmailStatus.Pending,
                CreatedOnUtc = clock.UtcNow,
            });
        }

        // No SaveChanges. The caller owns the transaction, so the email commits
        // with the thing it is about.
        return Task.CompletedTask;
    }
}

/// <summary>Sends one message. Implemented over SMTP; swapped in tests.</summary>
public interface IEmailSender
{
    Task SendAsync(string toAddress, string subject, string body, bool isHtml, CancellationToken cancellationToken);
}

/// <summary>
/// Sends what is queued.
/// </summary>
/// <remarks>
/// Each message is marked as it goes rather than at the end of the batch. A
/// crash half way through a batch marked at the end would leave messages that
/// were sent still flagged pending, and the next run sends them again — people
/// receiving the same alert three times stop reading any of them.
/// </remarks>
internal sealed class EmailOutboxDrainService(
    AmsDbContext db,
    IEmailSender sender,
    IClock clock,
    ILogger<EmailOutboxDrainService> logger) : IEmailOutboxDrain
{
    /// <summary>
    /// Attempts before a message is given up on.
    /// </summary>
    /// <remarks>
    /// A permanently bad address retried forever fills the log with one failure
    /// and hides every other. Five attempts covers a mail server restart; past
    /// that the fix is a person correcting the address.
    /// </remarks>
    public const int MaxAttempts = 5;

    public async Task<EmailDrainResult> RunAsync(int batchSize, CancellationToken cancellationToken)
    {
        List<EmailOutbox> pending = await db.Set<EmailOutbox>()
            .Where(email => email.Status == EmailStatus.Pending && email.AttemptCount < MaxAttempts)
            .OrderBy(email => email.CreatedOnUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        int sent = 0;
        int failed = 0;

        foreach (EmailOutbox email in pending)
        {
            email.AttemptCount++;

            try
            {
                await sender.SendAsync(
                    email.ToAddress,
                    email.Subject,
                    email.Body,
                    email.IsHtml,
                    cancellationToken).ConfigureAwait(false);

                email.Status = EmailStatus.Sent;
                email.SentOnUtc = clock.UtcNow;
                email.LastError = null;

                sent++;
            }
#pragma warning disable CA1031 // One unsendable message must not stop the batch.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                // Deliberately broad: an SMTP library throws socket errors,
                // authentication errors, protocol errors and its own exception
                // types, and every one of them means the same thing here — this
                // message did not go, try the next.
                logger.LogWarning(
                    exception,
                    "Sending email {EmailId} to {Recipient} failed on attempt {Attempt}.",
                    email.Id,
                    email.ToAddress,
                    email.AttemptCount);

                email.LastError = exception.Message.Length > 500
                    ? exception.Message[..500]
                    : exception.Message;

                // Failed only once the attempts are spent. Left pending it gets
                // another go on the next run, which is what covers a mail server
                // that was simply restarting.
                if (email.AttemptCount >= MaxAttempts)
                {
                    email.Status = EmailStatus.Failed;
                }

                failed++;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new EmailDrainResult(sent, failed);
    }
}
