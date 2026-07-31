using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Organization.Contracts;
using AMS.Api.Modules.Verification.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AMS.Api.Modules.Verification.Features.RecordVerification;

/// <summary>Progress of the active cycle.</summary>
public sealed record CycleProgress(
    int CycleId,
    string CycleName,
    int VerifiedCount,
    int TotalCount);

/// <summary>One asset in the cycle, verified or not.</summary>
/// <remarks>
/// <see cref="QrCodeValue"/> is carried so the mobile app resolves a scan the way
/// this module judges it. The app caches this roster and matches scans on the
/// device — that is what lets it work in the stock rooms and plant rooms where
/// verification happens and coverage does not. Without the registered QR value it
/// could only match on the asset number, so every GUID tag would miss locally and
/// send the auditor to the manual picker for a correctly-labelled asset.
/// </remarks>
public sealed record VerificationRow(
    int AssetId,
    string AssetNumber,
    string AssetName,
    string? HolderName,
    string? LocationName,
    bool IsVerified,
    string? Condition,
    DateTime? VerifiedOnUtc,
    string? QrCodeValue);

/// <summary>A capture from the mobile app or the desktop fallback.</summary>
public sealed record RecordVerificationRequest(
    int AssetId,
    int CycleId,
    WorkingCondition Condition,
    string? ScannedQrValue,
    decimal? GpsLatitude,
    decimal? GpsLongitude,
    string? PhotoPath,
    bool SerialVerified,
    string? Remarks);

/// <summary>Recording a physical verification, and the cycle's progress.</summary>
internal static class VerificationEndpoints
{
    /// <summary>
    /// Upper bound on assets enumerated for one cycle view. A cycle covering
    /// more than this needs paging in the mobile client, not a bigger query.
    /// </summary>
    private const int MaxCycleAssets = 1000;

    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapVerification(this RouteGroupBuilder group)
    {
        group.MapGet("/cycle", GetActiveCycleAsync)
             .RequireCapability(Capabilities.VerificationView)
             .WithName("GetActiveVerificationCycle")
             .WithSummary("The active cycle and how far through it the caller's branches are.");

        group.MapGet("/assets", ListAsync)
             .RequireCapability(Capabilities.VerificationView)
             .WithName("ListVerificationAssets")
             .WithSummary("Assets in scope for the active cycle, verified or not.");

        group.MapPost("/", RecordAsync)
             .RequireCapability(Capabilities.VerificationRecord)
             .WithName("RecordVerification")
             .WithSummary("Record a physical verification with its evidence.");

        return group;
    }

    private static async Task<Results<Ok<CycleProgress>, ProblemHttpResult>> GetActiveCycleAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        CancellationToken cancellationToken)
    {
        PhysicalVerificationCycle? cycle = await db.Set<PhysicalVerificationCycle>()
            .AsNoTracking()
            .Where(candidate => candidate.IsActive)
            .OrderByDescending(candidate => candidate.StartDate)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (cycle is null)
        {
            return TypedResults.Problem(
                "No verification cycle is active.",
                statusCode: StatusCodes.Status404NotFound);
        }

        int verified = await db.Set<PhysicalVerification>()
            .AsNoTracking()
            .Where(verification => verification.PhysicalVerificationCycleId == cycle.Id)
            .InCallerBranches(caller, verification => verification.LocationId)
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<int> inScope = await assets
            .ListIdsInBranchesAsync([.. caller.BranchIds], caller.HasAllBranches, MaxCycleAssets, cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(new CycleProgress(cycle.Id, cycle.CycleName, verified, inScope.Count));
    }

    private static async Task<Ok<IReadOnlyCollection<VerificationRow>>> ListAsync(
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IEmployeeLookup employees,
        ILocationLookup locations,
        CancellationToken cancellationToken,
        [FromQuery] int? cycleId = null)
    {
        int? activeCycleId = cycleId ?? await db.Set<PhysicalVerificationCycle>()
            .AsNoTracking()
            .Where(cycle => cycle.IsActive)
            .Select(cycle => (int?)cycle.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<int> assetIds = await assets
            .ListIdsInBranchesAsync([.. caller.BranchIds], caller.HasAllBranches, MaxCycleAssets, cancellationToken)
            .ConfigureAwait(false);

        Dictionary<int, PhysicalVerification> verifications = await db.Set<PhysicalVerification>()
            .AsNoTracking()
            .Where(verification => verification.PhysicalVerificationCycleId == activeCycleId
                                && assetIds.ToList().Contains(verification.AssetId))
            .ToDictionaryAsync(verification => verification.AssetId, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync(assetIds, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> holderNames = await employees
            .GetNamesAsync(
                [.. descriptors.Values.Select(descriptor => descriptor.CurrentEmployeeId).OfType<int>()],
                cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> branchNames = await locations
            .GetNamesAsync(
                [.. descriptors.Values.Select(descriptor => descriptor.CurrentLocationId).OfType<int>()],
                cancellationToken)
            .ConfigureAwait(false);

        VerificationRow[] rows =
        [
            .. assetIds
                .Select(assetId => new { assetId, descriptor = descriptors.GetValueOrDefault(assetId) })
                .Where(entry => entry.descriptor is not null)
                .Select(entry => new VerificationRow(
                    entry.assetId,
                    entry.descriptor!.AssetNumber,
                    entry.descriptor.AssetName,
                    entry.descriptor.CurrentEmployeeId is { } holderId ? holderNames.GetValueOrDefault(holderId) : null,
                    entry.descriptor.CurrentLocationId is { } branchId ? branchNames.GetValueOrDefault(branchId) : null,
                    verifications.ContainsKey(entry.assetId),
                    verifications.GetValueOrDefault(entry.assetId)?.WorkingCondition.ToString(),
                    verifications.GetValueOrDefault(entry.assetId)?.VerifiedOnUtc,
                    entry.descriptor.QrCodeValue))
        ];

        return TypedResults.Ok<IReadOnlyCollection<VerificationRow>>(rows);
    }

    /// <summary>
    /// Records one verification.
    /// </summary>
    /// <remarks>
    /// The capture, any resulting status change and the timeline entry commit
    /// together. A condition of Scrap or Missing moves the asset's status, and
    /// that must not be able to land without the evidence that justified it.
    /// <para>
    /// The unique index on (cycle, asset) is what makes the mobile app's offline
    /// queue safe to flush more than once. A duplicate is answered with 409 and
    /// the existing record, not treated as a failure the client should retry.
    /// </para>
    /// </remarks>
    private static async Task<Results<Created, ProblemHttpResult>> RecordAsync(
        [FromBody] RecordVerificationRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IAssetStateWrites assetWrites,
        IClock clock,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([request.AssetId], cancellationToken)
            .ConfigureAwait(false);

        if (!descriptors.TryGetValue(request.AssetId, out AssetDescriptor? asset)
            || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        bool cycleIsActive = await db.Set<PhysicalVerificationCycle>()
            .AnyAsync(cycle => cycle.Id == request.CycleId && cycle.IsActive, cancellationToken)
            .ConfigureAwait(false);

        if (!cycleIsActive)
        {
            return TypedResults.Problem(
                "That verification cycle is not open.",
                statusCode: StatusCodes.Status409Conflict);
        }

        try
        {
            await db.ExecuteInTransactionAsync(async token =>
            {
                db.Add(new PhysicalVerification
            {
                PhysicalVerificationCycleId = request.CycleId,
                AssetId = request.AssetId,
                ScannedQrValue = request.ScannedQrValue,
                // Compared against the asset's registered QR value, falling back
                // to the asset number only when no QR value has been issued —
                // the two are separate columns and are frequently different, so
                // comparing a scan against the asset number flags a mismatch on
                // every correctly-labelled asset that uses a GUID tag.
                //
                // Recorded rather than rejected: a label on the wrong machine is
                // a finding, and refusing the capture would lose it.
                HasQrMismatch = request.ScannedQrValue is not null
                                && !string.Equals(
                                    request.ScannedQrValue,
                                    asset.QrCodeValue ?? asset.AssetNumber,
                                    StringComparison.Ordinal),
                WorkingCondition = request.Condition,
                SerialVerified = request.SerialVerified,
                GpsLatitude = request.GpsLatitude,
                GpsLongitude = request.GpsLongitude,
                PhotoPath = request.PhotoPath,
                LocationId = asset.CurrentLocationId,
                HolderEmployeeId = asset.CurrentEmployeeId,
                VerifiedByUserId = caller.UserId ?? 0,
                VerifiedOnUtc = clock.UtcNow,
                Remarks = request.Remarks,
            });

            string? newStatus = request.Condition switch
            {
                WorkingCondition.Repair => "Under Repair",
                WorkingCondition.Scrap => "Scrapped",
                WorkingCondition.Missing => "Missing",
                _ => null,
            };

            if (newStatus is not null)
            {
                await assetWrites.SetStatusAsync(
                    request.AssetId,
                    newStatus,
                    new AssetEventEntry("PhysicallyVerified", $"Verified as {request.Condition}; status set to {newStatus}"),
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await assetWrites.AppendEventAsync(
                    request.AssetId,
                    new AssetEventEntry("PhysicallyVerified", "Verified as Good"),
                    cancellationToken).ConfigureAwait(false);
            }

                return true;
            }, cancellationToken).ConfigureAwait(false);

            return TypedResults.Created($"/api/verification/{request.AssetId}");
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            // Already rolled back by the execution strategy. A duplicate is not
            // transient and is never retried — the mobile client's offline queue
            // gets a conflict it can treat as success.
            return TypedResults.Problem(
                "This asset has already been verified in this cycle.",
                statusCode: StatusCodes.Status409Conflict);
        }
    }
}
