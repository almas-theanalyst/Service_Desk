using AMS.Api.Common.Persistence;
using Dapper;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Reporting.Data;

/// <summary>The single-row KPI set behind the dashboard.</summary>
public sealed record DashboardSummary(
    int TotalAssets,
    int AllocatedAssets,
    int InStockAssets,
    int UnderRepairAssets,
    int ScrappedAssets,
    int UnmappedAssets,
    int OpenRequests,
    int PendingApprovals,
    int ContractsExpiringSoon,
    int VerifiedThisCycle,
    int AgentsReportingToday,
    int StaleAgents,
    int UnregisteredDevices);

/// <summary>One age band of the ageing report.</summary>
public sealed record AgeingBand(string Band, int AssetCount, decimal? TotalValue);

/// <summary>An asset with nobody assigned to it.</summary>
public sealed record UnmappedAsset(int AssetId, string AssetNumber, string AssetName, string? LocationName);

/// <summary>Something with a date approaching: warranty, calibration or contract.</summary>
public sealed record ExpiryDue(string Kind, string Reference, string Description, DateOnly DueDate, int DaysRemaining);

/// <summary>
/// The read side. Raw SQL, no entity types.
/// </summary>
/// <remarks>
/// Reporting is the one module that legitimately spans every other one — a
/// dashboard that cannot count assets, requests and contracts together is not a
/// dashboard. Going through each owning module's port would mean a dozen round
/// trips to produce thirteen integers.
/// <para>
/// So it reads with Dapper over SQL directly, and does not reference any other
/// module's <c>Domain</c> namespace. The architecture test still passes because
/// there is no compile-time dependency; the honest cost is that these queries
/// are coupled to table and column names, and a rename elsewhere breaks them at
/// runtime rather than at build time. That is the trade, and it is why this
/// module is read-only and holds no tables of its own — it can be rewritten
/// against views later without anything else moving.
/// </para>
/// </remarks>
internal sealed class ReportQueries(AmsDbContext db)
{
    /// <summary>Days ahead that count as "expiring soon" on the dashboard tile.</summary>
    private const int ExpiringSoonDays = 60;

    /// <summary>Days without a heartbeat before an agent counts as stale.</summary>
    private const int StaleAgentDays = 7;

    /// <summary>
    /// Stands in for an empty branch list. Zero matches no real LocationId, so a
    /// user with no branches and no all-branches flag sees nothing — which is the
    /// correct answer, and the one an empty IN clause would not give.
    /// </summary>
    private static readonly int[] NoBranches = [0];

    public async Task<DashboardSummary> GetDashboardSummaryAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        // A single round trip for the whole tile row. Thirteen separate counts
        // is thirteen round trips on the screen everyone opens first.
        const string sql = """
            DECLARE @now datetime2 = SYSUTCDATETIME();

            SELECT
              (SELECT COUNT(*) FROM Assets.Asset a WHERE a.IsDeleted = 0
                 AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)) AS TotalAssets,
              (SELECT COUNT(*) FROM Assets.Asset a JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
                 WHERE a.IsDeleted = 0 AND s.StatusName = 'Allocated'
                 AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)) AS AllocatedAssets,
              (SELECT COUNT(*) FROM Assets.Asset a JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
                 WHERE a.IsDeleted = 0 AND s.StatusName = 'In Stock'
                 AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)) AS InStockAssets,
              (SELECT COUNT(*) FROM Assets.Asset a JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
                 WHERE a.IsDeleted = 0 AND s.StatusName = 'Under Repair'
                 AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)) AS UnderRepairAssets,
              (SELECT COUNT(*) FROM Assets.Asset a JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
                 WHERE a.IsDeleted = 0 AND s.StatusName = 'Scrapped'
                 AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)) AS ScrappedAssets,
              (SELECT COUNT(*) FROM Assets.Asset a WHERE a.IsDeleted = 0 AND a.CurrentEmployeeId IS NULL
                 AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)) AS UnmappedAssets,
              (SELECT COUNT(*) FROM ServiceDesk.ServiceRequest r JOIN ServiceDesk.RequestStatus rs ON rs.Id = r.RequestStatusId
                 WHERE rs.IsClosedState = 0) AS OpenRequests,
              (SELECT COUNT(*) FROM Allocations.AssetAllocationApproval ap
                 WHERE ap.Status IN ('Pending','BranchApproved')) AS PendingApprovals,
              (SELECT COUNT(*) FROM Contracts.Contract c WHERE c.IsDeleted = 0
                 AND c.EndDate <= DATEADD(day, @SoonDays, CAST(@now AS date))) AS ContractsExpiringSoon,
              (SELECT COUNT(*) FROM Verification.PhysicalVerification v
                 JOIN Verification.PhysicalVerificationCycle cy ON cy.Id = v.PhysicalVerificationCycleId
                 WHERE cy.IsActive = 1) AS VerifiedThisCycle,
              (SELECT COUNT(*) FROM Discovery.AssetHealth h
                 WHERE h.LastSeenOnUtc >= DATEADD(day, -1, @now)) AS AgentsReportingToday,
              (SELECT COUNT(*) FROM Discovery.AssetHealth h
                 WHERE h.LastSeenOnUtc < DATEADD(day, -@StaleDays, @now)) AS StaleAgents,
              (SELECT COUNT(*) FROM Discovery.DiscoveredDevice d WHERE d.Status = 'Pending') AS UnregisteredDevices;
            """;

        return await QuerySingleAsync<DashboardSummary>(
            sql,
            BuildParameters(branchIds, allBranches, parameters =>
            {
                parameters.Add("@SoonDays", ExpiringSoonDays);
                parameters.Add("@StaleDays", StaleAgentDays);
            }),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<AgeingBand>> GetAgeingAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        // Bands are computed from AcquisitionDate rather than stored. An age
        // column is wrong the day after it is written, and a stored band is
        // wrong for the whole year it sits in.
        const string sql = """
            SELECT Band, COUNT(*) AS AssetCount, SUM(p.PurchaseCost) AS TotalValue
            FROM (
              SELECT a.Id,
                CASE
                  WHEN a.AcquisitionDate IS NULL THEN 'Unknown'
                  WHEN DATEDIFF(day, a.AcquisitionDate, CAST(SYSUTCDATETIME() AS date)) < 365 THEN 'Under 1 year'
                  WHEN DATEDIFF(day, a.AcquisitionDate, CAST(SYSUTCDATETIME() AS date)) < 1095 THEN '1 to 3 years'
                  WHEN DATEDIFF(day, a.AcquisitionDate, CAST(SYSUTCDATETIME() AS date)) < 1825 THEN '3 to 5 years'
                  ELSE 'Over 5 years'
                END AS Band
              FROM Assets.Asset a
              WHERE a.IsDeleted = 0
                AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            ) banded
            LEFT JOIN Assets.AssetPurchaseDetail p ON p.AssetId = banded.Id
            GROUP BY Band
            ORDER BY Band;
            """;

        return await QueryAsync<AgeingBand>(
            sql,
            BuildParameters(branchIds, allBranches),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<UnmappedAsset>> GetUnmappedAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT a.Id AS AssetId, a.AssetNumber, a.AssetName, l.LocationName
            FROM Assets.Asset a
            LEFT JOIN Organization.Location l ON l.Id = a.CurrentLocationId
            JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
            WHERE a.IsDeleted = 0 AND a.CurrentEmployeeId IS NULL AND s.IsTerminal = 0
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            ORDER BY a.AssetNumber;
            """;

        return await QueryAsync<UnmappedAsset>(
            sql,
            BuildParameters(branchIds, allBranches),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<ExpiryDue>> GetExpiryDueAsync(
        int withinDays,
        CancellationToken cancellationToken)
    {
        // Warranty, calibration and contract dates in one list, because the
        // question is "what needs attention this month", not "what kind of
        // expiry is it".
        const string sql = """
            SELECT 'Warranty' AS Kind, a.AssetNumber AS Reference, a.AssetName AS Description,
                   p.WarrantyEndDate AS DueDate,
                   DATEDIFF(day, CAST(SYSUTCDATETIME() AS date), p.WarrantyEndDate) AS DaysRemaining
            FROM Assets.AssetPurchaseDetail p
            JOIN Assets.Asset a ON a.Id = p.AssetId AND a.IsDeleted = 0
            WHERE p.WarrantyEndDate IS NOT NULL
              AND p.WarrantyEndDate <= DATEADD(day, @WithinDays, CAST(SYSUTCDATETIME() AS date))

            UNION ALL

            SELECT 'Calibration', a.AssetNumber, a.AssetName, a.CalibrationEndDate,
                   DATEDIFF(day, CAST(SYSUTCDATETIME() AS date), a.CalibrationEndDate)
            FROM Assets.Asset a
            WHERE a.IsDeleted = 0 AND a.CalibrationEndDate IS NOT NULL
              AND a.CalibrationEndDate <= DATEADD(day, @WithinDays, CAST(SYSUTCDATETIME() AS date))

            UNION ALL

            SELECT 'Contract', c.ContractNumber, c.ContractName, c.EndDate,
                   DATEDIFF(day, CAST(SYSUTCDATETIME() AS date), c.EndDate)
            FROM Contracts.Contract c
            WHERE c.IsDeleted = 0
              AND c.EndDate <= DATEADD(day, @WithinDays, CAST(SYSUTCDATETIME() AS date))

            ORDER BY DueDate;
            """;

        DynamicParameters parameters = new();
        parameters.Add("@WithinDays", withinDays);

        return await QueryAsync<ExpiryDue>(sql, parameters, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Builds the branch-scope parameters.
    /// </summary>
    /// <remarks>
    /// The branch list is a parameter that Dapper expands into one placeholder
    /// per value, never string concatenation. These queries are the only
    /// hand-written SQL in the system, which makes them the only place an
    /// injection could live — so nothing reaches the text of a statement, full
    /// stop.
    /// <para>
    /// An empty list is safe: Dapper renders it as a predicate that matches
    /// nothing, so a user with no branches and no all-branches flag sees zero
    /// rows rather than everything.
    /// </para>
    /// </remarks>
    private static DynamicParameters BuildParameters(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        Action<DynamicParameters>? extra = null)
    {
        DynamicParameters parameters = new();
        parameters.Add("@AllBranches", allBranches ? 1 : 0);
        parameters.Add("@Branches", branchIds.Count > 0 ? branchIds.ToArray() : NoBranches);

        extra?.Invoke(parameters);

        return parameters;
    }

    private async Task<IReadOnlyCollection<TRow>> QueryAsync<TRow>(
        string sql,
        DynamicParameters parameters,
        CancellationToken cancellationToken)
    {
        IEnumerable<TRow> rows = await db.Database.GetDbConnection()
            .QueryAsync<TRow>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))
            .ConfigureAwait(false);

        return [.. rows];
    }

    private async Task<TRow> QuerySingleAsync<TRow>(
        string sql,
        DynamicParameters parameters,
        CancellationToken cancellationToken) =>
        await db.Database.GetDbConnection()
            .QuerySingleAsync<TRow>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))
            .ConfigureAwait(false);
}
