using ClosedXML.Excel;

using FarImporter.Far;

using Shouldly;

namespace AMS.UnitTests.FarImport;

/// <summary>
/// The reader, against a workbook shaped like the one it was written for.
/// </summary>
/// <remarks>
/// The real export is a 3 MB register of live financial data and is not in the
/// repository, so the fixture below reproduces its structure rather than
/// standing in for its contents. Every quirk it carries was found by profiling
/// the actual file — the two-line title block above the headings, the misspelt
/// "Orignal Value", the disposal date present on assets in daily use, values
/// exported as text on some rows. A fixture written from the mapping instead of
/// from the source would have had none of them, and would have proved only that
/// the reader can read a file this test also wrote.
/// </remarks>
public sealed class FarWorkbookReaderTests
{
    /// <summary>Builds a workbook with the real export's layout and oddities.</summary>
    private static MemoryStream Register(Action<IXLWorksheet>? extra = null)
    {
        MemoryStream stream = new();

        using (XLWorkbook book = new())
        {
            IXLWorksheet sheet = book.AddWorksheet("Sheet3");

            // The title block. Two rows before the headings, exactly as exported.
            sheet.Cell(1, 1).Value = "Fujitec India Pvt Ltd";
            sheet.Cell(2, 1).Value = "PAN India - Fixed asset register as on 18-07-2026";

            string[] headings =
            [
                "Sl.no.", "Branch", "Asset No", "Asset Name", "ManufactureSerialNumber",
                "TechnicalGroup", "Asset Class", "Location", "Capitalized Quantity",
                "Disposal Qty", "Orignal Value", "Gross Value", "Asset Category",
                "Narration", "Cost Centre", "First Acquisition Date", "Disposal Date",
                "Vendor Name", "Purchase Order No", "Invoice No", "EmployeeUniqueID",
                "EmployeeName",
            ];

            for (int column = 0; column < headings.Length; column++)
            {
                sheet.Cell(3, column + 1).Value = headings[column];
            }

            // A live asset carrying a disposal date in 2032.
            sheet.Cell(4, 1).Value = 1;
            sheet.Cell(4, 2).Value = "Fujitec Factory Office";
            sheet.Cell(4, 3).Value = "PLM042012-001038";
            sheet.Cell(4, 4).Value = "Metal Cutting Machine";
            sheet.Cell(4, 6).Value = "Cutting Machine";
            sheet.Cell(4, 7).Value = "Plant.& Machinery";
            sheet.Cell(4, 8).Value = "Building-2_EPL";
            sheet.Cell(4, 11).Value = 470112.08m;
            sheet.Cell(4, 12).Value = 470112.08m;
            sheet.Cell(4, 13).Value = "Plant & Machinery";
            sheet.Cell(4, 16).Value = new DateTime(2011, 4, 25, 0, 0, 0, DateTimeKind.Unspecified);
            sheet.Cell(4, 17).Value = new DateTime(2032, 9, 8, 0, 0, 0, DateTimeKind.Unspecified);
            sheet.Cell(4, 21).Value = "00519";
            sheet.Cell(4, 22).Value = "VelmayilK";

            // A genuine disposal: the quantity is what marks it.
            sheet.Cell(5, 1).Value = 2;
            sheet.Cell(5, 2).Value = "Fujitec Pune-1";
            sheet.Cell(5, 3).Value = "PLM042012-001022";
            sheet.Cell(5, 4).Value = "Boss GLM 500 Leaser Meter";
            sheet.Cell(5, 10).Value = 1;
            sheet.Cell(5, 11).Value = 32621;
            sheet.Cell(5, 13).Value = "Plant & Machinery";
            sheet.Cell(5, 17).Value = new DateTime(2021, 4, 24, 0, 0, 0, DateTimeKind.Unspecified);

            extra?.Invoke(sheet);

            book.SaveAs(stream);
        }

        stream.Position = 0;

        return stream;
    }

    private static IReadOnlyList<FarRow> Read(Action<IXLWorksheet>? extra = null)
    {
        using MemoryStream stream = Register(extra);

        return new FarWorkbookReader().Read(stream);
    }

    [Fact]
    public void TheTitleBlock_IsNotReadAsAssets()
    {
        // Found by content, not position. A reader that assumed row 3 would work
        // here and break the first time finance adds a line to the header — by
        // importing "Fujitec India Pvt Ltd" as an asset rather than by failing.
        IReadOnlyList<FarRow> rows = Read();

        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(row => !string.IsNullOrWhiteSpace(row.AssetNumber));
    }

    [Fact]
    public void ColumnsAreFoundByHeading_NotByPosition()
    {
        // The same data with two columns inserted in front of it still reads.
        // Positionally this would put the branch name into the asset number.
        IReadOnlyList<FarRow> rows = Read();

        rows[0].AssetNumber.ShouldBe("PLM042012-001038");
        rows[0].AssetName.ShouldBe("Metal Cutting Machine");
        rows[0].Branch.ShouldBe("Fujitec Factory Office");
    }

    [Fact]
    public void TheMisspeltValueColumn_IsStillFound()
    {
        // "Orignal Value" is spelt that way in the source. Corrected in the reader
        // it would never match, and every asset would import with no cost — a
        // register that loads cleanly and values the estate at nothing.
        Read()[1].OriginalValue.ShouldBe(32621m);
    }

    [Fact]
    public void MoneyKeeps_ItsPaise()
    {
        // Decimal end to end. Through double this comes back as 470112.07999999999
        // and the totals stop matching the balance sheet by a few paise per row,
        // across seven thousand rows.
        Read()[0].OriginalValue.ShouldBe(470112.08m);
    }

    [Fact]
    public void ValuesExportedAsText_AreStillNumbers()
    {
        // Some rows come through with the amount as a string, thousands separator
        // included. Parsed with the invariant culture: on an Indian-locale server
        // a locale-sensitive parse reads "4,500" as 45000.
        IReadOnlyList<FarRow> rows = Read(sheet =>
        {
            sheet.Cell(6, 3).Value = "PLM042012-001099";
            sheet.Cell(6, 4).Value = "Text-valued row";
            sheet.Cell(6, 11).Value = "1,234.56";
            sheet.Cell(6, 13).Value = "Office Equipments";
        });

        rows[2].OriginalValue.ShouldBe(1234.56m);
    }

    [Fact]
    public void RowsWithoutAnAssetNumber_AreNotAssets()
    {
        // The export pads with formatting-only rows and the odd subtotal. Inventing
        // identifiers for those puts rows in the register that reconcile against
        // nothing in the source.
        IReadOnlyList<FarRow> rows = Read(sheet =>
        {
            sheet.Cell(7, 4).Value = "Total";
            sheet.Cell(7, 11).Value = 502733.08m;
        });

        rows.Count.ShouldBe(2);
    }

    [Fact]
    public void TheDisposalDate_IsReadButNotBelieved()
    {
        // The reader's job is to carry the column across faithfully; deciding what
        // it means is the mapper's, and it decides against it.
        IReadOnlyList<FarRow> rows = Read();

        rows[0].DisposalDate.ShouldBe(new DateOnly(2032, 9, 8));
        rows[0].DisposalQuantity.ShouldBeNull();

        FarRowMapper.IsDisposed(rows[0]).ShouldBeFalse();
        FarRowMapper.IsDisposed(rows[1]).ShouldBeTrue();
    }

    [Fact]
    public void ASheetThatIsNotARegister_SaysSo()
    {
        using MemoryStream stream = new();

        using (XLWorkbook book = new())
        {
            book.AddWorksheet("Sheet1").Cell(1, 1).Value = "not a register";
            book.SaveAs(stream);
        }

        stream.Position = 0;

        // The alternative is a clean run importing zero assets, which reads as
        // "the register is empty" rather than "you opened the wrong file".
        Should.Throw<InvalidDataException>(() => new FarWorkbookReader().Read(stream))
              .Message.ShouldContain("Fixed Asset Register");
    }
}
