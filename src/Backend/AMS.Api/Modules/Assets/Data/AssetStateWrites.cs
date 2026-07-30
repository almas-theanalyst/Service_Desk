using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Data;

/// <summary>
/// Implements the Assets write port. Every method changes the asset and appends
/// the timeline entry, so the two cannot come apart.
/// </summary>
/// <remarks>
/// Does not call <c>SaveChanges</c>. The caller owns the transaction — an
/// allocation approval also writes the approval row and the allocation row, and
/// all of it has to commit or none of it.
/// </remarks>
internal sealed class AssetStateWrites(
    AmsDbContext db,
    IClock clock,
    IUserContext user,
    ILocationLookup locations,
    IEmployeeLookup employees) : IAssetStateWrites
{
    public async Task SetHolderAsync(
        int assetId,
        int? employeeId,
        AssetEventEntry entry,
        CancellationToken cancellationToken)
    {
        Asset asset = await LoadAsync(assetId, cancellationToken).ConfigureAwait(false);
        asset.CurrentEmployeeId = employeeId;

        await AppendAsync(asset, entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task SetLocationAsync(
        int assetId,
        int locationId,
        AssetEventEntry entry,
        CancellationToken cancellationToken)
    {
        Asset asset = await LoadAsync(assetId, cancellationToken).ConfigureAwait(false);
        asset.CurrentLocationId = locationId;

        await AppendAsync(asset, entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task SetStatusAsync(
        int assetId,
        string statusName,
        AssetEventEntry entry,
        CancellationToken cancellationToken)
    {
        Asset asset = await LoadAsync(assetId, cancellationToken).ConfigureAwait(false);

        AssetStatus status = await db.Set<AssetStatus>()
            .FirstOrDefaultAsync(candidate => candidate.StatusName == statusName, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"Asset status '{statusName}' is not configured. Statuses are lookup rows, not free text.");

        asset.AssetStatusId = status.Id;

        await AppendAsync(asset, entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task AppendEventAsync(int assetId, AssetEventEntry entry, CancellationToken cancellationToken)
    {
        Asset asset = await LoadAsync(assetId, cancellationToken).ConfigureAwait(false);

        await AppendAsync(asset, entry, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Asset> LoadAsync(int assetId, CancellationToken cancellationToken) =>
        await db.Set<Asset>()
            .FirstOrDefaultAsync(asset => asset.Id == assetId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Asset {assetId} does not exist.");

    /// <summary>
    /// Appends the timeline row, resolving the name snapshots as it goes.
    /// </summary>
    /// <remarks>
    /// The snapshots sit beside the real ids so the entry still reads correctly
    /// after an employee is renamed or a branch recoded — "Allocated to Arun
    /// Prakash" should not silently become someone else's name because the row
    /// was reused.
    /// </remarks>
    private async Task AppendAsync(Asset asset, AssetEventEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        string? employeeName = null;
        string? locationName = null;

        if (entry.EmployeeId is { } employeeId)
        {
            IReadOnlyDictionary<int, string> names = await employees
                .GetNamesAsync([employeeId], cancellationToken)
                .ConfigureAwait(false);

            employeeName = names.GetValueOrDefault(employeeId);
        }

        if (entry.LocationId is { } locationId)
        {
            IReadOnlyDictionary<int, string> names = await locations
                .GetNamesAsync([locationId], cancellationToken)
                .ConfigureAwait(false);

            locationName = names.GetValueOrDefault(locationId);
        }

        db.Add(new AssetEvent
        {
            AssetId = asset.Id,
            EventType = entry.EventType,
            Description = entry.Description,
            EventOnUtc = clock.UtcNow,
            PerformedBy = user.DisplayName,
            EmployeeId = entry.EmployeeId,
            EmployeeNameSnapshot = employeeName,
            LocationId = entry.LocationId,
            LocationNameSnapshot = locationName,
            AllocationId = entry.AllocationId,
            MovementId = entry.MovementId,
            ServiceRequestId = entry.ServiceRequestId,
            ContractId = entry.ContractId,
        });
    }
}
