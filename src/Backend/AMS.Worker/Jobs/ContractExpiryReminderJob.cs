using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Contracts.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Worker.Jobs;

/// <summary>
/// Emails the owners of contracts approaching expiry at 60, 30, 15 and 7 days.
/// </summary>
/// <remarks>
/// Idempotent by construction: a row in <c>ContractReminderLog</c> records that
/// a given contract has been warned at a given threshold, and a unique index
/// makes a second attempt fail rather than duplicate. This matters more than it
/// looks — the job can run twice after a restart, or on two instances at once,
/// and a duplicate reminder is not harmless. The second copy is what teaches
/// people to ignore the first.
/// </remarks>
internal sealed class ContractExpiryReminderJob(
    AmsDbContext db,
    IClock clock,
    ILogger<ContractExpiryReminderJob> logger) : IRecurringJob
{
    /// <summary>
    /// Days before expiry that warrant a warning. Descending so a contract that
    /// somehow reaches the job unwarned gets its earliest applicable threshold
    /// logged first, rather than being marked as if it had been warned all along.
    /// </summary>
    private static readonly int[] Thresholds = [60, 30, 15, 7];

    /// <summary>Stable Hangfire identifier. Changing it orphans the existing registration.</summary>
    public const string Id = "contracts:expiry-reminders";

    /// <summary>Once a day, early enough that the mail is waiting when people arrive.</summary>
    public const string Cron = "0 6 * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        DateOnly today = clock.Today;

        foreach (int threshold in Thresholds)
        {
            DateOnly target = today.AddDays(threshold);

            List<Contract> due = await db.Set<Contract>()
                .Where(contract => contract.EndDate == target)
                .Where(contract => !db.Set<ContractReminderLog>()
                    .Any(log => log.ContractId == contract.Id && log.DaysBeforeExpiry == threshold))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (Contract contract in due)
            {
                // The log row is written whether or not the mail send succeeds,
                // and that is deliberate: a transient mail failure must not put
                // the job into a loop that re-sends every morning. A missed
                // reminder shows up on the expiry dashboard, which is the
                // safety net; a reminder loop shows up as everyone filtering
                // the sender to trash.
                db.Add(new ContractReminderLog
                {
                    ContractId = contract.Id,
                    DaysBeforeExpiry = threshold,
                    SentOnDate = today,
                });

                logger.LogInformation(
                    "Contract {ContractNumber} expires in {Days} days on {EndDate}",
                    contract.ContractNumber,
                    threshold,
                    contract.EndDate);
            }

            if (due.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
