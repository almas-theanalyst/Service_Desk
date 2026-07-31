using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Features.GetAsset;

/// <summary>One entry of the asset's lifecycle timeline.</summary>
public sealed record TimelineEntry(
    long Id,
    string EventType,
    string Description,
    DateTime EventOnUtc,
    string PerformedBy,
    string? EmployeeName,
    string? LocationName);

/// <summary>Everything the detail drawer shows about one asset.</summary>
public sealed record AssetDetail(
    int Id,
    string AssetNumber,
    string AssetName,
    string? SerialNumber,
    string? Hostname,
    string CategoryName,
    string StatusName,
    bool IsTerminalStatus,
    string? LocationName,
    string? HolderName,
    DateOnly? AcquisitionDate,
    int? AgeInDays,
    string? QrCodeValue,
    string? SapAssetNumber,
    string? Remarks,
    string? Make,
    string? Model,
    string? Processor,
    int? MemoryGb,
    int? StorageGb,
    string? OperatingSystem,
    string? Antivirus,
    decimal? PurchaseCost,
    DateOnly? WarrantyEndDate,
    IReadOnlyDictionary<string, string?> CustomValues,
    IReadOnlyCollection<TimelineEntry> Timeline,
    byte[]? RowVersion);

/// <summary>Reading one asset, by id or by the value on its label.</summary>
internal static class GetAssetEndpoint
{
    /// <summary>
    /// Timeline entries returned with the detail. Enough to fill the drawer;
    /// an asset with a decade of history does not need all of it on open.
    /// </summary>
    private const int TimelinePageSize = 50;

    public static RouteGroupBuilder MapGetAsset(this RouteGroupBuilder group)
    {
        group.MapGet("/{assetId:int}", ByIdAsync)
             .RequireCapability(Capabilities.AssetView)
             .WithName("GetAsset")
             .WithSummary("One asset with its specification, custom values and timeline.");

        group.MapGet("/by-qr/{qrValue}", ByQrAsync)
             .RequireCapability(Capabilities.AssetView)
             .WithName("GetAssetByQr")
             .WithSummary("Resolve a scanned label to an asset.");

        return group;
    }

    private static async Task<Results<Ok<AssetDetail>, ProblemHttpResult>> ByIdAsync(
        int assetId,
        AmsDbContext db,
        IUserContext caller,
        ILocationLookup locations,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken) =>
        await LoadAsync(
            db.Set<Asset>().Where(asset => asset.Id == assetId),
            db, caller, locations, employees, clock, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Resolves a scanned label.
    /// </summary>
    /// <remarks>
    /// The unique index on <c>QrCodeValue</c> makes this a seek, which matters:
    /// it is the one endpoint someone stands in a stock room waiting for.
    /// </remarks>
    private static async Task<Results<Ok<AssetDetail>, ProblemHttpResult>> ByQrAsync(
        string qrValue,
        AmsDbContext db,
        IUserContext caller,
        ILocationLookup locations,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken) =>
        await LoadAsync(
            db.Set<Asset>().Where(asset => asset.QrCodeValue == qrValue || asset.AssetNumber == qrValue),
            db, caller, locations, employees, clock, cancellationToken).ConfigureAwait(false);

    private static async Task<Results<Ok<AssetDetail>, ProblemHttpResult>> LoadAsync(
        IQueryable<Asset> query,
        AmsDbContext db,
        IUserContext caller,
        ILocationLookup locations,
        IEmployeeLookup employees,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var asset = await query
            .AsNoTracking()
            .Select(row => new
            {
                row.Id,
                row.AssetNumber,
                row.AssetName,
                row.SerialNumber,
                row.Hostname,
                CategoryName = row.AssetCategory!.CategoryName,
                StatusName = row.AssetStatus!.StatusName,
                IsTerminal = row.AssetStatus!.IsTerminal,
                row.CurrentLocationId,
                row.CurrentEmployeeId,
                row.AcquisitionDate,
                row.QrCodeValue,
                row.SapAssetNumber,
                row.Remarks,
                row.RowVersion,
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // Not-found and out-of-reach are the same answer: whether an asset
        // exists at a branch the caller cannot see is itself information.
        if (asset is null || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        AssetHardwareDetail? hardware = await db.Set<AssetHardwareDetail>()
            .AsNoTracking()
            .FirstOrDefaultAsync(detail => detail.AssetId == asset.Id, cancellationToken)
            .ConfigureAwait(false);

        AssetSoftwareDetail? software = await db.Set<AssetSoftwareDetail>()
            .AsNoTracking()
            .FirstOrDefaultAsync(detail => detail.AssetId == asset.Id, cancellationToken)
            .ConfigureAwait(false);

        AssetPurchaseDetail? purchase = await db.Set<AssetPurchaseDetail>()
            .AsNoTracking()
            .FirstOrDefaultAsync(detail => detail.AssetId == asset.Id, cancellationToken)
            .ConfigureAwait(false);

        var customValueRows = await db.Set<AssetCustomValue>()
            .AsNoTracking()
            .Where(value => value.AssetId == asset.Id)
            // Projected in SQL first, then keyed in memory. ToDictionaryAsync
            // applies its selectors client-side, so a navigation used as the key
            // is dereferenced after materialisation — and without an Include it
            // is null. The "!" made that a runtime NullReferenceException rather
            // than a compile error.
            .Select(value => new { FieldName = value.Definition!.FieldName, value.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var customValues = customValueRows
            .ToDictionary(row => row.FieldName, row => row.Value, StringComparer.Ordinal);

        List<AssetEvent> events = await db.Set<AssetEvent>()
            .AsNoTracking()
            .Where(entry => entry.AssetId == asset.Id)
            .OrderByDescending(entry => entry.EventOnUtc)
            .Take(TimelinePageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> locationNames = await locations
            .GetNamesAsync(asset.CurrentLocationId is { } branch ? [branch] : [], cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyDictionary<int, string> holderNames = await employees
            .GetNamesAsync(asset.CurrentEmployeeId is { } holder ? [holder] : [], cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(new AssetDetail(
            asset.Id,
            asset.AssetNumber,
            asset.AssetName,
            asset.SerialNumber,
            asset.Hostname,
            asset.CategoryName,
            asset.StatusName,
            asset.IsTerminal,
            asset.CurrentLocationId is { } locationId ? locationNames.GetValueOrDefault(locationId) : null,
            asset.CurrentEmployeeId is { } employeeId ? holderNames.GetValueOrDefault(employeeId) : null,
            asset.AcquisitionDate,
            // Computed on read from the acquisition date. A stored age is wrong
            // the day after it is written.
            asset.AcquisitionDate is { } acquired ? clock.Today.DayNumber - acquired.DayNumber : null,
            asset.QrCodeValue,
            asset.SapAssetNumber,
            asset.Remarks,
            hardware?.Make,
            hardware?.Model,
            hardware?.Processor,
            hardware?.MemoryGb,
            hardware?.StorageGb,
            software?.OperatingSystem,
            software?.Antivirus,
            purchase?.PurchaseCost,
            purchase?.WarrantyEndDate,
            customValues,
            [
                .. events.Select(entry => new TimelineEntry(
                    entry.Id,
                    entry.EventType,
                    entry.Description,
                    entry.EventOnUtc,
                    entry.PerformedBy,
                    entry.EmployeeNameSnapshot,
                    entry.LocationNameSnapshot))
            ],
            asset.RowVersion));
    }
}
