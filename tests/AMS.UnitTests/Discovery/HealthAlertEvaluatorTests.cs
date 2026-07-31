using AMS.Api.Modules.Discovery.Contracts;
using Shouldly;

namespace AMS.UnitTests.Discovery;

/// <summary>
/// The thresholds, at their boundaries.
/// </summary>
/// <remarks>
/// Every one of these is an at-or-above comparison, and every off-by-one in an
/// alerting rule shows up the same way: the alert that never fires, or the one
/// that fires for everything. Both end with people ignoring the screen, so the
/// boundary itself is pinned rather than a comfortable value either side of it.
/// </remarks>
public sealed class HealthAlertEvaluatorTests
{
    private static readonly DateTime Now = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Evaluate_HealthyMachine_RaisesNothing()
    {
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            systemDrivePercent: 40m,
            memoryPercent: 55m,
            uptimeHours: 30,
            lastSeenOnUtc: Now.AddMinutes(-10),
            utcNow: Now);

        alerts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(89.9, false)]
    [InlineData(90.0, true)]
    [InlineData(99.5, true)]
    public void Evaluate_LowDisk_FiresAtNinetyPercent(decimal drivePercent, bool expected)
    {
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            drivePercent, 10m, 1, Now, Now);

        alerts.Any(alert => alert.Kind == HealthAlertKind.LowDisk).ShouldBe(expected);
    }

    [Theory]
    [InlineData(84.9, false)]
    [InlineData(85.0, true)]
    public void Evaluate_HighMemory_FiresAtEightyFivePercent(decimal memoryPercent, bool expected)
    {
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            10m, memoryPercent, 1, Now, Now);

        alerts.Any(alert => alert.Kind == HealthAlertKind.HighMemory).ShouldBe(expected);
    }

    [Theory]
    [InlineData(719, false)]
    [InlineData(720, true)]
    public void Evaluate_NoRecentReboot_FiresAtThirtyDays(int uptimeHours, bool expected)
    {
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            10m, 10m, uptimeHours, Now, Now);

        alerts.Any(alert => alert.Kind == HealthAlertKind.NoRecentReboot).ShouldBe(expected);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(7, false)]
    [InlineData(8, true)]
    public void Evaluate_AgentSilent_FiresPastSevenDays(int daysAgo, bool expected)
    {
        // Exactly seven days is not yet silent: the comparison is strictly
        // less-than, so a machine that reported a week ago to the second is
        // still inside the window rather than on the wrong side of it.
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            10m, 10m, 1, Now.AddDays(-daysAgo), Now);

        alerts.Any(alert => alert.Kind == HealthAlertKind.AgentSilent).ShouldBe(expected);
    }

    [Fact]
    public void Evaluate_SeveralProblems_RaisesEachOnce()
    {
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            systemDrivePercent: 97m,
            memoryPercent: 92m,
            uptimeHours: 1000,
            lastSeenOnUtc: Now.AddDays(-30),
            utcNow: Now);

        alerts.Count.ShouldBe(4);
        alerts.Select(alert => alert.Kind).ShouldBeUnique();
    }

    [Fact]
    public void Evaluate_SilentAgent_ReadsLast()
    {
        // The order is part of the contract. A silent agent's other figures are
        // stale by definition, so listing them above the silence would present
        // week-old numbers as though they were current.
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            97m, 92m, 1000, Now.AddDays(-30), Now);

        alerts.Last().Kind.ShouldBe(HealthAlertKind.AgentSilent);
    }

    [Fact]
    public void Evaluate_Messages_CarryTheNumberThatTriggeredThem()
    {
        // An alert that says "low disk" without saying how low is a prompt to go
        // and look it up, which is the step people skip.
        IReadOnlyCollection<HealthAlert> alerts = HealthAlertEvaluator.Evaluate(
            93.5m, 10m, 1, Now, Now);

        alerts.Single().Message.ShouldContain("93.5");
    }
}
