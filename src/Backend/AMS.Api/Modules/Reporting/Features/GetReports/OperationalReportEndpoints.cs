using AMS.Api.Common.Auth;
using AMS.Api.Modules.Discovery.Contracts;
using AMS.Api.Modules.Reporting.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace AMS.Api.Modules.Reporting.Features.GetReports;

/// <summary>The worklist reports: what is outstanding, idle, silent or over-installed.</summary>
/// <remarks>
/// Branch-scoped exactly as the dashboard is, and for the same reason: a branch
/// administrator handed the organisation's pending-verification list would spend
/// the cycle chasing assets that are not theirs.
/// </remarks>
internal static class OperationalReportEndpoints
{
    /// <summary>Longest idle window a caller may ask for. Beyond a year the list is the register.</summary>
    private const int MaxIdleDays = 730;

    public static RouteGroupBuilder MapOperationalReports(this RouteGroupBuilder group)
    {
        group.MapGet("/pv-pending", PendingVerificationAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetPendingVerification")
             .WithSummary("Assets the active verification cycle has not reached.");

        group.MapGet("/pv-completion", VerificationCompletionAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetVerificationCompletion")
             .WithSummary("Active-cycle completion percentage per branch.");

        group.MapGet("/active-allocations", ActiveAllocationsAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetActiveAllocations")
             .WithSummary("Assets currently held, with days held and overdue flag.");

        group.MapGet("/asset-value", AssetValueAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetAssetValue")
             .WithSummary("Purchase value and average age by category and branch.");

        group.MapGet("/custom-field/{definitionId:int}", CustomFieldAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetCustomFieldBreakdown")
             .WithSummary("Asset counts grouped by the values of one custom field.");

        group.MapGet("/idle-assets", IdleAssetsAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetIdleAssets")
             .WithSummary("In-stock assets with no movement for a given number of days.");

        group.MapGet("/stale-agents", StaleAgentsAsync)
             .RequireCapability(Capabilities.DeviceView)
             .WithName("GetStaleAgents")
             .WithSummary("Machines that have stopped reporting.");

        group.MapGet("/health-alerts", HealthAlertsAsync)
             .RequireCapability(Capabilities.DeviceView)
             .WithName("GetHealthAlerts")
             .WithSummary("Machines currently breaching a health threshold.");

        group.MapGet("/software-compliance", SoftwareComplianceAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetSoftwareCompliance")
             .WithSummary("Installed seats against licensed seats, including uncatalogued titles.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<PendingVerification>>> PendingVerificationAsync(
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetPendingVerificationAsync([.. caller.BranchIds], caller.HasAllBranches, cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<VerificationCompletion>>> VerificationCompletionAsync(
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetVerificationCompletionAsync([.. caller.BranchIds], caller.HasAllBranches, cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<ActiveAllocation>>> ActiveAllocationsAsync(
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetActiveAllocationsAsync([.. caller.BranchIds], caller.HasAllBranches, cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<AssetValueRow>>> AssetValueAsync(
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetAssetValueAsync([.. caller.BranchIds], caller.HasAllBranches, cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<CustomFieldBreakdown>>> CustomFieldAsync(
        int definitionId,
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetCustomFieldBreakdownAsync(
                definitionId,
                [.. caller.BranchIds],
                caller.HasAllBranches,
                cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<IdleAsset>>> IdleAssetsAsync(
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken,
        [FromQuery] int idleDays = 90) =>
        TypedResults.Ok(await reports
            .GetIdleAssetsAsync(
                Math.Clamp(idleDays, 1, MaxIdleDays),
                [.. caller.BranchIds],
                caller.HasAllBranches,
                cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<StaleAgent>>> StaleAgentsAsync(
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken,
        [FromQuery] int? silentDays = null) =>
        TypedResults.Ok(await reports
            .GetStaleAgentsAsync(
                Math.Clamp(silentDays ?? HealthAlertEvaluator.SilentAfterDays, 1, MaxIdleDays),
                [.. caller.BranchIds],
                caller.HasAllBranches,
                cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<HealthAlertRow>>> HealthAlertsAsync(
        OperationalReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetHealthAlertsAsync(
                HealthAlertEvaluator.LowDiskPercent,
                HealthAlertEvaluator.HighMemoryPercent,
                HealthAlertEvaluator.LongUptimeHours,
                [.. caller.BranchIds],
                caller.HasAllBranches,
                cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<SoftwareComplianceRow>>> SoftwareComplianceAsync(
        OperationalReportQueries reports,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetSoftwareComplianceAsync(cancellationToken)
            .ConfigureAwait(false));
}
