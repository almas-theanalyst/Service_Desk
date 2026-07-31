using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.Notifications.Data;
using AMS.Api.Modules.Notifications.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace AMS.IntegrationTests.Notifications;

/// <summary>
/// Queueing and draining outbound email.
/// </summary>
/// <remarks>
/// The drain is exercised against a stub sender rather than an SMTP server: what
/// is worth testing here is what happens to the row when a send succeeds, fails
/// once, and fails repeatedly. The socket itself is the one part with nothing to
/// decide.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class EmailOutboxTests(AmsApiFactory factory)
{
    /// <summary>Records what it was asked to send, and fails on demand.</summary>
    private sealed class StubSender(int failFirst = 0) : IEmailSender
    {
        private int attempts;

        public List<string> Sent { get; } = [];

        public Task SendAsync(
            string toAddress,
            string subject,
            string body,
            bool isHtml,
            CancellationToken cancellationToken)
        {
            attempts++;

            if (attempts <= failFirst)
            {
                return Task.FromException(new InvalidOperationException("The mail server said no."));
            }

            Sent.Add(toAddress);

            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Queue_ThenDrain_SendsAndMarksSent()
    {
        long emailId = await QueueAsync("drain.success@example.com", "Queued and sent");

        StubSender sender = new();

        EmailDrainResult result = await DrainAsync(sender);

        result.Sent.ShouldBeGreaterThanOrEqualTo(1);
        sender.Sent.ShouldContain("drain.success@example.com");

        EmailOutbox row = await ReadAsync(emailId);

        row.Status.ShouldBe(EmailStatus.Sent);
        row.SentOnUtc.ShouldNotBeNull();
        row.AttemptCount.ShouldBe(1);
        row.LastError.ShouldBeNull();
    }

    [Fact]
    public async Task Queue_WithNoRecipient_DropsTheMessageRatherThanFailing()
    {
        int before = await factory.WithDbAsync(async db => await db.Set<EmailOutbox>().CountAsync());

        await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
        {
            IEmailDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<IEmailDispatcher>();

            await dispatcher.QueueAsync(
                [new EmailMessage(null, "Nobody", "No recipient"), new EmailMessage("   ", "Nobody", "Blank")],
                CancellationToken.None);

            await scope.ServiceProvider
                .GetRequiredService<AMS.Api.Common.Persistence.AmsDbContext>()
                .SaveChangesAsync();
        }

        int after = await factory.WithDbAsync(async db => await db.Set<EmailOutbox>().CountAsync());

        // An employee with no address on file is normal, not an error. Throwing
        // would fail the allocation that triggered the notification — far worse
        // than somebody not receiving an email they were never going to get.
        after.ShouldBe(before);
    }

    [Fact]
    public async Task Drain_WhenSendingFailsOnce_LeavesItPendingForTheNextRun()
    {
        long emailId = await QueueAsync("drain.retry@example.com", "Retried");

        EmailDrainResult first = await DrainAsync(new StubSender(failFirst: 1));

        first.Failed.ShouldBeGreaterThanOrEqualTo(1);

        EmailOutbox afterFailure = await ReadAsync(emailId);

        // Still pending: one failure is a mail server restarting, and the next
        // run is what covers that.
        afterFailure.Status.ShouldBe(EmailStatus.Pending);
        afterFailure.AttemptCount.ShouldBe(1);
        afterFailure.LastError.ShouldNotBeNullOrWhiteSpace();

        StubSender second = new();

        await DrainAsync(second);

        second.Sent.ShouldContain("drain.retry@example.com");
        (await ReadAsync(emailId)).Status.ShouldBe(EmailStatus.Sent);
    }

    [Fact]
    public async Task Drain_AfterTheAttemptsAreSpent_GivesUpAndStopsPickingItUp()
    {
        long emailId = await QueueAsync("drain.hopeless@example.com", "Never sends");

        for (int run = 0; run < EmailOutboxDrainService.MaxAttempts; run++)
        {
            await DrainAsync(new StubSender(failFirst: int.MaxValue));
        }

        EmailOutbox row = await ReadAsync(emailId);

        row.Status.ShouldBe(EmailStatus.Failed);
        row.AttemptCount.ShouldBe(EmailOutboxDrainService.MaxAttempts);

        // And it is not picked up again. A permanently bad address retried
        // forever fills the log with one failure and hides every other; the fix
        // is a person correcting the address.
        StubSender afterGivingUp = new();

        await DrainAsync(afterGivingUp);

        afterGivingUp.Sent.ShouldBeEmpty();
        (await ReadAsync(emailId)).AttemptCount.ShouldBe(EmailOutboxDrainService.MaxAttempts);
    }

    [Fact]
    public async Task Drain_SendsOldestFirst()
    {
        await QueueAsync("drain.order.old@example.com", "Older", ageMinutes: 60);
        await QueueAsync("drain.order.new@example.com", "Newer", ageMinutes: 1);

        StubSender sender = new();

        await DrainAsync(sender, batchSize: 100);

        int oldIndex = sender.Sent.IndexOf("drain.order.old@example.com");
        int newIndex = sender.Sent.IndexOf("drain.order.new@example.com");

        oldIndex.ShouldBeGreaterThanOrEqualTo(0);
        newIndex.ShouldBeGreaterThanOrEqualTo(0);

        // Oldest first, because a backlog that sends newest-first leaves the
        // messages people are actually waiting on at the back of the queue.
        oldIndex.ShouldBeLessThan(newIndex);
    }

    private async Task<EmailDrainResult> DrainAsync(IEmailSender sender, int batchSize = 50)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        EmailOutboxDrainService drain = new(
            scope.ServiceProvider.GetRequiredService<AMS.Api.Common.Persistence.AmsDbContext>(),
            sender,
            scope.ServiceProvider.GetRequiredService<AMS.Api.Common.Time.IClock>(),
            NullLogger<EmailOutboxDrainService>.Instance);

        return await drain.RunAsync(batchSize, CancellationToken.None);
    }

    private Task<long> QueueAsync(string toAddress, string subject, int ageMinutes = 0) =>
        factory.WithDbAsync(async db =>
        {
            EmailOutbox email = new()
            {
                ToAddress = toAddress,
                Subject = subject,
                Body = "Fixture body",
                Status = EmailStatus.Pending,
                CreatedOnUtc = factory.UtcNow.AddMinutes(-ageMinutes),
            };

            db.Add(email);
            await db.SaveChangesAsync();

            return email.Id;
        });

    private Task<EmailOutbox> ReadAsync(long emailId) =>
        factory.WithDbAsync(async db => await db.Set<EmailOutbox>()
            .AsNoTracking()
            .FirstAsync(row => row.Id == emailId));
}
