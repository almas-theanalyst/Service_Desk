using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Organization.Domain;

using FarImporter.Far;

using Microsoft.EntityFrameworkCore;

namespace FarImporter.Import;

/// <summary>
/// Loads a mapped register into the database.
/// </summary>
/// <remarks>
/// Re-runnable by design. The register is re-exported monthly and the same file
/// may be loaded twice after a partial failure, so every write is keyed on
/// something the source owns — the asset number, the branch name, the employee
/// code — and a second run over an unchanged file creates nothing. An importer
/// that can only be run once is an importer nobody dares run.
/// <para>
/// Reference data is created rather than demanded. Requiring 24 branches, 9
/// categories, 265 vendors and 930 employees to exist before the first import
/// means hand-entering them from the same spreadsheet, which is the job the tool
/// exists to do.
/// </para>
/// </remarks>
internal sealed class FarImportRunner(AmsDbContext db, IClock clock)
{
    private const string ImportUser = "far-import";

    public async Task<ImportSummary> RunAsync(
        IReadOnlyList<FarRow> rows,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);

        ImportSummary summary = new() { RowsRead = rows.Count };

        List<MappedAsset> mapped = [];

        foreach (FarRow row in rows)
        {
            if (FarRowMapper.TryMap(row, out MappedAsset asset, out FarRejection? rejection, summary.Warnings))
            {
                mapped.Add(asset);
            }
            else if (rejection is not null)
            {
                summary.Rejections.Add(rejection);
            }
        }

        // Duplicates inside one file are the source's problem, not the database's:
        // the last row would silently overwrite the first and the run would report
        // a success it did not have. Reported, and the first occurrence kept.
        Dictionary<string, MappedAsset> unique = new(StringComparer.OrdinalIgnoreCase);

        foreach (MappedAsset asset in mapped)
        {
            if (!unique.TryAdd(asset.AssetNumber, asset))
            {
                summary.Warnings.Add(new FarRejection(
                    0,
                    asset.AssetNumber,
                    "Asset number appears more than once in the file; the first row was kept."));
            }
        }

        Dictionary<string, int> statuses = await ResolveStatusesAsync(db, cancellationToken).ConfigureAwait(false);

        Dictionary<string, int> locations = await ResolveLocationsAsync(unique.Values, summary, cancellationToken).ConfigureAwait(false);
        Dictionary<string, int> categories = await ResolveCategoriesAsync(unique.Values, summary, cancellationToken).ConfigureAwait(false);
        Dictionary<string, int> vendors = await ResolveVendorsAsync(unique.Values, summary, cancellationToken).ConfigureAwait(false);
        Dictionary<string, int> employees = await ResolveEmployeesAsync(unique.Values, locations, summary, cancellationToken).ConfigureAwait(false);

        await UpsertAssetsAsync(unique.Values, statuses, locations, categories, vendors, employees, summary, cancellationToken)
            .ConfigureAwait(false);

        // Saved on a dry run too, and rolled back by the caller's transaction.
        //
        // Returning before this is what an earlier version did, and it made
        // --dry-run worse than useless: it reported 7,413 assets ready to import
        // and 0 rejections, then the real run failed on the first batch because
        // one asset's remarks were 1,396 characters against a 1,000-character
        // column. The dry run had counted rows it never attempted to write.
        //
        // A rehearsal that skips the step which fails is not a rehearsal. Every
        // constraint the database has — lengths, keys, nullability — is only
        // enforced here, so this line has to run for the answer to mean anything.
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return summary;
    }

    /// <summary>
    /// The lifecycle statuses, which the importer reads and never creates.
    /// </summary>
    /// <remarks>
    /// Reference data the assets module seeds and its own writes resolve by name.
    /// Inventing one here would produce a status no other part of the app knows
    /// about, and assets parked in a state nothing can move them out of.
    /// </remarks>
    private static async Task<Dictionary<string, int>> ResolveStatusesAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<AssetStatus> rows = await db.Set<AssetStatus>()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var statuses = rows.ToDictionary(
            status => status.StatusName,
            status => status.Id,
            StringComparer.OrdinalIgnoreCase);

        foreach (string required in
                 new[] { FarRowMapper.StatusInStock, FarRowMapper.StatusAllocated, FarRowMapper.StatusDisposed })
        {
            if (!statuses.ContainsKey(required))
            {
                throw new InvalidOperationException(
                    $"The database has no '{required}' asset status. Run the API once so the " +
                    "assets module seeds its reference data before importing.");
            }
        }

        return statuses;
    }

    private async Task<Dictionary<string, int>> ResolveLocationsAsync(
        IEnumerable<MappedAsset> assets,
        ImportSummary summary,
        CancellationToken cancellationToken)
    {
        Dictionary<string, int> known = await db.Set<Location>()
            .ToDictionaryAsync(row => row.LocationName, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        HashSet<string> codes = [.. await db.Set<Location>()
            .Select(row => row.LocationCode)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        foreach (string name in Distinct(assets.Select(asset => asset.LocationName)))
        {
            if (known.ContainsKey(name))
            {
                continue;
            }

            Location location = new()
            {
                LocationName = name,
                LocationCode = UniqueCode(name, codes),
                IsActive = true,
            };

            db.Add(location);
            known[name] = 0;
            summary.LocationsCreated++;
        }

        await FlushAsync(cancellationToken).ConfigureAwait(false);

        return await db.Set<Location>()
            .ToDictionaryAsync(row => row.LocationName, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Dictionary<string, int>> ResolveCategoriesAsync(
        IEnumerable<MappedAsset> assets,
        ImportSummary summary,
        CancellationToken cancellationToken)
    {
        Dictionary<string, int> known = await db.Set<AssetCategory>()
            .ToDictionaryAsync(row => row.CategoryName, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        foreach (string name in Distinct(assets.Select(asset => asset.CategoryName)))
        {
            if (known.ContainsKey(name))
            {
                continue;
            }

            db.Add(new AssetCategory { CategoryName = name, IsActive = true });
            known[name] = 0;
            summary.CategoriesCreated++;
        }

        await FlushAsync(cancellationToken).ConfigureAwait(false);

        return await db.Set<AssetCategory>()
            .ToDictionaryAsync(row => row.CategoryName, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Dictionary<string, int>> ResolveVendorsAsync(
        IEnumerable<MappedAsset> assets,
        ImportSummary summary,
        CancellationToken cancellationToken)
    {
        Dictionary<string, int> known = await db.Set<Vendor>()
            .ToDictionaryAsync(row => row.VendorName, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        foreach (string name in Distinct(assets.Select(asset => asset.VendorName)))
        {
            if (known.ContainsKey(name))
            {
                continue;
            }

            db.Add(new Vendor { VendorName = name, IsActive = true });
            known[name] = 0;
            summary.VendorsCreated++;
        }

        await FlushAsync(cancellationToken).ConfigureAwait(false);

        return await db.Set<Vendor>()
            .ToDictionaryAsync(row => row.VendorName, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Employees, keyed on the payroll code rather than the name.
    /// </summary>
    /// <remarks>
    /// The register carries one code under two spellings ("Ashish." and
    /// "AshishB"). Keying on the name would make that one person into two, each
    /// holding half their assets; keying on the code keeps them one and flags the
    /// disagreement instead of silently choosing.
    /// </remarks>
    private async Task<Dictionary<string, int>> ResolveEmployeesAsync(
        IEnumerable<MappedAsset> assets,
        Dictionary<string, int> locations,
        ImportSummary summary,
        CancellationToken cancellationToken)
    {
        Dictionary<string, int> known = await db.Set<Employee>()
            .ToDictionaryAsync(row => row.EmployeeCode, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        Dictionary<string, MappedAsset> byCode = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, HashSet<string>> namesByCode = new(StringComparer.OrdinalIgnoreCase);

        foreach (MappedAsset asset in assets)
        {
            if (string.IsNullOrWhiteSpace(asset.EmployeeCode) || string.IsNullOrWhiteSpace(asset.EmployeeName))
            {
                continue;
            }

            byCode.TryAdd(asset.EmployeeCode, asset);

            if (!namesByCode.TryGetValue(asset.EmployeeCode, out HashSet<string>? names))
            {
                names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                namesByCode[asset.EmployeeCode] = names;
            }

            names.Add(asset.EmployeeName);
        }

        foreach ((string code, HashSet<string> names) in namesByCode.Where(pair => pair.Value.Count > 1))
        {
            summary.Warnings.Add(new FarRejection(
                0,
                code,
                $"Employee code carries more than one name ({string.Join(", ", names.Order())}); the first was used."));
        }

        foreach ((string code, MappedAsset asset) in byCode)
        {
            if (known.ContainsKey(code))
            {
                continue;
            }

            db.Add(new Employee
            {
                EmployeeCode = code,
                FullName = asset.EmployeeName!,
                LocationId = asset.LocationName is not null && locations.TryGetValue(asset.LocationName, out int locationId)
                    ? locationId
                    : null,
                IsActive = true,
            });

            summary.EmployeesCreated++;
        }

        await FlushAsync(cancellationToken).ConfigureAwait(false);

        return await db.Set<Employee>()
            .ToDictionaryAsync(row => row.EmployeeCode, row => row.Id, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task UpsertAssetsAsync(
        IEnumerable<MappedAsset> assets,
        Dictionary<string, int> statuses,
        Dictionary<string, int> locations,
        Dictionary<string, int> categories,
        Dictionary<string, int> vendors,
        Dictionary<string, int> employees,
        ImportSummary summary,
        CancellationToken cancellationToken)
    {
        // IgnoreQueryFilters so a previously scrapped asset is found and updated
        // rather than inserted a second time. The soft-delete filter would hide it,
        // and the unique index on the asset number would then fail the whole run —
        // or worse, would not exist and leave two rows for one asset.
        Dictionary<string, Asset> existing = await db.Set<Asset>()
            .IgnoreQueryFilters()
            .ToDictionaryAsync(row => row.AssetNumber, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);

        Dictionary<int, AssetPurchaseDetail> purchases = await db.Set<AssetPurchaseDetail>()
            .ToDictionaryAsync(row => row.AssetId, cancellationToken)
            .ConfigureAwait(false);

        foreach (MappedAsset mapped in assets)
        {
            int categoryId = categories[mapped.CategoryName];
            int statusId = statuses[mapped.StatusName];

            int? locationId = mapped.LocationName is not null && locations.TryGetValue(mapped.LocationName, out int resolved)
                ? resolved
                : null;

            int? employeeId = mapped.EmployeeCode is not null && employees.TryGetValue(mapped.EmployeeCode, out int holder)
                ? holder
                : null;

            if (existing.TryGetValue(mapped.AssetNumber, out Asset? asset))
            {
                bool changed = Apply(asset, mapped, categoryId, statusId, locationId, employeeId);

                if (changed)
                {
                    asset.ModifiedOnUtc = clock.UtcNow;
                    asset.ModifiedBy = ImportUser;
                    summary.AssetsUpdated++;
                }
                else
                {
                    summary.AssetsUnchanged++;
                }
            }
            else
            {
                asset = new Asset
                {
                    AssetNumber = mapped.AssetNumber,
                    CreatedOnUtc = clock.UtcNow,
                    CreatedBy = ImportUser,
                };

                Apply(asset, mapped, categoryId, statusId, locationId, employeeId);

                db.Add(asset);
                existing[mapped.AssetNumber] = asset;
                summary.AssetsCreated++;
            }

            UpsertPurchase(asset, mapped, vendors, purchases);
        }
    }

    /// <summary>Copies the mapped values onto the entity, reporting whether anything moved.</summary>
    private static bool Apply(
        Asset asset,
        MappedAsset mapped,
        int categoryId,
        int statusId,
        int? locationId,
        int? employeeId)
    {
        bool changed =
            asset.AssetName != mapped.AssetName ||
            asset.SerialNumber != mapped.SerialNumber ||
            asset.AssetCategoryId != categoryId ||
            asset.AssetStatusId != statusId ||
            asset.CurrentLocationId != locationId ||
            asset.CurrentEmployeeId != employeeId ||
            asset.CostCenter != mapped.CostCentre ||
            asset.AcquisitionDate != mapped.AcquisitionDate ||
            asset.SapAssetClass != mapped.AssetClass ||
            asset.SapAssetNumber != mapped.AssetNumber ||
            asset.CalibrationStartDate != mapped.CalibrationStartDate ||
            asset.CalibrationEndDate != mapped.CalibrationEndDate ||
            asset.Remarks != mapped.Remarks;

        asset.AssetName = mapped.AssetName;
        asset.SerialNumber = mapped.SerialNumber;
        asset.AssetCategoryId = categoryId;
        asset.AssetStatusId = statusId;
        asset.CurrentLocationId = locationId;
        asset.CurrentEmployeeId = employeeId;
        asset.CostCenter = mapped.CostCentre;
        asset.AcquisitionDate = mapped.AcquisitionDate;
        asset.SapAssetClass = mapped.AssetClass;

        // The register is SAP's own export, so its asset number is the SAP asset
        // number. Held in both places because AssetNumber is what people read and
        // SapAssetNumber is what the sync matches on, and the day AMS starts
        // issuing its own numbers those stop being the same string.
        asset.SapAssetNumber = mapped.AssetNumber;

        asset.CalibrationStartDate = mapped.CalibrationStartDate;
        asset.CalibrationEndDate = mapped.CalibrationEndDate;
        asset.Remarks = mapped.Remarks;

        return changed;
    }

    private void UpsertPurchase(
        Asset asset,
        MappedAsset mapped,
        Dictionary<string, int> vendors,
        Dictionary<int, AssetPurchaseDetail> purchases)
    {
        bool hasAnything =
            mapped.PurchaseCost is not null ||
            mapped.VendorName is not null ||
            mapped.PurchaseOrderNumber is not null ||
            mapped.InvoiceNumber is not null ||
            mapped.WarrantyStartDate is not null ||
            mapped.WarrantyEndDate is not null;

        if (!hasAnything)
        {
            return;
        }

        int? vendorId = mapped.VendorName is not null && vendors.TryGetValue(mapped.VendorName, out int resolved)
            ? resolved
            : null;

        // A new asset has no key yet, so its purchase row is attached through the
        // navigation and let EF order the inserts.
        if (asset.Id == 0 || !purchases.TryGetValue(asset.Id, out AssetPurchaseDetail? purchase))
        {
            purchase = new AssetPurchaseDetail
            {
                Asset = asset,
                CreatedOnUtc = clock.UtcNow,
                CreatedBy = ImportUser,
            };

            db.Add(purchase);

            if (asset.Id != 0)
            {
                purchases[asset.Id] = purchase;
            }
        }
        else
        {
            purchase.ModifiedOnUtc = clock.UtcNow;
            purchase.ModifiedBy = ImportUser;
        }

        purchase.VendorId = vendorId;
        purchase.PurchaseOrderNumber = mapped.PurchaseOrderNumber;
        purchase.InvoiceNumber = mapped.InvoiceNumber;
        purchase.PurchaseCost = mapped.PurchaseCost;
        purchase.PurchaseDate = mapped.AcquisitionDate;
        purchase.WarrantyStartDate = mapped.WarrantyStartDate;
        purchase.WarrantyEndDate = mapped.WarrantyEndDate;
    }

    /// <summary>
    /// Writes the pending reference rows so the next lookup can see their keys.
    /// </summary>
    /// <remarks>
    /// Reference data is saved before the assets that point at it because an asset
    /// needs a real category id. The whole run is inside one transaction from the
    /// caller, so a later failure still takes these back out with it.
    /// </remarks>
    private async Task FlushAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

    private static IEnumerable<string> Distinct(IEnumerable<string?> values) =>
        values.Where(value => !string.IsNullOrWhiteSpace(value))
              .Select(value => value!.Trim())
              .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A short code for a branch that arrived with a name and nothing else.
    /// </summary>
    /// <remarks>
    /// Location codes are how people refer to a site in conversation and on labels,
    /// so they have to be stable and unique. Derived from the name and then
    /// disambiguated, rather than a sequence number, because "FUJUP" tells somebody
    /// which branch they are looking at and "LOC-17" does not.
    /// </remarks>
    internal static string UniqueCode(string name, HashSet<string> taken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(taken);

        string letters = new([.. name.Where(char.IsLetterOrDigit)]);

        string root = (letters.Length == 0 ? "LOC" : letters)
            .ToUpperInvariant();

        string candidate = root[..Math.Min(10, root.Length)];

        int suffix = 2;

        while (!taken.Add(candidate))
        {
            string tail = suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
            candidate = string.Concat(root[..Math.Min(10 - tail.Length, root.Length)], tail);
            suffix++;
        }

        return candidate;
    }
}
