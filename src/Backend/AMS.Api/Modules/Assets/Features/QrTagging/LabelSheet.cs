using System.Collections;
using System.Globalization;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using QRCoder;

namespace AMS.Api.Modules.Assets.Features.QrTagging;

/// <summary>
/// One label's worth of content.
/// </summary>
/// <remarks>
/// Carries the value to encode rather than a rendered image. The code is drawn
/// as vector rectangles straight onto the page, which prints sharp at whatever
/// resolution the printer runs at — a raster QR scaled to 38 mm picks up
/// exactly the soft edges that make a scanner work harder than it needs to.
/// </remarks>
public sealed record LabelContent(string AssetNumber, string AssetName, string QrCodeValue);

/// <summary>
/// The physical measurements of a sheet of labels.
/// </summary>
/// <remarks>
/// Every figure is in millimetres because that is how label stock is sold and
/// how somebody checks it against the box in their hand. A sheet specified in
/// points would have to be converted before anybody could tell whether it
/// matched what they bought.
/// </remarks>
public sealed record LabelSheetSpec(
    string Name,
    int Columns,
    int Rows,
    double LabelWidthMm,
    double LabelHeightMm,
    double MarginTopMm,
    double MarginLeftMm,
    double HorizontalPitchMm,
    double VerticalPitchMm)
{
    /// <summary>Labels on one sheet.</summary>
    public int PerSheet => Columns * Rows;

    /// <summary>Avery L7160 — 3 × 7 on A4, the common address-label sheet.</summary>
    public static LabelSheetSpec AveryL7160 { get; } = new(
        Name: "L7160",
        Columns: 3,
        Rows: 7,
        LabelWidthMm: 63.5,
        LabelHeightMm: 38.1,
        MarginTopMm: 15.1,
        MarginLeftMm: 7.2,
        HorizontalPitchMm: 66.0,
        VerticalPitchMm: 38.1);

    /// <summary>Avery L7163 — 2 × 7 on A4, for the larger asset tag.</summary>
    public static LabelSheetSpec AveryL7163 { get; } = new(
        Name: "L7163",
        Columns: 2,
        Rows: 7,
        LabelWidthMm: 99.1,
        LabelHeightMm: 38.1,
        MarginTopMm: 15.1,
        MarginLeftMm: 5.0,
        HorizontalPitchMm: 101.6,
        VerticalPitchMm: 38.1);

    /// <summary>The sheets this build knows how to lay out, by name.</summary>
    public static IReadOnlyDictionary<string, LabelSheetSpec> Known { get; } =
        new Dictionary<string, LabelSheetSpec>(StringComparer.OrdinalIgnoreCase)
        {
            [AveryL7160.Name] = AveryL7160,
            [AveryL7163.Name] = AveryL7163,
        };
}

/// <summary>
/// Lays labels onto sheets of adhesive stock.
/// </summary>
/// <remarks>
/// Rendered on the server for the same reason the QR images are: a sheet laid
/// out by the browser depends on the browser, its zoom, its margins and its
/// printer driver, and a label sheet that is two millimetres out is a sheet of
/// stickers that peel off crooked or straddle two labels. The measurements have
/// to survive the trip from the register to the printer unchanged.
/// </remarks>
public static class LabelSheet
{
    /// <summary>
    /// Points PDFsharp at the host's fonts, once.
    /// </summary>
    /// <remarks>
    /// PDFsharp 6 resolves no fonts by default and throws on the first
    /// <see cref="XFont"/> rather than substituting one — which is the right
    /// behaviour, because a silently substituted font would change the label
    /// layout without changing anything visible in the code.
    /// <para>
    /// This deployment is Windows-only (see docs/DEPLOYMENT.md), and Verdana
    /// ships with Windows, so every host renders the same sheet. Moving the API
    /// to Linux would mean embedding the font instead — the alternative,
    /// letting it substitute, would put the estate's labels at the mercy of
    /// whatever fonts a particular server happens to have.
    /// </para>
    /// </remarks>
    static LabelSheet() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    /// <summary>Millimetres to PDF points. A point is 1/72 inch.</summary>
    private const double PointsPerMm = 72.0 / 25.4;

    /// <summary>Breathing room inside each label, so nothing prints to the die-cut edge.</summary>
    private const double PaddingMm = 2.5;

    /// <summary>Renders the labels onto as many sheets as they need.</summary>
    public static byte[] Render(IReadOnlyList<LabelContent> labels, LabelSheetSpec sheet)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(sheet);

        using PdfDocument document = new();

        document.Info.Title = $"AMS asset labels ({sheet.Name})";

        // An empty batch still produces a valid, empty PDF rather than a
        // zero-byte file. A reader that refuses to open the download is a
        // harder thing to explain than a blank sheet.
        int sheets = Math.Max(1, (int)Math.Ceiling(labels.Count / (double)sheet.PerSheet));

        for (int page = 0; page < sheets; page++)
        {
            PdfPage pdfPage = document.AddPage();

            pdfPage.Size = PdfSharp.PageSize.A4;

            using var graphics = XGraphics.FromPdfPage(pdfPage);

            DrawSheet(graphics, labels, sheet, page);
        }

        using MemoryStream buffer = new();

        document.Save(buffer);

        return buffer.ToArray();
    }

    private static void DrawSheet(
        XGraphics graphics,
        IReadOnlyList<LabelContent> labels,
        LabelSheetSpec sheet,
        int page)
    {
        XFont number = new("Verdana", 9, XFontStyleEx.Bold);
        XFont name = new("Verdana", 7);

        for (int slot = 0; slot < sheet.PerSheet; slot++)
        {
            int index = (page * sheet.PerSheet) + slot;

            if (index >= labels.Count)
            {
                // The rest of the sheet is left blank rather than wrapped. An
                // unused label is stock somebody keeps; a wrapped one is a
                // label printed over a gap.
                return;
            }

            LabelContent label = labels[index];

            double left = Points(sheet.MarginLeftMm + (slot % sheet.Columns * sheet.HorizontalPitchMm));
            double top = Points(sheet.MarginTopMm + (slot / sheet.Columns * sheet.VerticalPitchMm));

            DrawLabel(graphics, label, sheet, left, top, number, name);
        }
    }

    private static void DrawLabel(
        XGraphics graphics,
        LabelContent label,
        LabelSheetSpec sheet,
        double left,
        double top,
        XFont numberFont,
        XFont nameFont)
    {
        double padding = Points(PaddingMm);
        double height = Points(sheet.LabelHeightMm) - (padding * 2);
        double width = Points(sheet.LabelWidthMm) - (padding * 2);

        // Square, and as tall as the label allows. A QR code squeezed into a
        // rectangle stops being scannable, which is the one thing this sheet
        // exists to produce.
        double codeSize = height;

        DrawQrCode(graphics, label.QrCodeValue, left + padding, top + padding, codeSize);

        double textLeft = left + padding + codeSize + Points(2);
        double textWidth = width - codeSize - Points(2);

        // The number is printed as well as encoded: a damaged or unreadable tag
        // still has to be identifiable by eye, which is the whole reason the
        // asset number exists alongside the GUID in the code.
        graphics.DrawString(
            label.AssetNumber,
            numberFont,
            XBrushes.Black,
            new XRect(textLeft, top + padding, textWidth, Points(5)),
            XStringFormats.TopLeft);

        graphics.DrawString(
            Truncate(label.AssetName, 28),
            nameFont,
            XBrushes.Black,
            new XRect(textLeft, top + padding + Points(5), textWidth, Points(5)),
            XStringFormats.TopLeft);
    }

    /// <summary>
    /// Draws the code as filled squares, one per module.
    /// </summary>
    /// <remarks>
    /// The quiet zone QRCoder builds into its matrix is kept: a code printed
    /// hard against its neighbour is one a scanner reads as noise, and on a
    /// sheet of labels the neighbour is another QR code.
    /// </remarks>
    private static void DrawQrCode(XGraphics graphics, string value, double left, double top, double size)
    {
        using QRCodeGenerator generator = new();

        // Q corrects around 25% of the symbol. Asset labels live on equipment
        // that gets handled, and a scuffed corner should still scan.
        using QRCodeData data = generator.CreateQrCode(value, QRCodeGenerator.ECCLevel.Q);

        int modules = data.ModuleMatrix.Count;
        double module = size / modules;

        for (int row = 0; row < modules; row++)
        {
            BitArray line = data.ModuleMatrix[row];

            for (int column = 0; column < modules; column++)
            {
                if (!line[column])
                {
                    continue;
                }

                // Drawn a hair over one module wide. Adjacent squares that meet
                // exactly can leave hairline gaps in a rasterising printer,
                // which is the sort of thing that scans on one device and not
                // on another.
                graphics.DrawRectangle(
                    XBrushes.Black,
                    left + (column * module),
                    top + (row * module),
                    module * 1.02,
                    module * 1.02);
            }
        }
    }

    /// <summary>
    /// Cuts a name that will not fit.
    /// </summary>
    /// <remarks>
    /// Cut rather than shrunk. A label sheet with a different font size on every
    /// sticker looks like a fault, and the name is a convenience — the number
    /// above it is what identifies the asset.
    /// </remarks>
    private static string Truncate(string value, int maximum) =>
        value.Length <= maximum ? value : string.Concat(value.AsSpan(0, maximum - 1), "…");

    private static double Points(double millimetres) =>
        Math.Round(millimetres * PointsPerMm, 4, MidpointRounding.AwayFromZero);

    /// <summary>A filename that says what is in it and when it was produced.</summary>
    public static string FileName(LabelSheetSpec sheet, DateOnly on) =>
        string.Create(CultureInfo.InvariantCulture, $"ams-labels-{sheet.Name}-{on:yyyy-MM-dd}.pdf");
}
