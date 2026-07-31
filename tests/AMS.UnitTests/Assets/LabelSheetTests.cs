using AMS.Api.Modules.Assets.Features.QrTagging;
using Shouldly;

namespace AMS.UnitTests.Assets;

/// <summary>
/// The label sheet's geometry.
/// </summary>
/// <remarks>
/// The one part of this application whose output is measured against a physical
/// object. Every other mistake shows up on a screen where somebody can see it is
/// wrong; this one shows up as a sheet of adhesive labels printed two
/// millimetres off the die-cut lines, discovered by the person holding the
/// wasted stock.
/// <para>
/// The measurements are asserted against the published dimensions of the Avery
/// stock rather than against what the code currently produces, so a change to
/// the layout that happens to still run does not quietly redefine what "L7160"
/// means.
/// </para>
/// </remarks>
public sealed class LabelSheetTests
{
    [Fact]
    public void L7160_MatchesTheStockItIsNamedAfter()
    {
        LabelSheetSpec sheet = LabelSheetSpec.AveryL7160;

        // 3 across, 7 down, 63.5 × 38.1 mm. Anybody can check these against the
        // box, which is the point of keeping them in millimetres.
        sheet.Columns.ShouldBe(3);
        sheet.Rows.ShouldBe(7);
        sheet.PerSheet.ShouldBe(21);
        sheet.LabelWidthMm.ShouldBe(63.5);
        sheet.LabelHeightMm.ShouldBe(38.1);
    }

    [Fact]
    public void L7163_MatchesTheStockItIsNamedAfter()
    {
        LabelSheetSpec sheet = LabelSheetSpec.AveryL7163;

        sheet.Columns.ShouldBe(2);
        sheet.PerSheet.ShouldBe(14);
        sheet.LabelWidthMm.ShouldBe(99.1);
    }

    [Theory]
    [InlineData("L7160")]
    [InlineData("l7160")]
    [InlineData("L7163")]
    public void AKnownSheet_IsFoundWhateverTheCasing(string name) =>
        LabelSheetSpec.Known.ContainsKey(name).ShouldBeTrue();

    [Fact]
    public void EverySheetFitsOnA4()
    {
        const double a4WidthMm = 210;
        const double a4HeightMm = 297;

        foreach (LabelSheetSpec sheet in LabelSheetSpec.Known.Values)
        {
            double usedWidth = sheet.MarginLeftMm + ((sheet.Columns - 1) * sheet.HorizontalPitchMm)
                             + sheet.LabelWidthMm;

            double usedHeight = sheet.MarginTopMm + ((sheet.Rows - 1) * sheet.VerticalPitchMm)
                              + sheet.LabelHeightMm;

            // A sheet whose last column runs off the page prints a truncated
            // label on stock that has a real one there.
            usedWidth.ShouldBeLessThanOrEqualTo(a4WidthMm, sheet.Name);
            usedHeight.ShouldBeLessThanOrEqualTo(a4HeightMm, sheet.Name);
        }
    }

    [Fact]
    public void APitchIsNeverSmallerThanTheLabelItSpaces()
    {
        foreach (LabelSheetSpec sheet in LabelSheetSpec.Known.Values)
        {
            // Otherwise labels overlap, and the content of one prints across
            // the gap onto its neighbour.
            sheet.HorizontalPitchMm.ShouldBeGreaterThanOrEqualTo(sheet.LabelWidthMm, sheet.Name);
            sheet.VerticalPitchMm.ShouldBeGreaterThanOrEqualTo(sheet.LabelHeightMm, sheet.Name);
        }
    }

    [Fact]
    public void OneLabel_ProducesOneReadablePage()
    {
        byte[] pdf = LabelSheet.Render([Label("AMS-000123")], LabelSheetSpec.AveryL7160);

        // The magic bytes. A reader that will not open the download is a harder
        // failure to diagnose than a wrong layout.
        pdf.Length.ShouldBeGreaterThan(0);
        System.Text.Encoding.ASCII.GetString(pdf, 0, 5).ShouldBe("%PDF-");
    }

    [Fact]
    public void AFullSheet_IsStillOnePage()
    {
        byte[] pdf = Render(21, LabelSheetSpec.AveryL7160);

        PageCount(pdf).ShouldBe(1);
    }

    [Fact]
    public void OneLabelMoreThanASheet_StartsASecond()
    {
        // The off-by-one that matters: 22 labels on 21-up stock is two sheets,
        // and getting it wrong silently drops the twenty-second asset.
        PageCount(Render(22, LabelSheetSpec.AveryL7160)).ShouldBe(2);
    }

    [Fact]
    public void AWholeBatch_SpansAsManySheetsAsItNeeds() =>
        PageCount(Render(50, LabelSheetSpec.AveryL7160)).ShouldBe(3);

    [Fact]
    public void TheSheetSizeChangesHowManyPagesABatchTakes()
    {
        // 20 labels is one sheet at 21-up and two at 14-up. A batch printed on
        // the wrong stock wastes the sheet it was printed on.
        PageCount(Render(20, LabelSheetSpec.AveryL7160)).ShouldBe(1);
        PageCount(Render(20, LabelSheetSpec.AveryL7163)).ShouldBe(2);
    }

    [Fact]
    public void AnEmptyBatch_IsAValidEmptyPdf()
    {
        byte[] pdf = LabelSheet.Render([], LabelSheetSpec.AveryL7160);

        // Somebody filters to a branch with no tagged assets. A blank sheet is
        // an answer; a zero-byte file that will not open is a support call.
        PageCount(pdf).ShouldBe(1);
    }

    [Fact]
    public void ALongAssetName_IsCutRatherThanAllowedToOverrun()
    {
        // Cut rather than shrunk: a sheet with a different font size on every
        // sticker looks like a fault. The number above it is what identifies
        // the asset, and it is never truncated.
        byte[] pdf = LabelSheet.Render(
            [Label("AMS-000123", new string('W', 400))],
            LabelSheetSpec.AveryL7160);

        PageCount(pdf).ShouldBe(1);
    }

    [Fact]
    public void TheFileNameSaysWhichStockAndWhen()
    {
        string name = LabelSheet.FileName(LabelSheetSpec.AveryL7160, new DateOnly(2026, 7, 30));

        // Three of these in a downloads folder are otherwise indistinguishable.
        name.ShouldBe("ams-labels-L7160-2026-07-30.pdf");
    }

    private static byte[] Render(int count, LabelSheetSpec sheet) =>
        LabelSheet.Render(
            [.. Enumerable.Range(1, count).Select(n => Label($"AMS-{n:D6}"))],
            sheet);

    private static LabelContent Label(string number, string name = "ThinkPad T14") =>
        new(number, name, $"{number}-8f14e45f-ceea-467a-9575-27b0f1a1c3d2");

    /// <summary>Counts pages by reading the PDF's own page objects.</summary>
    private static int PageCount(byte[] pdf)
    {
        using MemoryStream stream = new(pdf);

        using PdfSharp.Pdf.PdfDocument document =
            PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);

        return document.PageCount;
    }
}
