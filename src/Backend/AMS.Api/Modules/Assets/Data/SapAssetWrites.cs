using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Data;

/// <summary>Implements the inbound SAP port.</summary>
internal sealed class SapAssetWrites(AmsDbContext db, IClock clock) : ISapAssetWrites
{
    public async Task<SapApplyOutcome> ApplyAsync(SapAssetUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);

        Asset? asset = await db.Set<Asset>()
            .FirstOrDefaultAsync(candidate => candidate.SapAssetNumber == update.SapAssetNumber, cancellationToken)
            .ConfigureAwait(false);

        if (asset is null && !string.IsNullOrWhiteSpace(update.SerialNumber))
        {
            // The go-live case: nothing carries a SAP number yet, so the serial
            // is the only thing the two systems share. Once matched the SAP
            // number is written and the fallback is never needed for that asset
            // again.
            asset = await db.Set<Asset>()
                .FirstOrDefaultAsync(
                    candidate => candidate.SerialNumber == update.SerialNumber
                              && candidate.SapAssetNumber == null,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        if (asset is null)
        {
            // An asset in SAP that is not here is a reconciliation finding for a
            // person, not a row to invent from a finance extract.
            return SapApplyOutcome.Unmatched;
        }

        asset.SapAssetNumber = update.SapAssetNumber;
        asset.SapAssetClass = update.SapAssetClass ?? asset.SapAssetClass;
        asset.SapPlant = update.SapPlant ?? asset.SapPlant;
        asset.LastSapSyncOnUtc = clock.UtcNow;

        if (update.AcquisitionValue is not null || update.CapitalizationDate is not null)
        {
            AssetPurchaseDetail? purchase = await db.Set<AssetPurchaseDetail>()
                .FirstOrDefaultAsync(detail => detail.AssetId == asset.Id, cancellationToken)
                .ConfigureAwait(false);

            if (purchase is null)
            {
                purchase = new AssetPurchaseDetail { AssetId = asset.Id };
                db.Add(purchase);
            }

            // Null means SAP did not send the field, not that it is now blank.
            // Letting an absent field erase a figure would make a partial
            // extract destructive.
            purchase.PurchaseCost = update.AcquisitionValue ?? purchase.PurchaseCost;

            if (update.CapitalizationDate is not null)
            {
                purchase.PurchaseDate = DateOnly.FromDateTime(update.CapitalizationDate.Value);
            }
        }

        return SapApplyOutcome.Updated;
    }

    public async Task<(string? SapAssetNumber, string? SapPlant)> GetSapIdentityAsync(
        int assetId,
        CancellationToken cancellationToken)
    {
        var row = await db.Set<Asset>()
            .AsNoTracking()
            .Where(asset => asset.Id == assetId)
            .Select(asset => new { asset.SapAssetNumber, asset.SapPlant })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return (row?.SapAssetNumber, row?.SapPlant);
    }
}
