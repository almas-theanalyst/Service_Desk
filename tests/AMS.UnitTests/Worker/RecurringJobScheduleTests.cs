using System.Reflection;
using Cronos;
using AMS.Worker.Jobs;
using Shouldly;

namespace AMS.UnitTests.Worker;

/// <summary>
/// The schedule itself, which nothing else checks.
/// </summary>
/// <remarks>
/// Every one of these fails silently. A cron expression Hangfire cannot parse
/// throws at registration on a service that starts, logs, and then never fires
/// that job again. A duplicated identifier means one registration quietly
/// overwrites another, so a job that appears in the code never runs. A changed
/// identifier orphans the old registration, which keeps running the old code's
/// schedule from the database until somebody notices two of them.
/// <para>
/// None of that shows up in a test of what a job does, which is why this file
/// tests the wiring rather than the work.
/// </para>
/// </remarks>
public sealed class RecurringJobScheduleTests
{
    /// <summary>Every job the worker schedules, with the identity and cron it registers under.</summary>
    public static TheoryData<string, string, string> Schedule() => new()
    {
        { nameof(ContractExpiryReminderJob), ContractExpiryReminderJob.Id, ContractExpiryReminderJob.Cron },
        { nameof(SapOutboundDrainJob), SapOutboundDrainJob.Id, SapOutboundDrainJob.Cron },
        { nameof(SapAssetPullJob), SapAssetPullJob.Id, SapAssetPullJob.Cron },
        { nameof(DeviceHealthAlertJob), DeviceHealthAlertJob.Id, DeviceHealthAlertJob.Cron },
        { nameof(HealthHistoryPurgeJob), HealthHistoryPurgeJob.Id, HealthHistoryPurgeJob.Cron },
        { nameof(EmailOutboxDrainJob), EmailOutboxDrainJob.Id, EmailOutboxDrainJob.Cron },
    };

    [Theory]
    [MemberData(nameof(Schedule))]
    public void EveryJob_HasACronHangfireCanParse(string name, string id, string cron)
    {
        _ = name;
        _ = id;

        // Hangfire parses at registration, on a service that otherwise starts
        // cleanly. A typo here is a job that never runs and never complains.
        CronExpression parsed = Should.NotThrow(() => CronExpression.Parse(cron));

        parsed.ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(Schedule))]
    public void EveryJob_ActuallyFiresWithinTheNextDay(string name, string id, string cron)
    {
        _ = name;
        _ = id;

        DateTime from = new(2026, 7, 30, 0, 0, 0, DateTimeKind.Utc);

        DateTime? next = CronExpression.Parse(cron).GetNextOccurrence(from);

        // A syntactically valid expression can still describe a moment that
        // never arrives — 31 February being the classic. Every one of these is
        // meant to run at least daily.
        next.ShouldNotBeNull();
        next.Value.ShouldBeLessThan(from.AddDays(1).AddMinutes(1));
    }

    [Fact]
    public void JobIdentifiers_AreUnique()
    {
        string[] ids = [.. Schedule().Select(row => (string)row[1]!)];

        // Registration is AddOrUpdate keyed on the identifier. Two jobs sharing
        // one means the second silently replaces the first, and the replaced
        // job disappears from the schedule while remaining in the code.
        ids.Distinct(StringComparer.Ordinal).Count().ShouldBe(ids.Length);
    }

    [Fact]
    public void JobIdentifiers_AreNamespacedByTheirModule()
    {
        foreach (string id in Schedule().Select(row => (string)row[1]!))
        {
            // "sap:asset-pull" rather than "AssetPull". The Hangfire dashboard
            // is a flat list, and an operator reading it at 3am should be able
            // to tell which part of the system a job belongs to.
            id.ShouldContain(":");
            id.ShouldBe(id.ToLowerInvariant());
        }
    }

    [Fact]
    public void EveryRecurringJobInTheAssembly_IsOnTheSchedule()
    {
        string[] scheduled = [.. Schedule().Select(row => (string)row[0]!)];

        List<string> implemented =
        [
            .. typeof(EmailOutboxDrainJob).Assembly
                .GetTypes()
                .Where(type => typeof(IRecurringJob).IsAssignableFrom(type))
                .Where(type => type is { IsInterface: false, IsAbstract: false })
                .Select(type => type.Name)
        ];

        // A job written and never registered is dead code that looks live. This
        // catches the one thing reading Program.cs cannot: something added to
        // the Jobs folder and forgotten.
        implemented.ShouldBe(scheduled, ignoreOrder: true);
    }

    [Fact]
    public void EveryScheduledJob_ExposesTheEntryPointHangfireCalls()
    {
        foreach (Type type in typeof(EmailOutboxDrainJob).Assembly
            .GetTypes()
            .Where(type => typeof(IRecurringJob).IsAssignableFrom(type) && !type.IsInterface))
        {
            MethodInfo? run = type.GetMethod(
                nameof(IRecurringJob.RunAsync),
                BindingFlags.Public | BindingFlags.Instance);

            // Hangfire builds an expression tree against a public method. A job
            // whose RunAsync is not public fails at registration rather than at
            // compile time.
            run.ShouldNotBeNull();
            run.ReturnType.ShouldBe(typeof(Task));
        }
    }

    [Fact]
    public void TheEmailDrain_RunsFarMoreOftenThanTheNightlyJobs()
    {
        DateTime from = new(2026, 7, 30, 12, 0, 0, DateTimeKind.Utc);

        DateTime drain = CronExpression.Parse(EmailOutboxDrainJob.Cron)
            .GetNextOccurrence(from)!.Value;

        DateTime pull = CronExpression.Parse(SapAssetPullJob.Cron)
            .GetNextOccurrence(from)!.Value;

        // An email about an approval is worth little an hour after the approval.
        // If these ever converge, notifications have quietly become a batch job.
        (drain - from).ShouldBeLessThan(TimeSpan.FromMinutes(2));
        (pull - from).ShouldBeGreaterThan(TimeSpan.FromHours(1));
    }
}
