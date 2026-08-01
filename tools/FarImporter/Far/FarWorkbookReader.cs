using System.Globalization;

using ClosedXML.Excel;

namespace FarImporter.Far;

/// <summary>
/// Turns the FAR workbook into <see cref="FarRow"/> values.
/// </summary>
/// <remarks>
/// Columns are found by their heading, never by position. The export is produced
/// by a reporting tool that has already reordered and inserted columns between
/// revisions, and a positional reader survives that by reading the wrong data
/// rather than by failing — asset numbers arriving in the serial column is a
/// silent corruption that looks like a successful import.
/// <para>
/// The heading row is located rather than assumed, because the sheet opens with
/// a title block ("Fujitec India Pvt Ltd", "PAN India - Fixed asset register")
/// above it, and the number of preamble lines is a formatting choice nobody
/// promised to keep.
/// </para>
/// </remarks>
internal sealed class FarWorkbookReader
{
    /// <summary>Headings that must all be present before a sheet is treated as a FAR.</summary>
    private static readonly string[] RequiredHeadings = ["Asset No", "Asset Name", "Branch"];

    /// <summary>How far into the sheet to look for the heading row before giving up.</summary>
    private const int MaximumPreambleRows = 20;

    public IReadOnlyList<FarRow> Read(Stream workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);

        using XLWorkbook book = new(workbook);

        IXLWorksheet sheet = book.Worksheets.First();

        int headingRow = FindHeadingRow(sheet);

        Dictionary<string, int> columns = MapColumns(sheet, headingRow);

        List<FarRow> rows = [];

        // LastRowUsed rather than a fixed count: the export pads with formatting-only
        // rows past the data, and treating those as assets creates blank records.
        int lastRow = sheet.LastRowUsed()?.RowNumber() ?? headingRow;

        for (int number = headingRow + 1; number <= lastRow; number++)
        {
            IXLRow row = sheet.Row(number);

            string? assetNumber = Text(row, columns, "Asset No");

            // The asset number is the register's own key. A row without one is
            // padding, a subtotal or a stray note — not an asset, and inventing an
            // identifier for it would put a row in the register that nothing in the
            // source can be reconciled against.
            if (string.IsNullOrWhiteSpace(assetNumber))
            {
                continue;
            }

            rows.Add(new FarRow
            {
                RowNumber = number,
                AssetNumber = assetNumber,
                AssetName = Text(row, columns, "Asset Name"),
                SerialNumber = Text(row, columns, "ManufactureSerialNumber"),
                Branch = Text(row, columns, "Branch"),
                Location = Text(row, columns, "Location"),
                AssetCategory = Text(row, columns, "Asset Category"),
                AssetClass = Text(row, columns, "Asset Class"),
                TechnicalGroup = Text(row, columns, "TechnicalGroup"),
                CostCentre = Text(row, columns, "Cost Centre"),
                EmployeeCode = Text(row, columns, "EmployeeUniqueID"),
                EmployeeName = Text(row, columns, "EmployeeName"),
                VendorName = Text(row, columns, "Vendor Name"),
                PurchaseOrderNumber = Text(row, columns, "Purchase Order No"),
                InvoiceNumber = Text(row, columns, "Invoice No"),
                FirstAcquisitionDate = Date(row, columns, "First Acquisition Date"),
                DisposalDate = Date(row, columns, "Disposal Date"),
                DisposalQuantity = Number(row, columns, "Disposal Qty"),
                // "Orignal Value" is spelt that way in the source. Corrected here it
                // would simply not be found.
                OriginalValue = Number(row, columns, "Orignal Value"),
                GrossValue = Number(row, columns, "Gross Value"),
                NetBookValue = Number(row, columns, "Net Book Value"),
                WarrantyStartDate = Date(row, columns, "WarrantyPeriodStartDate"),
                WarrantyEndDate = Date(row, columns, "WarrantyPeriodEndDate"),
                CalibrationStartDate = Date(row, columns, "CalibrationStartDate"),
                CalibrationEndDate = Date(row, columns, "CalibrationEndDate"),
                Narration = Text(row, columns, "Narration"),
                PhysicalCondition = Text(row, columns, "PhysicalCondition"),
            });
        }

        return rows;
    }

    private static int FindHeadingRow(IXLWorksheet sheet)
    {
        for (int number = 1; number <= MaximumPreambleRows; number++)
        {
            var headings = sheet.Row(number)
                .CellsUsed()
                .Select(cell => cell.GetString().Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (RequiredHeadings.All(heading => headings.Contains(heading)))
            {
                return number;
            }
        }

        throw new InvalidDataException(
            $"No heading row in the first {MaximumPreambleRows} rows carrying all of: " +
            string.Join(", ", RequiredHeadings) +
            ". This does not look like a Fixed Asset Register export.");
    }

    private static Dictionary<string, int> MapColumns(IXLWorksheet sheet, int headingRow)
    {
        Dictionary<string, int> columns = new(StringComparer.OrdinalIgnoreCase);

        foreach (IXLCell cell in sheet.Row(headingRow).CellsUsed())
        {
            string heading = cell.GetString().Trim();

            // First occurrence wins. The export repeats a couple of headings in
            // trailing scaffolding columns, and the leftmost is the populated one.
            if (heading.Length > 0)
            {
                columns.TryAdd(heading, cell.Address.ColumnNumber);
            }
        }

        return columns;
    }

    private static string? Text(IXLRow row, Dictionary<string, int> columns, string heading)
    {
        if (!columns.TryGetValue(heading, out int column))
        {
            return null;
        }

        string value = row.Cell(column).GetString().Trim();

        return value.Length == 0 ? null : value;
    }

    /// <summary>
    /// A numeric cell as <see cref="decimal"/>.
    /// </summary>
    /// <remarks>
    /// Never through <c>double</c>: these are currency figures that reach SAP
    /// financial postings, and <c>System.Double</c> is banned outright for exactly
    /// this path (BannedSymbols.txt). Values arrive as text on some rows, so a
    /// text fallback parses with the invariant culture rather than the machine's —
    /// a comma decimal separator on an Indian-locale server would otherwise read
    /// 4,500 as 45000.
    /// </remarks>
    private static decimal? Number(IXLRow row, Dictionary<string, int> columns, string heading)
    {
        if (!columns.TryGetValue(heading, out int column))
        {
            return null;
        }

        IXLCell cell = row.Cell(column);

        if (cell.IsEmpty())
        {
            return null;
        }

        if (cell.TryGetValue(out decimal value))
        {
            return value;
        }

        string text = cell.GetString().Trim().Replace(",", string.Empty, StringComparison.Ordinal);

        return decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed)
            ? parsed
            : null;
    }

    private static DateOnly? Date(IXLRow row, Dictionary<string, int> columns, string heading)
    {
        if (!columns.TryGetValue(heading, out int column))
        {
            return null;
        }

        IXLCell cell = row.Cell(column);

        if (cell.IsEmpty())
        {
            return null;
        }

        if (cell.TryGetValue(out DateTime value))
        {
            return DateOnly.FromDateTime(value);
        }

        // Some date columns are exported as text ("Nov 30 2021 12:00AM").
        string text = cell.GetString().Trim();

        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed)
            ? DateOnly.FromDateTime(parsed)
            : null;
    }
}
