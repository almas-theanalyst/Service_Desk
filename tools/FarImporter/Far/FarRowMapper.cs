namespace FarImporter.Far;

/// <summary>What a register row says, once read rather than merely parsed.</summary>
internal sealed record MappedAsset
{
    public required string AssetNumber { get; init; }

    public required string AssetName { get; init; }

    public required string StatusName { get; init; }

    public required string CategoryName { get; init; }

    public string? LocationName { get; init; }

    public string? EmployeeCode { get; init; }

    public string? EmployeeName { get; init; }

    public string? SerialNumber { get; init; }

    public string? CostCentre { get; init; }

    public string? AssetClass { get; init; }

    public string? VendorName { get; init; }

    public string? PurchaseOrderNumber { get; init; }

    public string? InvoiceNumber { get; init; }

    public DateOnly? AcquisitionDate { get; init; }

    public decimal? PurchaseCost { get; init; }

    public DateOnly? WarrantyStartDate { get; init; }

    public DateOnly? WarrantyEndDate { get; init; }

    public DateOnly? CalibrationStartDate { get; init; }

    public DateOnly? CalibrationEndDate { get; init; }

    public string? Remarks { get; init; }
}

/// <summary>A row that could not be mapped, and why, in terms a person can act on.</summary>
internal sealed record FarRejection(int RowNumber, string? AssetNumber, string Reason);

/// <summary>
/// Reads meaning out of a register row.
/// </summary>
/// <remarks>
/// Pure and static on purpose: every judgement below is a claim about what the
/// source data means, and claims deserve tests. None of them are obvious from
/// the column names, and several are the opposite of what the column names
/// suggest.
/// </remarks>
internal static class FarRowMapper
{
    /// <summary>Statuses seeded by the assets module. Spelling has to match — they resolve by name.</summary>
    internal const string StatusInStock = "In Stock";
    internal const string StatusAllocated = "Allocated";
    internal const string StatusDisposed = "Disposed";

    /// <summary>Where assets whose register category is blank or unrecognised land.</summary>
    internal const string UncategorisedCategory = "Uncategorised";

    public static bool TryMap(FarRow row, out MappedAsset mapped, out FarRejection? rejection)
    {
        ArgumentNullException.ThrowIfNull(row);

        mapped = null!;
        rejection = null;

        if (string.IsNullOrWhiteSpace(row.AssetNumber))
        {
            rejection = new FarRejection(row.RowNumber, null, "No asset number.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(row.AssetName))
        {
            rejection = new FarRejection(row.RowNumber, row.AssetNumber, "No asset name.");
            return false;
        }

        mapped = new MappedAsset
        {
            AssetNumber = row.AssetNumber.Trim(),
            AssetName = row.AssetName.Trim(),
            StatusName = ResolveStatus(row),
            CategoryName = ResolveCategory(row),
            LocationName = row.Branch?.Trim(),
            EmployeeCode = Held(row) ? row.EmployeeCode?.Trim() : null,
            EmployeeName = Held(row) ? row.EmployeeName?.Trim() : null,
            SerialNumber = row.SerialNumber?.Trim(),
            CostCentre = row.CostCentre?.Trim(),
            AssetClass = row.AssetClass?.Trim(),
            VendorName = row.VendorName?.Trim(),
            PurchaseOrderNumber = row.PurchaseOrderNumber?.Trim(),
            InvoiceNumber = row.InvoiceNumber?.Trim(),
            AcquisitionDate = row.FirstAcquisitionDate,
            PurchaseCost = ResolveCost(row),
            WarrantyStartDate = row.WarrantyStartDate,
            WarrantyEndDate = row.WarrantyEndDate,
            CalibrationStartDate = row.CalibrationStartDate,
            CalibrationEndDate = row.CalibrationEndDate,
            Remarks = ResolveRemarks(row),
        };

        return true;
    }

    /// <summary>
    /// Whether the register says this asset has actually left.
    /// </summary>
    /// <remarks>
    /// The quantity, never the date. "Disposal Date" is populated on all 7,413
    /// rows — including assets in daily use — with values clustered in 2032, 2035
    /// and 2027. It is a depreciation horizon the export happens to label as a
    /// disposal, and reading it literally marks the entire register disposed:
    /// every asset terminal, nothing allocatable, and an import that "succeeded".
    /// <para>
    /// "Disposal Qty" is populated on twelve rows, which matches the twelve rows
    /// carrying a "Disposal Gross Value". Those twelve are the real disposals.
    /// </para>
    /// </remarks>
    internal static bool IsDisposed(FarRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return row.DisposalQuantity is > 0;
    }

    /// <summary>
    /// Whether somebody holds it.
    /// </summary>
    /// <remarks>
    /// A disposed asset holds nobody, whatever the employee columns still say —
    /// the register keeps the last holder on a written-off row, and carrying that
    /// through would show people assets they handed back years ago.
    /// </remarks>
    private static bool Held(FarRow row) =>
        !IsDisposed(row) && !string.IsNullOrWhiteSpace(row.EmployeeCode);

    /// <summary>
    /// The lifecycle status.
    /// </summary>
    /// <remarks>
    /// Derived, because the register's own "Status" column is not one: its two
    /// values are "Post" and "New", which describe whether the accounting entry
    /// has been posted, not where the asset is. Mapping it to a lifecycle would
    /// put 7,381 assets into a state called "Post".
    /// </remarks>
    internal static string ResolveStatus(FarRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (IsDisposed(row))
        {
            return StatusDisposed;
        }

        return string.IsNullOrWhiteSpace(row.EmployeeCode) ? StatusInStock : StatusAllocated;
    }

    /// <summary>
    /// The category, falling back rather than failing.
    /// </summary>
    /// <remarks>
    /// A row with no category is still an asset the organisation owns, and
    /// rejecting it would leave the register in AMS quietly smaller than the
    /// register in the spreadsheet — the one discrepancy an asset system must
    /// never have. It lands somewhere visible instead, so it can be corrected.
    /// </remarks>
    internal static string ResolveCategory(FarRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return string.IsNullOrWhiteSpace(row.AssetCategory)
            ? UncategorisedCategory
            : row.AssetCategory.Trim();
    }

    /// <summary>
    /// What the asset cost.
    /// </summary>
    /// <remarks>
    /// Gross value first: it is the original value plus any capitalised additions,
    /// so on the rows where the two differ it is the figure that reconciles
    /// against the balance sheet. Zero is treated as absent — the register writes
    /// 0 where a value was never captured, and a purchase cost of exactly nothing
    /// asserts something the source does not.
    /// </remarks>
    internal static decimal? ResolveCost(FarRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (row.GrossValue is > 0)
        {
            return row.GrossValue;
        }

        return row.OriginalValue is > 0 ? row.OriginalValue : null;
    }

    /// <summary>
    /// The note that travels with the asset.
    /// </summary>
    /// <remarks>
    /// The register's physical location ("Building-2_EPL") is kept here rather
    /// than dropped. AMS has one level of location and the register has two —
    /// branch and spot within it — and the finer one is what a person actually
    /// uses to go and find the thing during a physical verification.
    /// </remarks>
    internal static string? ResolveRemarks(FarRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        List<string> parts = [];

        if (!string.IsNullOrWhiteSpace(row.Location))
        {
            parts.Add($"Location: {row.Location.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(row.TechnicalGroup))
        {
            parts.Add($"Group: {row.TechnicalGroup.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(row.Narration))
        {
            parts.Add(row.Narration.Trim());
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }
}
