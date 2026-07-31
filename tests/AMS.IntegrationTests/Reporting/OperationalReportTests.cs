using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Allocations.Domain;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Discovery.Contracts;
using AMS.Api.Modules.Discovery.Domain;
using AMS.Api.Modules.Organization.Domain;
using AMS.Api.Modules.Verification.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Reporting;

/// <summary>
/// The worklist reports.
/// </summary>
/// <remarks>
/// Two things are checked of every one: the figure is right, and it is the
/// caller's figure. A branch administrator handed the organisation's numbers
/// acts on the wrong ones, and the report gives them no way to tell.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class OperationalReportTests(AmsApiFactory factory)
{
    private sealed record PendingVerificationRow(
        int AssetId,
        string AssetNumber,
        string AssetName,
        string? LocationName,
        string? HolderName,
        DateTime? LastVerifiedOnUtc);

    private sealed record CompletionRow(
        int? LocationId,
        string LocationName,
        int TotalAssets,
        int VerifiedAssets,
        decimal CompletionPercent);

    private sealed record ActiveAllocationRow(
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

    private sealed record ValueRow(
        string CategoryName,
        string? LocationName,
        int AssetCount,
        decimal? TotalPurchaseCost,
        decimal? AverageAgeYears);

    private sealed record BreakdownRow(string FieldValue, int AssetCount);

    private sealed record IdleRow(
        int AssetId,
        string AssetNumber,
        string AssetName,
        string? LocationName,
        int DaysIdle,
        DateTime? LastMovementOnUtc);

    private sealed record StaleAgentRow(
        int AssetId,
        string AssetNumber,
        string Hostname,
        string? LocationName,
        string? LoggedInUser,
        DateTime LastSeenOnUtc,
        int DaysSilent);

    private sealed record HealthRow(
        int AssetId,
        string AssetNumber,
        string Hostname,
        string? LocationName,
        decimal SystemDrivePercent,
        decimal MemoryPercent,
        int UptimeHours,
        DateTime LastSeenOnUtc);

    [Fact]
    public async Task PendingVerification_ListsUnverifiedAssetsAndDropsThemOnceRecorded()
    {
        int branchId = await ArrangeBranchAsync("RPT-PV");
        int assetId = await ArrangeAssetAsync("RPT-PV-0001", branchId);

        using HttpClient client = await SignInAsync("report-pv", branchIds: [branchId]);

        IReadOnlyCollection<PendingVerificationRow> before =
            await GetAsync<PendingVerificationRow>(client, "/api/reports/pv-pending");

        before.ShouldContain(row => row.AssetId == assetId);

        await ArrangeVerificationAsync(assetId, branchId);

        IReadOnlyCollection<PendingVerificationRow> after =
            await GetAsync<PendingVerificationRow>(client, "/api/reports/pv-pending");

        // A worklist that does not empty as it is worked is a worklist people
        // stop opening.
        after.ShouldNotContain(row => row.AssetId == assetId);
    }

    [Fact]
    public async Task PendingVerification_ExcludesScrappedAssets()
    {
        int branchId = await ArrangeBranchAsync("RPT-PV-SCRAP");
        int assetId = await ArrangeAssetAsync("RPT-PV-SCRAP-1", branchId, status: "Scrapped");

        using HttpClient client = await SignInAsync("report-pv-scrap", branchIds: [branchId]);

        IReadOnlyCollection<PendingVerificationRow> rows =
            await GetAsync<PendingVerificationRow>(client, "/api/reports/pv-pending");

        // Sending somebody to physically find a machine that was scrapped last
        // year spends the one thing a verification round is short of.
        rows.ShouldNotContain(row => row.AssetId == assetId);
    }

    [Fact]
    public async Task PendingVerification_ShowsOnlyTheCallersBranch()
    {
        int homeBranchId = await ArrangeBranchAsync("RPT-PV-HOME");
        int foreignBranchId = await ArrangeBranchAsync("RPT-PV-AWAY");
        int homeAssetId = await ArrangeAssetAsync("RPT-PV-HOME-1", homeBranchId);
        int foreignAssetId = await ArrangeAssetAsync("RPT-PV-AWAY-1", foreignBranchId);

        using HttpClient client = await SignInAsync("report-pv-scoped", branchIds: [homeBranchId]);

        IReadOnlyCollection<PendingVerificationRow> rows =
            await GetAsync<PendingVerificationRow>(client, "/api/reports/pv-pending");

        rows.ShouldContain(row => row.AssetId == homeAssetId);
        rows.ShouldNotContain(row => row.AssetId == foreignAssetId);
    }

    [Fact]
    public async Task VerificationCompletion_ReportsThePercentageForTheBranch()
    {
        int branchId = await ArrangeBranchAsync("RPT-PVC");
        int verifiedId = await ArrangeAssetAsync("RPT-PVC-0001", branchId);
        await ArrangeAssetAsync("RPT-PVC-0002", branchId);
        await ArrangeAssetAsync("RPT-PVC-0003", branchId);
        await ArrangeAssetAsync("RPT-PVC-0004", branchId);

        await ArrangeVerificationAsync(verifiedId, branchId);

        using HttpClient client = await SignInAsync("report-pvc", branchIds: [branchId]);

        IReadOnlyCollection<CompletionRow> rows =
            await GetAsync<CompletionRow>(client, "/api/reports/pv-completion");

        CompletionRow row = rows.Single(entry => entry.LocationId == branchId);

        row.TotalAssets.ShouldBe(4);
        row.VerifiedAssets.ShouldBe(1);

        // decimal end to end. A completion figure that renders as 24.999999
        // starts an argument about the number instead of the three assets left.
        row.CompletionPercent.ShouldBe(25.00m);
    }

    [Fact]
    public async Task ActiveAllocations_FlagsOverdueAndExcludesReturned()
    {
        int branchId = await ArrangeBranchAsync("RPT-ALLOC");
        int employeeId = await ArrangeEmployeeAsync("RPT-ALLOC-EMP", branchId);

        int overdueAssetId = await ArrangeAssetAsync("RPT-ALLOC-0001", branchId, status: "Allocated");
        int currentAssetId = await ArrangeAssetAsync("RPT-ALLOC-0002", branchId, status: "Allocated");
        int returnedAssetId = await ArrangeAssetAsync("RPT-ALLOC-0003", branchId);

        await ArrangeAllocationAsync(overdueAssetId, employeeId, branchId, expectedReturnInDays: -3);
        await ArrangeAllocationAsync(currentAssetId, employeeId, branchId, expectedReturnInDays: 30);
        await ArrangeAllocationAsync(returnedAssetId, employeeId, branchId, returned: true);

        using HttpClient client = await SignInAsync("report-alloc", branchIds: [branchId]);

        IReadOnlyCollection<ActiveAllocationRow> rows =
            await GetAsync<ActiveAllocationRow>(client, "/api/reports/active-allocations");

        rows.Single(row => row.AssetId == overdueAssetId).IsOverdue.ShouldBeTrue();
        rows.Single(row => row.AssetId == currentAssetId).IsOverdue.ShouldBeFalse();

        // A returned asset is not held by anybody, however recently it came back.
        rows.ShouldNotContain(row => row.AssetId == returnedAssetId);

        // Overdue first: the list is read top-down and the top is what gets
        // chased.
        rows.First().IsOverdue.ShouldBeTrue();
    }

    [Fact]
    public async Task AssetValue_SumsPurchaseCostByCategoryAndBranch()
    {
        int branchId = await ArrangeBranchAsync("RPT-VALUE");
        int firstId = await ArrangeAssetAsync("RPT-VALUE-0001", branchId);
        int secondId = await ArrangeAssetAsync("RPT-VALUE-0002", branchId);

        await ArrangePurchaseAsync(firstId, 45000m);
        await ArrangePurchaseAsync(secondId, 55000m);

        using HttpClient client = await SignInAsync("report-value", branchIds: [branchId]);

        IReadOnlyCollection<ValueRow> rows = await GetAsync<ValueRow>(client, "/api/reports/asset-value");

        ValueRow row = rows.Single(entry => entry.LocationName == "Branch RPT-VALUE");

        row.AssetCount.ShouldBe(2);
        row.TotalPurchaseCost.ShouldBe(100000m);
    }

    [Fact]
    public async Task CustomFieldBreakdown_CountsAssetsByFieldValue()
    {
        int branchId = await ArrangeBranchAsync("RPT-CF");
        int categoryId = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync());

        int definitionId = await ArrangeDefinitionAsync(categoryId, "ReportCostCentre");

        int firstId = await ArrangeAssetAsync("RPT-CF-0001", branchId);
        int secondId = await ArrangeAssetAsync("RPT-CF-0002", branchId);
        int thirdId = await ArrangeAssetAsync("RPT-CF-0003", branchId);

        await ArrangeCustomValueAsync(firstId, definitionId, "CC-100");
        await ArrangeCustomValueAsync(secondId, definitionId, "CC-100");
        await ArrangeCustomValueAsync(thirdId, definitionId, "CC-200");

        using HttpClient client = await SignInAsync("report-cf", branchIds: [branchId]);

        IReadOnlyCollection<BreakdownRow> rows =
            await GetAsync<BreakdownRow>(client, $"/api/reports/custom-field/{definitionId}");

        rows.Single(row => row.FieldValue == "CC-100").AssetCount.ShouldBe(2);
        rows.Single(row => row.FieldValue == "CC-200").AssetCount.ShouldBe(1);

        // Most-common first: the answer to "what is this field mostly set to" is
        // the first row rather than a scan.
        rows.First().FieldValue.ShouldBe("CC-100");
    }

    [Fact]
    public async Task IdleAssets_ListsStockWithNoRecentMovement()
    {
        int branchId = await ArrangeBranchAsync("RPT-IDLE");
        int idleId = await ArrangeAssetAsync("RPT-IDLE-0001", branchId);
        int freshId = await ArrangeAssetAsync("RPT-IDLE-0002", branchId);

        await ArrangeEventAsync(idleId, factory.UtcNow.AddDays(-200));
        await ArrangeEventAsync(freshId, factory.UtcNow.AddDays(-2));

        using HttpClient client = await SignInAsync("report-idle", branchIds: [branchId]);

        IReadOnlyCollection<IdleRow> rows =
            await GetAsync<IdleRow>(client, "/api/reports/idle-assets?idleDays=90");

        IdleRow idle = rows.Single(row => row.AssetId == idleId);

        idle.DaysIdle.ShouldBeGreaterThanOrEqualTo(200);

        // Idle is measured from the last movement, not from acquisition: a
        // laptop returned last week is not idle stock however old it is.
        rows.ShouldNotContain(row => row.AssetId == freshId);
    }

    [Fact]
    public async Task IdleAssets_ExcludesAssetsSomebodyHolds()
    {
        int branchId = await ArrangeBranchAsync("RPT-IDLE-HELD");
        int employeeId = await ArrangeEmployeeAsync("RPT-IDLE-EMP", branchId);
        int assetId = await ArrangeAssetAsync("RPT-IDLE-HELD-1", branchId, status: "Allocated");

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>().FirstAsync(row => row.Id == assetId);
            asset.CurrentEmployeeId = employeeId;

            return await db.SaveChangesAsync();
        });

        await ArrangeEventAsync(assetId, factory.UtcNow.AddDays(-400));

        using HttpClient client = await SignInAsync("report-idle-held", branchIds: [branchId]);

        IReadOnlyCollection<IdleRow> rows =
            await GetAsync<IdleRow>(client, "/api/reports/idle-assets?idleDays=30");

        // An asset somebody has been using for a year is not idle stock. Only
        // unheld stock can be redeployed, and redeployment is the point.
        rows.ShouldNotContain(row => row.AssetId == assetId);
    }

    [Fact]
    public async Task StaleAgents_ListsMachinesPastTheSilenceWindow()
    {
        int branchId = await ArrangeBranchAsync("RPT-STALE");
        int silentId = await ArrangeAssetAsync("RPT-STALE-0001", branchId);
        int reportingId = await ArrangeAssetAsync("RPT-STALE-0002", branchId);

        await ArrangeHealthAsync(silentId, "LT-SILENT", lastSeen: factory.UtcNow.AddDays(-30));
        await ArrangeHealthAsync(reportingId, "LT-LIVE", lastSeen: factory.UtcNow.AddMinutes(-5));

        using HttpClient client = await SignInAsync("report-stale", branchIds: [branchId]);

        IReadOnlyCollection<StaleAgentRow> rows =
            await GetAsync<StaleAgentRow>(client, "/api/reports/stale-agents");

        StaleAgentRow stale = rows.Single(row => row.AssetId == silentId);

        stale.DaysSilent.ShouldBeGreaterThanOrEqualTo(HealthAlertEvaluator.SilentAfterDays);
        rows.ShouldNotContain(row => row.AssetId == reportingId);
    }

    [Fact]
    public async Task HealthAlerts_UsesTheSameThresholdsAsTheDeviceScreen()
    {
        int branchId = await ArrangeBranchAsync("RPT-HEALTH");
        int fullDiskId = await ArrangeAssetAsync("RPT-HEALTH-0001", branchId);
        int healthyId = await ArrangeAssetAsync("RPT-HEALTH-0002", branchId);

        await ArrangeHealthAsync(
            fullDiskId,
            "LT-FULL",
            lastSeen: factory.UtcNow.AddMinutes(-1),
            systemDrivePercent: HealthAlertEvaluator.LowDiskPercent);

        await ArrangeHealthAsync(
            healthyId,
            "LT-OK",
            lastSeen: factory.UtcNow.AddMinutes(-1),
            systemDrivePercent: HealthAlertEvaluator.LowDiskPercent - 0.1m);

        using HttpClient client = await SignInAsync("report-health", branchIds: [branchId]);

        IReadOnlyCollection<HealthRow> rows = await GetAsync<HealthRow>(client, "/api/reports/health-alerts");

        // The boundary is shared with the screen. A report that disagreed with
        // the screen about what "low disk" means would teach people to trust
        // neither.
        rows.ShouldContain(row => row.AssetId == fullDiskId);
        rows.ShouldNotContain(row => row.AssetId == healthyId);
    }

    [Fact]
    public async Task Reports_WithoutReportView_AreForbidden()
    {
        using HttpClient client = await SignInAsync(
            "report-forbidden",
            denied: [AMS.Api.Common.Auth.Capabilities.ReportView]);

        using HttpResponseMessage response = await client.GetAsync(Url("/api/reports/pv-pending"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Reports_ForAUserWithNoBranches_ReturnNothingRatherThanEverything()
    {
        int branchId = await ArrangeBranchAsync("RPT-NOBRANCH");
        await ArrangeAssetAsync("RPT-NOBRANCH-1", branchId);

        using HttpClient client = await SignInAsync("report-nobranch", branchIds: []);

        IReadOnlyCollection<PendingVerificationRow> rows =
            await GetAsync<PendingVerificationRow>(client, "/api/reports/pv-pending");

        // An empty branch list must render as a predicate matching nothing, not
        // as an absent filter. The second reading is how a scoped report leaks
        // the whole organisation.
        rows.ShouldBeEmpty();
    }

    private async Task<IReadOnlyCollection<TRow>> GetAsync<TRow>(HttpClient client, string path)
    {
        using HttpResponseMessage response = await client.GetAsync(Url(path));

        // Asserted before deserialising: problem-details JSON happily binds to a
        // record of all-nulls, so a 500 would otherwise read as an empty list.
        // The body goes in the message because these are hand-written SQL, and
        // "expected OK, got 500" without the server's complaint is a bisect.
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"{path} returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");

        IReadOnlyCollection<TRow>? rows = await response.Content.ReadFromJsonAsync<IReadOnlyCollection<TRow>>();

        rows.ShouldNotBeNull();

        return rows;
    }

    private Task<HttpClient> SignInAsync(
        string username,
        IReadOnlyCollection<int>? branchIds = null,
        IReadOnlyCollection<string>? denied = null) =>
        TestUsers.CreateAndSignInAsync(
            factory,
            username,
            [TestRoles.SuperAdmin],
            branchIds: branchIds,
            allBranches: false,
            denied: denied);

    private Task<int> ArrangeBranchAsync(string code) =>
        factory.WithDbAsync(async db =>
        {
            Location? existing = await db.Set<Location>()
                .FirstOrDefaultAsync(row => row.LocationCode == code);

            if (existing is not null)
            {
                return existing.Id;
            }

            Location location = new() { LocationCode = code, LocationName = $"Branch {code}" };

            db.Add(location);
            await db.SaveChangesAsync();

            return location.Id;
        });

    private Task<int> ArrangeEmployeeAsync(string code, int branchId) =>
        factory.WithDbAsync(async db =>
        {
            Employee? existing = await db.Set<Employee>()
                .FirstOrDefaultAsync(row => row.EmployeeCode == code);

            if (existing is not null)
            {
                return existing.Id;
            }

            Employee employee = new()
            {
                EmployeeCode = code,
                FullName = $"Report fixture {code}",
                LocationId = branchId,
            };

            db.Add(employee);
            await db.SaveChangesAsync();

            return employee.Id;
        });

    private Task<int> ArrangeAssetAsync(string assetNumber, int branchId, string status = "In Stock") =>
        factory.WithDbAsync(async db =>
        {
            Asset? existing = await db.Set<Asset>()
                .FirstOrDefaultAsync(row => row.AssetNumber == assetNumber);

            if (existing is not null)
            {
                return existing.Id;
            }

            Asset asset = new()
            {
                AssetNumber = assetNumber,
                AssetName = $"Report fixture {assetNumber}",
                AssetCategoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == status)
                    .Select(row => row.Id)
                    .FirstAsync(),
                CurrentLocationId = branchId,
                AcquisitionDate = DateOnly.FromDateTime(factory.UtcNow.AddYears(-2)),
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    private Task<int> ArrangeVerificationAsync(int assetId, int branchId) =>
        factory.WithDbAsync(async db =>
        {
            int cycleId = await db.Set<PhysicalVerificationCycle>()
                .Where(cycle => cycle.IsActive)
                .Select(cycle => cycle.Id)
                .FirstAsync();

            db.Add(new PhysicalVerification
            {
                PhysicalVerificationCycleId = cycleId,
                AssetId = assetId,
                LocationId = branchId,
                WorkingCondition = WorkingCondition.Good,
                SerialVerified = true,
                VerifiedByUserId = await db.Set<AMS.Api.Modules.Identity.Domain.User>()
                    .Select(user => user.Id)
                    .FirstAsync(),
                VerifiedOnUtc = factory.UtcNow,
            });

            return await db.SaveChangesAsync();
        });

    private Task<int> ArrangeAllocationAsync(
        int assetId,
        int employeeId,
        int branchId,
        int? expectedReturnInDays = null,
        bool returned = false) =>
        factory.WithDbAsync(async db =>
        {
            db.Add(new AssetAllocation
            {
                AssetId = assetId,
                EmployeeId = employeeId,
                LocationId = branchId,
                AllocatedOnUtc = factory.UtcNow.AddDays(-45),
                ExpectedReturnDate = expectedReturnInDays is null
                    ? null
                    : DateOnly.FromDateTime(factory.UtcNow.AddDays(expectedReturnInDays.Value)),
                ReturnedOnUtc = returned ? factory.UtcNow.AddDays(-1) : null,
            });

            return await db.SaveChangesAsync();
        });

    private Task<int> ArrangePurchaseAsync(int assetId, decimal cost) =>
        factory.WithDbAsync(async db =>
        {
            db.Add(new AssetPurchaseDetail { AssetId = assetId, PurchaseCost = cost });

            return await db.SaveChangesAsync();
        });

    private Task<int> ArrangeDefinitionAsync(int categoryId, string fieldName) =>
        factory.WithDbAsync(async db =>
        {
            CustomFieldDefinition? existing = await db.Set<CustomFieldDefinition>()
                .FirstOrDefaultAsync(row => row.FieldName == fieldName);

            if (existing is not null)
            {
                return existing.Id;
            }

            CustomFieldDefinition definition = new()
            {
                AssetCategoryId = categoryId,
                FieldName = fieldName,
                DisplayLabel = "Report cost centre",
                FieldType = CustomFieldType.Text,
            };

            db.Add(definition);
            await db.SaveChangesAsync();

            return definition.Id;
        });

    private Task<int> ArrangeCustomValueAsync(int assetId, int definitionId, string value) =>
        factory.WithDbAsync(async db =>
        {
            db.Add(new AssetCustomValue
            {
                AssetId = assetId,
                CustomFieldDefinitionId = definitionId,
                Value = value,
                UpdatedOnUtc = factory.UtcNow,
            });

            return await db.SaveChangesAsync();
        });

    private Task<int> ArrangeEventAsync(int assetId, DateTime eventOnUtc) =>
        factory.WithDbAsync(async db =>
        {
            db.Add(new AssetEvent
            {
                AssetId = assetId,
                EventType = "Created",
                Description = "Report fixture movement",
                EventOnUtc = eventOnUtc,
                PerformedBy = "fixture",
            });

            return await db.SaveChangesAsync();
        });

    private Task<int> ArrangeHealthAsync(
        int assetId,
        string hostname,
        DateTime lastSeen,
        decimal systemDrivePercent = 20m) =>
        factory.WithDbAsync(async db =>
        {
            db.Add(new AssetHealth
            {
                AssetId = assetId,
                Hostname = hostname,
                CpuPercent = 10m,
                MemoryPercent = 20m,
                SystemDrivePercent = systemDrivePercent,
                UptimeHours = 5,
                LastSeenOnUtc = lastSeen,
            });

            return await db.SaveChangesAsync();
        });

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
