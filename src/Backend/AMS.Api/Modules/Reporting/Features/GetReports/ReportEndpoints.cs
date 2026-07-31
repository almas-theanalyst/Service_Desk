using AMS.Api.Common.Auth;
using AMS.Api.Modules.Reporting.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace AMS.Api.Modules.Reporting.Features.GetReports;

/// <summary>The dashboard and the exception reports.</summary>
/// <remarks>
/// Every one of these is scoped to the caller's branches. A branch administrator
/// reading the dashboard must see their own numbers, not the organisation's —
/// otherwise the tile says 214 assets and their register shows 30, and the
/// figure they act on is the wrong one.
/// </remarks>
internal static class ReportEndpoints
{
    public static RouteGroupBuilder MapReports(this RouteGroupBuilder group)
    {
        group.MapGet("/dashboard", DashboardAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetDashboardSummary")
             .WithSummary("Single-row KPI set for the dashboard tiles.");

        group.MapGet("/ageing", AgeingAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetAgeingReport")
             .WithSummary("Asset counts and value by age band.");

        group.MapGet("/unmapped", UnmappedAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetUnmappedAssets")
             .WithSummary("Active assets with nobody assigned to them.");

        group.MapGet("/expiry-due", ExpiryAsync)
             .RequireCapability(Capabilities.ReportView)
             .WithName("GetExpiryDue")
             .WithSummary("Warranty, calibration and contract dates coming up.");

        return group;
    }

    private static async Task<Ok<DashboardSummary>> DashboardAsync(
        ReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetDashboardSummaryAsync([.. caller.BranchIds], caller.HasAllBranches, cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<AgeingBand>>> AgeingAsync(
        ReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetAgeingAsync([.. caller.BranchIds], caller.HasAllBranches, cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<UnmappedAsset>>> UnmappedAsync(
        ReportQueries reports,
        IUserContext caller,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await reports
            .GetUnmappedAsync([.. caller.BranchIds], caller.HasAllBranches, cancellationToken)
            .ConfigureAwait(false));

    private static async Task<Ok<IReadOnlyCollection<ExpiryDue>>> ExpiryAsync(
        ReportQueries reports,
        CancellationToken cancellationToken,
        [FromQuery] int withinDays = 60) =>
        TypedResults.Ok(await reports
            .GetExpiryDueAsync(Math.Clamp(withinDays, 1, 365), cancellationToken)
            .ConfigureAwait(false));
}
