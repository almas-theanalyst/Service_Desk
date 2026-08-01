namespace FarImporter.Far;

/// <summary>
/// One line of the Fixed Asset Register, as it appears in the workbook.
/// </summary>
/// <remarks>
/// Deliberately unopinionated: every field is nullable and nothing is coerced
/// beyond the cell's own type. Interpretation belongs to <see cref="FarRowMapper"/>
/// so the reading and the meaning can be tested apart — a column that changes
/// shape is a reader problem, a column that changes meaning is a mapping one,
/// and conflating them makes both untestable.
/// <para>
/// Only the columns the register actually populates are here. The export carries
/// sixty-four, of which several are template scaffolding: "Depreciation
/// Percentage" is present on every row and always zero, "PhysicalCondition" has
/// exactly one value across seven thousand rows, and "EmpEMailAddress" is filled
/// on three. Carrying them into the domain would be carrying noise.
/// </para>
/// </remarks>
internal sealed record FarRow
{
    /// <summary>Workbook row number, 1-based, for error reporting that a human can act on.</summary>
    public required int RowNumber { get; init; }

    public string? AssetNumber { get; init; }

    public string? AssetName { get; init; }

    public string? SerialNumber { get; init; }

    /// <summary>The legal entity or site — 24 of them. Maps to an AMS location.</summary>
    public string? Branch { get; init; }

    /// <summary>The physical spot inside a branch ("Building-2_EPL") — 526 of them.</summary>
    public string? Location { get; init; }

    /// <summary>Nine values: Computers, Furniture &amp; Fixtures, Plant &amp; Machinery, and so on.</summary>
    public string? AssetCategory { get; init; }

    /// <summary>The finance-side class, kept as SAP's own classification.</summary>
    public string? AssetClass { get; init; }

    public string? TechnicalGroup { get; init; }

    public string? CostCentre { get; init; }

    public string? EmployeeCode { get; init; }

    public string? EmployeeName { get; init; }

    public string? VendorName { get; init; }

    public string? PurchaseOrderNumber { get; init; }

    public string? InvoiceNumber { get; init; }

    public DateOnly? FirstAcquisitionDate { get; init; }

    /// <summary>Present on every row including live assets — see <see cref="FarRowMapper"/>.</summary>
    public DateOnly? DisposalDate { get; init; }

    /// <summary>The only trustworthy disposal signal. Non-null on twelve rows of 7,413.</summary>
    public decimal? DisposalQuantity { get; init; }

    public decimal? OriginalValue { get; init; }

    public decimal? GrossValue { get; init; }

    public decimal? NetBookValue { get; init; }

    public DateOnly? WarrantyStartDate { get; init; }

    public DateOnly? WarrantyEndDate { get; init; }

    public DateOnly? CalibrationStartDate { get; init; }

    public DateOnly? CalibrationEndDate { get; init; }

    /// <summary>Free text the register uses for condition notes.</summary>
    public string? Narration { get; init; }

    public string? PhysicalCondition { get; init; }
}
