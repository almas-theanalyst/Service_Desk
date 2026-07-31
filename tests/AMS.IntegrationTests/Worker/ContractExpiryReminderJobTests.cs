using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Contracts.Domain;
using AMS.IntegrationTests.Infrastructure;
using AMS.Worker.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace AMS.IntegrationTests.Worker;

/// <summary>
/// The nightly reminder that a contract is running out.
/// </summary>
/// <remarks>
/// The only scheduled job with a decision in it, and the one whose failure mode
/// is worst in both directions. Missing a reminder loses the renewal window on
/// cover somebody is relying on. Sending it twice is not harmless either — the
/// second copy is what teaches people to ignore the first, and after that the
/// reminders stop working whether or not they arrive.
/// <para>
/// Hangfire makes no once-only promise: a job can run twice after a restart, or
/// on two instances at once. Idempotence is therefore a property of the job
/// rather than of the scheduler, and that is what these assert.
/// </para>
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class ContractExpiryReminderJobTests(AmsApiFactory factory)
{
    [Theory]
    [InlineData(60)]
    [InlineData(30)]
    [InlineData(15)]
    [InlineData(7)]
    public async Task AContractExpiringOnAThreshold_IsWarnedOnce(int daysAhead)
    {
        int contractId = await ArrangeContractAsync($"CX-{daysAhead}", daysAhead);

        await RunAsync();

        int reminders = await CountRemindersAsync(contractId, daysAhead);

        // Four thresholds, because one warning at seven days is not enough
        // notice to retender and four at sixty is nagging.
        reminders.ShouldBe(1);
    }

    [Fact]
    public async Task RunningTwice_DoesNotWarnTwice()
    {
        int contractId = await ArrangeContractAsync("CX-TWICE", 30);

        await RunAsync();
        await RunAsync();

        // The unique index is the guarantee; the query that reads the log is
        // what stops the job reaching it. Both matter — relying on the index
        // alone would make the second run throw rather than do nothing.
        (await CountRemindersAsync(contractId, 30)).ShouldBe(1);
    }

    [Fact]
    public async Task AContractBetweenThresholds_IsNotWarnedYet()
    {
        int contractId = await ArrangeContractAsync("CX-BETWEEN", 45);

        await RunAsync();

        // 45 days out is not a threshold. Warning on "less than sixty" would
        // send a reminder every single night from day sixty onwards.
        (await TotalRemindersAsync(contractId)).ShouldBe(0);
    }

    [Fact]
    public async Task AContractAlreadyExpired_IsNotWarned()
    {
        int contractId = await ArrangeContractAsync("CX-EXPIRED", -10);

        await RunAsync();

        // Nothing to warn about. The expiry report is where a lapsed contract
        // belongs, and a reminder about it arrives too late to act on.
        (await TotalRemindersAsync(contractId)).ShouldBe(0);
    }

    [Fact]
    public async Task AContractCrossingTwoThresholds_GetsBothInTurn()
    {
        int contractId = await ArrangeContractAsync("CX-WALK", 30);

        await RunAsync();

        // The same contract, a fortnight later. Simulated by moving the end date
        // rather than the clock, which the job reads from IClock.
        await factory.WithDbAsync(async db =>
        {
            Contract contract = await db.Set<Contract>().FirstAsync(row => row.Id == contractId);

            contract.EndDate = contract.EndDate.AddDays(-15);

            return await db.SaveChangesAsync();
        });

        await RunAsync();

        // Each threshold is logged separately, so a contract warned at thirty
        // days is still warned again at fifteen. One row per threshold is what
        // makes that possible.
        (await CountRemindersAsync(contractId, 30)).ShouldBe(1);
        (await CountRemindersAsync(contractId, 15)).ShouldBe(1);
    }

    [Fact]
    public async Task TheReminderRecordsTheDayItWasSent()
    {
        int contractId = await ArrangeContractAsync("CX-DATE", 7);

        await RunAsync();

        DateOnly today = factory.Today;

        DateOnly sentOn = await factory.WithDbAsync(async db =>
            await db.Set<ContractReminderLog>()
                .AsNoTracking()
                .Where(log => log.ContractId == contractId)
                .Select(log => log.SentOnDate)
                .FirstAsync());

        // The organisation's calendar day, not the server's instant. A reminder
        // logged against yesterday because the job ran at 00:30 UTC would put
        // the audit trail a day out from what people remember receiving.
        sentOn.ShouldBe(today);
    }

    private async Task RunAsync()
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();

        ContractExpiryReminderJob job = new(
            scope.ServiceProvider.GetRequiredService<AmsDbContext>(),
            scope.ServiceProvider.GetRequiredService<IClock>(),
            NullLogger<ContractExpiryReminderJob>.Instance);

        await job.RunAsync(CancellationToken.None);
    }

    private async Task<int> ArrangeContractAsync(string number, int daysUntilExpiry) =>
        await factory.WithDbAsync(async db =>
        {
            DateOnly end = factory.Today.AddDays(daysUntilExpiry);

            Contract? existing = await db.Set<Contract>()
                .FirstOrDefaultAsync(contract => contract.ContractNumber == number);

            if (existing is not null)
            {
                existing.EndDate = end;
                await db.SaveChangesAsync();

                return existing.Id;
            }

            Contract contract = new()
            {
                ContractNumber = number,
                ContractName = $"Fixture {number}",
                ContractType = ContractType.AMC,
                StartDate = end.AddYears(-1),
                EndDate = end,
            };

            db.Add(contract);
            await db.SaveChangesAsync();

            return contract.Id;
        });

    private async Task<int> CountRemindersAsync(int contractId, int threshold) =>
        await factory.WithDbAsync(async db =>
            await db.Set<ContractReminderLog>()
                .CountAsync(log => log.ContractId == contractId && log.DaysBeforeExpiry == threshold));

    private async Task<int> TotalRemindersAsync(int contractId) =>
        await factory.WithDbAsync(async db =>
            await db.Set<ContractReminderLog>().CountAsync(log => log.ContractId == contractId));
}
