using System.Globalization;
using System.Text;

using FarImporter.Far;

namespace FarImporter.Import;

/// <summary>What the run did, in numbers, plus every row it refused.</summary>
internal sealed class ImportSummary
{
    public int RowsRead { get; set; }

    public int AssetsCreated { get; set; }

    public int AssetsUpdated { get; set; }

    public int AssetsUnchanged { get; set; }

    public int LocationsCreated { get; set; }

    public int CategoriesCreated { get; set; }

    public int VendorsCreated { get; set; }

    public int EmployeesCreated { get; set; }

    public List<FarRejection> Rejections { get; } = [];

    /// <summary>
    /// Rows the register itself disagrees with, kept apart from outright
    /// rejections: they were imported, but something in them is worth a look.
    /// </summary>
    public List<FarRejection> Warnings { get; } = [];

    public bool Succeeded => Rejections.Count == 0;

    public string Describe(bool dryRun)
    {
        StringBuilder text = new();

        text.AppendLine(dryRun
            ? "Dry run — nothing was written."
            : "Import complete.");

        text.AppendLine(CultureInfo.InvariantCulture, $"  rows read          {RowsRead}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  assets created     {AssetsCreated}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  assets updated     {AssetsUpdated}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  assets unchanged   {AssetsUnchanged}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  locations created  {LocationsCreated}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  categories created {CategoriesCreated}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  vendors created    {VendorsCreated}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  employees created  {EmployeesCreated}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  rows rejected      {Rejections.Count}");
        text.AppendLine(CultureInfo.InvariantCulture, $"  warnings           {Warnings.Count}");

        return text.ToString();
    }

    /// <summary>
    /// The rejected and flagged rows as CSV.
    /// </summary>
    /// <remarks>
    /// Written to a file rather than only to the console because a run over seven
    /// thousand rows can reject more than a terminal buffer holds, and a rejection
    /// nobody can read is a rejection nobody fixes.
    /// </remarks>
    public string ToCsv()
    {
        StringBuilder csv = new();

        csv.AppendLine("Severity,Row,AssetNumber,Reason");

        foreach (FarRejection rejection in Rejections)
        {
            Append(csv, "Rejected", rejection);
        }

        foreach (FarRejection warning in Warnings)
        {
            Append(csv, "Warning", warning);
        }

        return csv.ToString();
    }

    private static void Append(StringBuilder csv, string severity, FarRejection row)
    {
        csv.Append(severity)
           .Append(',')
           .Append(row.RowNumber.ToString(CultureInfo.InvariantCulture))
           .Append(',')
           .Append(Quote(row.AssetNumber))
           .Append(',')
           .Append(Quote(row.Reason))
           .AppendLine();
    }

    /// <summary>
    /// CSV quoting, applied always rather than when it looks necessary.
    /// </summary>
    /// <remarks>
    /// Asset names in this register contain commas ("Trolley_Abs Coated Pipe, 2m")
    /// and the reasons quote them back. Conditional quoting is the version that
    /// works on the sample and shifts every later column on the real file.
    /// </remarks>
    private static string Quote(string? value) =>
        $"\"{(value ?? string.Empty).Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
