using AMS.Api.Common.Persistence;
using Dapper;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Reporting.Data;

/// <summary>An asset the active verification cycle has not reached yet.</summary>
public sealed record PendingVerification(
    int AssetId,
    string AssetNumber,
    string AssetName,
    string? LocationName,
    string? HolderName,
    DateTime? LastVerifiedOnUtc);

/// <summary>How far through the active cycle one branch is.</summary>
public sealed record VerificationCompletion(
    int? LocationId,
    string LocationName,
    int TotalAssets,
    int VerifiedAssets,
    decimal CompletionPercent);

/// <summary>An asset currently in somebody's hands.</summary>
public sealed record ActiveAllocation(
    int AllocationId,
    int AssetId,
    string AssetNumber,
    string AssetName,
    string EmployeeCode,
    string EmployeeName,
    string? LocationName,
    DateTime AllocatedOnUtc,
    int DaysHeld,
    DateOnly? ExpectedReturnDate,
    bool IsOverdue,
    bool ReturnRequested);

/// <summary>Book value of one category in one branch.</summary>
public sealed record AssetValueRow(
    string CategoryName,
    string? LocationName,
    int AssetCount,
    decimal? TotalPurchaseCost,
    decimal? AverageAgeYears);

/// <summary>How many assets carry each value of one custom field.</summary>
public sealed record CustomFieldBreakdown(string FieldValue, int AssetCount);

/// <summary>Stock nobody has drawn in a long time.</summary>
public sealed record IdleAsset(
    int AssetId,
    string AssetNumber,
    string AssetName,
    string? LocationName,
    int DaysIdle,
    DateTime? LastMovementOnUtc);

/// <summary>A machine that has stopped reporting.</summary>
public sealed record StaleAgent(
    int AssetId,
    string AssetNumber,
    string Hostname,
    string? LocationName,
    string? LoggedInUser,
    DateTime LastSeenOnUtc,
    int DaysSilent);

/// <summary>A machine that is currently breaching a health threshold.</summary>
public sealed record HealthAlertRow(
    int AssetId,
    string AssetNumber,
    string Hostname,
    string? LocationName,
    decimal SystemDrivePercent,
    decimal MemoryPercent,
    int UptimeHours,
    DateTime LastSeenOnUtc);

/// <summary>Seats bought against seats installed for one title.</summary>
public sealed record SoftwareComplianceRow(
    int? SoftwareCatalogId,
    string SoftwareName,
    string? Publisher,
    int? LicensedSeats,
    int InstalledCount,
    int? SeatsRemaining,
    bool IsBlacklisted,
    bool IsUnlicensed);

/// <summary>
/// The operational reports: what is outstanding, what is idle, what is silent.
/// </summary>
/// <remarks>
/// Split from <see cref="ReportQueries"/> because these answer a different
/// question. The dashboard says how things stand; these say what somebody has to
/// go and do, and each one is a worklist an administrator works through and
/// empties.
/// <para>
/// Same Dapper trade as <see cref="ReportQueries"/>, and the same rule with it:
/// read-only, no entity types, and every branch-scoped query takes the caller's
/// branch list as a parameter rather than trusting the route.
/// </para>
/// </remarks>
internal sealed class OperationalReportQueries(AmsDbContext db)
{
    private static readonly int[] NoBranches = [0];

    /// <summary>
    /// Assets the active cycle has not covered yet.
    /// </summary>
    /// <remarks>
    /// Terminal assets are excluded. Asking somebody to go and physically find a
    /// machine that was scrapped last year wastes the one thing a verification
    /// round is short of, which is people willing to walk the floor.
    /// </remarks>
    public Task<IReadOnlyCollection<PendingVerification>> GetPendingVerificationAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT a.Id AS AssetId, a.AssetNumber, a.AssetName, l.LocationName,
                   e.FullName AS HolderName,
                   (SELECT MAX(pv.VerifiedOnUtc) FROM Verification.PhysicalVerification pv
                      WHERE pv.AssetId = a.Id) AS LastVerifiedOnUtc
            FROM Assets.Asset a
            JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
            LEFT JOIN Organization.Location l ON l.Id = a.CurrentLocationId
            LEFT JOIN Organization.Employee e ON e.Id = a.CurrentEmployeeId
            WHERE a.IsDeleted = 0 AND s.IsTerminal = 0
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
              AND NOT EXISTS (
                SELECT 1 FROM Verification.PhysicalVerification v
                JOIN Verification.PhysicalVerificationCycle c ON c.Id = v.PhysicalVerificationCycleId
                WHERE v.AssetId = a.Id AND c.IsActive = 1)
            ORDER BY a.AssetNumber;
            """;

        return QueryAsync<PendingVerification>(sql, BuildParameters(branchIds, allBranches), cancellationToken);
    }

    /// <summary>Completion of the active cycle, one row per branch.</summary>
    public Task<IReadOnlyCollection<VerificationCompletion>> GetVerificationCompletionAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        // decimal(9,2) throughout, never float. A completion figure that renders
        // as 99.99999 because of binary rounding invites an argument about the
        // number instead of about the two assets still missing.
        const string sql = """
            SELECT a.CurrentLocationId AS LocationId,
                   ISNULL(l.LocationName, 'Unassigned') AS LocationName,
                   COUNT(*) AS TotalAssets,
                   SUM(CASE WHEN v.AssetId IS NULL THEN 0 ELSE 1 END) AS VerifiedAssets,
                   CAST(100.0 * SUM(CASE WHEN v.AssetId IS NULL THEN 0 ELSE 1 END) / COUNT(*)
                        AS decimal(9,2)) AS CompletionPercent
            FROM Assets.Asset a
            JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
            LEFT JOIN Organization.Location l ON l.Id = a.CurrentLocationId
            LEFT JOIN (
              SELECT DISTINCT v.AssetId
              FROM Verification.PhysicalVerification v
              JOIN Verification.PhysicalVerificationCycle c ON c.Id = v.PhysicalVerificationCycleId
              WHERE c.IsActive = 1
            ) v ON v.AssetId = a.Id
            WHERE a.IsDeleted = 0 AND s.IsTerminal = 0
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            GROUP BY a.CurrentLocationId, l.LocationName
            ORDER BY CompletionPercent, LocationName;
            """;

        return QueryAsync<VerificationCompletion>(sql, BuildParameters(branchIds, allBranches), cancellationToken);
    }

    /// <summary>Everything currently allocated, with how long it has been out.</summary>
    public Task<IReadOnlyCollection<ActiveAllocation>> GetActiveAllocationsAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT al.Id AS AllocationId, a.Id AS AssetId, a.AssetNumber, a.AssetName,
                   e.EmployeeCode, e.FullName AS EmployeeName, l.LocationName,
                   al.AllocatedOnUtc,
                   DATEDIFF(day, al.AllocatedOnUtc, SYSUTCDATETIME()) AS DaysHeld,
                   al.ExpectedReturnDate,
                   CAST(CASE WHEN al.ExpectedReturnDate IS NOT NULL
                              AND al.ExpectedReturnDate < CAST(SYSUTCDATETIME() AS date)
                             THEN 1 ELSE 0 END AS bit) AS IsOverdue,
                   CAST(CASE WHEN al.ReturnRequestedOnUtc IS NULL THEN 0 ELSE 1 END AS bit) AS ReturnRequested
            FROM Allocations.AssetAllocation al
            JOIN Assets.Asset a ON a.Id = al.AssetId
            JOIN Organization.Employee e ON e.Id = al.EmployeeId
            LEFT JOIN Organization.Location l ON l.Id = al.LocationId
            WHERE al.ReturnedOnUtc IS NULL AND a.IsDeleted = 0
              AND (@AllBranches = 1 OR al.LocationId IN @Branches)
            ORDER BY IsOverdue DESC, al.AllocatedOnUtc;
            """;

        return QueryAsync<ActiveAllocation>(sql, BuildParameters(branchIds, allBranches), cancellationToken);
    }

    /// <summary>What the register is worth, by category and branch.</summary>
    public Task<IReadOnlyCollection<AssetValueRow>> GetAssetValueAsync(
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        // Purchase cost, not a depreciated figure. Depreciation depends on a
        // method and a rate that finance owns and that nobody has stated here;
        // publishing a number computed from an assumed rate would be quoted back
        // as though somebody had agreed it.
        const string sql = """
            SELECT c.CategoryName, l.LocationName,
                   COUNT(*) AS AssetCount,
                   SUM(p.PurchaseCost) AS TotalPurchaseCost,
                   CAST(AVG(CASE WHEN a.AcquisitionDate IS NULL THEN NULL
                                 ELSE DATEDIFF(day, a.AcquisitionDate, CAST(SYSUTCDATETIME() AS date)) / 365.0
                            END) AS decimal(9,2)) AS AverageAgeYears
            FROM Assets.Asset a
            JOIN Assets.AssetCategory c ON c.Id = a.AssetCategoryId
            LEFT JOIN Organization.Location l ON l.Id = a.CurrentLocationId
            LEFT JOIN Assets.AssetPurchaseDetail p ON p.AssetId = a.Id
            WHERE a.IsDeleted = 0
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            GROUP BY c.CategoryName, l.LocationName
            ORDER BY c.CategoryName, l.LocationName;
            """;

        return QueryAsync<AssetValueRow>(sql, BuildParameters(branchIds, allBranches), cancellationToken);
    }

    /// <summary>
    /// Counts assets by the value of one custom field.
    /// </summary>
    /// <remarks>
    /// The field is chosen by id, never by name, and the id is a parameter. It
    /// is the one report whose shape a user controls, so the only thing they
    /// control is which row of a definition table is read.
    /// </remarks>
    public Task<IReadOnlyCollection<CustomFieldBreakdown>> GetCustomFieldBreakdownAsync(
        int definitionId,
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT ISNULL(o.OptionValue,
                     ISNULL(cv.Value,
                       ISNULL(CONVERT(nvarchar(50), cv.ValueNumber),
                         ISNULL(CONVERT(nvarchar(50), cv.ValueDate), '(blank)')))) AS FieldValue,
                   COUNT(*) AS AssetCount
            FROM Assets.Asset a
            JOIN Assets.AssetCustomValue cv ON cv.AssetId = a.Id AND cv.CustomFieldDefinitionId = @DefinitionId
            LEFT JOIN Assets.CustomFieldOption o ON o.Id = cv.OptionId
            WHERE a.IsDeleted = 0
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            GROUP BY ISNULL(o.OptionValue,
                       ISNULL(cv.Value,
                         ISNULL(CONVERT(nvarchar(50), cv.ValueNumber),
                           ISNULL(CONVERT(nvarchar(50), cv.ValueDate), '(blank)'))))
            ORDER BY AssetCount DESC;
            """;

        return QueryAsync<CustomFieldBreakdown>(
            sql,
            BuildParameters(branchIds, allBranches, parameters => parameters.Add("@DefinitionId", definitionId)),
            cancellationToken);
    }

    /// <summary>
    /// Stock sitting unused past a threshold.
    /// </summary>
    /// <remarks>
    /// Idle time is measured from the last timeline entry, not from acquisition:
    /// a laptop returned last week is not idle stock, however old it is.
    /// </remarks>
    public Task<IReadOnlyCollection<IdleAsset>> GetIdleAssetsAsync(
        int idleDays,
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT a.Id AS AssetId, a.AssetNumber, a.AssetName, l.LocationName,
                   DATEDIFF(day, ISNULL(ev.LastEventOnUtc, a.CreatedOnUtc), SYSUTCDATETIME()) AS DaysIdle,
                   ev.LastEventOnUtc AS LastMovementOnUtc
            FROM Assets.Asset a
            JOIN Assets.AssetStatus s ON s.Id = a.AssetStatusId
            LEFT JOIN Organization.Location l ON l.Id = a.CurrentLocationId
            OUTER APPLY (
              SELECT MAX(e.EventOnUtc) AS LastEventOnUtc
              FROM Assets.AssetEvent e WHERE e.AssetId = a.Id
            ) ev
            WHERE a.IsDeleted = 0 AND s.StatusName = 'In Stock' AND a.CurrentEmployeeId IS NULL
              AND DATEDIFF(day, ISNULL(ev.LastEventOnUtc, a.CreatedOnUtc), SYSUTCDATETIME()) >= @IdleDays
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            ORDER BY DaysIdle DESC;
            """;

        return QueryAsync<IdleAsset>(
            sql,
            BuildParameters(branchIds, allBranches, parameters => parameters.Add("@IdleDays", idleDays)),
            cancellationToken);
    }

    /// <summary>Machines that have stopped checking in.</summary>
    public Task<IReadOnlyCollection<StaleAgent>> GetStaleAgentsAsync(
        int silentDays,
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT h.AssetId, a.AssetNumber, h.Hostname, l.LocationName, h.LoggedInUser,
                   h.LastSeenOnUtc,
                   DATEDIFF(day, h.LastSeenOnUtc, SYSUTCDATETIME()) AS DaysSilent
            FROM Discovery.AssetHealth h
            JOIN Assets.Asset a ON a.Id = h.AssetId AND a.IsDeleted = 0
            LEFT JOIN Organization.Location l ON l.Id = a.CurrentLocationId
            WHERE h.LastSeenOnUtc < DATEADD(day, -@SilentDays, SYSUTCDATETIME())
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            ORDER BY h.LastSeenOnUtc;
            """;

        return QueryAsync<StaleAgent>(
            sql,
            BuildParameters(branchIds, allBranches, parameters => parameters.Add("@SilentDays", silentDays)),
            cancellationToken);
    }

    /// <summary>
    /// Machines currently breaching a health threshold.
    /// </summary>
    /// <remarks>
    /// The thresholds come from
    /// <see cref="Modules.Discovery.Contracts.HealthAlertEvaluator"/> and are passed
    /// in as parameters, so the report and the device screen cannot drift into
    /// disagreeing about what "low disk" means.
    /// </remarks>
    public Task<IReadOnlyCollection<HealthAlertRow>> GetHealthAlertsAsync(
        decimal lowDiskPercent,
        decimal highMemoryPercent,
        int longUptimeHours,
        IReadOnlyCollection<int> branchIds,
        bool allBranches,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT h.AssetId, a.AssetNumber, h.Hostname, l.LocationName,
                   h.SystemDrivePercent, h.MemoryPercent, h.UptimeHours, h.LastSeenOnUtc
            FROM Discovery.AssetHealth h
            JOIN Assets.Asset a ON a.Id = h.AssetId AND a.IsDeleted = 0
            LEFT JOIN Organization.Location l ON l.Id = a.CurrentLocationId
            WHERE (h.SystemDrivePercent >= @LowDisk
                OR h.MemoryPercent >= @HighMemory
                OR h.UptimeHours >= @LongUptime)
              AND (@AllBranches = 1 OR a.CurrentLocationId IN @Branches)
            ORDER BY h.SystemDrivePercent DESC;
            """;

        return QueryAsync<HealthAlertRow>(
            sql,
            BuildParameters(branchIds, allBranches, parameters =>
            {
                parameters.Add("@LowDisk", lowDiskPercent);
                parameters.Add("@HighMemory", highMemoryPercent);
                parameters.Add("@LongUptime", longUptimeHours);
            }),
            cancellationToken);
    }

    /// <summary>
    /// Installed seats against licensed seats.
    /// </summary>
    /// <remarks>
    /// Titles installed but absent from the catalogue are included with a null
    /// catalogue id and <c>IsUnlicensed</c> set. Reporting only on what somebody
    /// remembered to catalogue would make the report agree with the licence
    /// register by construction, which is the opposite of an audit.
    /// <para>
    /// Not branch-scoped: a licence count is an organisation-wide obligation, and
    /// a per-branch slice of it says nothing about whether the company is short.
    /// </para>
    /// </remarks>
    public Task<IReadOnlyCollection<SoftwareComplianceRow>> GetSoftwareComplianceAsync(
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT c.Id AS SoftwareCatalogId, i.SoftwareName, i.Publisher,
                   c.LicensedSeats,
                   COUNT(DISTINCT i.AssetId) AS InstalledCount,
                   CASE WHEN c.LicensedSeats IS NULL THEN NULL
                        ELSE c.LicensedSeats - COUNT(DISTINCT i.AssetId) END AS SeatsRemaining,
                   CAST(ISNULL(c.IsBlacklisted, 0) AS bit) AS IsBlacklisted,
                   CAST(CASE WHEN c.Id IS NULL THEN 1 ELSE 0 END AS bit) AS IsUnlicensed
            FROM Discovery.AssetInstalledSoftware i
            JOIN Assets.Asset a ON a.Id = i.AssetId AND a.IsDeleted = 0
            LEFT JOIN Discovery.SoftwareCatalog c
              ON c.SoftwareName = i.SoftwareName AND c.IsActive = 1
            WHERE i.IsRemoved = 0
            GROUP BY c.Id, i.SoftwareName, i.Publisher, c.LicensedSeats, c.IsBlacklisted
            ORDER BY IsBlacklisted DESC, InstalledCount DESC;
            """;

        return QueryAsync<SoftwareComplianceRow>(sql, new DynamicParameters(), cancellationToken);
    }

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
}
