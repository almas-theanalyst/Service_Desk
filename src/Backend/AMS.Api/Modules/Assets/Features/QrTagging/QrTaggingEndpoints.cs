using System.Globalization;
using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QRCoder;

namespace AMS.Api.Modules.Assets.Features.QrTagging;

/// <summary>The value now on the asset's label.</summary>
public sealed record QrAssignment(int AssetId, string QrCodeValue);

/// <summary>One label to print: the code, and enough text to identify it by eye.</summary>
public sealed record QrLabel(
    int AssetId,
    string AssetNumber,
    string AssetName,
    string QrCodeValue,
    string PngBase64);

/// <summary>Assigning label values and rendering them for printing.</summary>
internal static class QrTaggingEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    /// <summary>Labels per batch. A print sheet, not the whole register.</summary>
    private const int MaxLabels = 200;

    public static RouteGroupBuilder MapQrTagging(this RouteGroupBuilder group)
    {
        group.MapPost("/{assetId:int}/qr", AssignAsync)
             .RequireCapability(Capabilities.QrLabelPrint)
             .WithName("AssignQrCode")
             .WithSummary("Assign or regenerate an asset's label value.");

        group.MapGet("/qr-labels", LabelsAsync)
             .RequireCapability(Capabilities.QrLabelPrint)
             .WithName("GetQrLabels")
             .WithSummary("Rendered labels for a batch of assets.");

        group.MapGet("/qr-labels/sheet", LabelSheetAsync)
             .RequireCapability(Capabilities.QrLabelPrint)
             .WithName("GetQrLabelSheet")
             .WithSummary("A print-ready PDF of labels, laid out for adhesive sheet stock.");

        return group;
    }

    /// <summary>
    /// Assigns a fresh label value.
    /// </summary>
    /// <remarks>
    /// A GUID rather than the asset number. The number is guessable and gets
    /// reused across systems; a scan should identify the physical tag, not
    /// something anyone can type. The old value lands in the field audit
    /// automatically through the SaveChanges interceptor, which is what makes a
    /// re-tagging traceable.
    /// </remarks>
    private static async Task<Results<Ok<QrAssignment>, ProblemHttpResult>> AssignAsync(
        int assetId,
        AmsDbContext db,
        IUserContext caller,
        IAssetStateWrites assetWrites,
        CancellationToken cancellationToken)
    {
        Asset? asset = await db.Set<Asset>()
            .FirstOrDefaultAsync(candidate => candidate.Id == assetId, cancellationToken)
            .ConfigureAwait(false);

        if (asset is null || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        string previous = asset.QrCodeValue ?? "none";
        string assigned = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);

        try
        {
            await db.ExecuteInTransactionAsync(async token =>
            {
                asset.QrCodeValue = assigned;

                await assetWrites.AppendEventAsync(
                    assetId,
                    new AssetEventEntry("Retagged", $"Label value changed from {previous}"),
                    token).ConfigureAwait(false);

                return true;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            // Astronomically unlikely for a GUID, but the index is what
            // guarantees a scan resolves to one asset, so the collision is
            // reported rather than swallowed.
            return TypedResults.Problem(
                "That label value is already in use. Try again.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Ok(new QrAssignment(assetId, assigned));
    }

    private static async Task<Ok<IReadOnlyCollection<QrLabel>>> LabelsAsync(
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken,
        [FromQuery] int? locationId = null,
        [FromQuery] int take = 50)
    {
        IQueryable<Asset> query = db.Set<Asset>()
            .AsNoTracking()
            .InCallerBranches(caller, asset => asset.CurrentLocationId)
            .Where(asset => asset.QrCodeValue != null);

        if (locationId is { } branch)
        {
            query = query.Where(asset => asset.CurrentLocationId == branch);
        }

        var assets = await query
            .OrderBy(asset => asset.AssetNumber)
            .Take(Math.Clamp(take, 1, MaxLabels))
            .Select(asset => new { asset.Id, asset.AssetNumber, asset.AssetName, asset.QrCodeValue })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Rendered server-side so every label in the estate looks identical
        // whatever printed it, and so the encoded value cannot be altered
        // between the register and the sticker.
        using QRCodeGenerator generator = new();

        QrLabel[] labels =
        [
            .. assets.Select(asset =>
            {
                using QRCodeData data = generator.CreateQrCode(asset.QrCodeValue!, QRCodeGenerator.ECCLevel.Q);
                using PngByteQRCode png = new(data);

                return new QrLabel(
                    asset.Id,
                    asset.AssetNumber,
                    asset.AssetName,
                    asset.QrCodeValue!,
                    Convert.ToBase64String(png.GetGraphic(10)));
            })
        ];

        return TypedResults.Ok<IReadOnlyCollection<QrLabel>>(labels);
    }

    /// <summary>
    /// The same labels, laid out on adhesive stock.
    /// </summary>
    /// <remarks>
    /// Rendered here rather than in the browser for the same reason the QR
    /// images are. A sheet laid out by the browser depends on its zoom, its
    /// margins and its printer driver; two millimetres out is a sheet of
    /// stickers that straddle the die-cut lines, and the person who discovers
    /// that is holding a wasted sheet of label stock.
    /// </remarks>
    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> LabelSheetAsync(
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken,
        [FromQuery] int? locationId = null,
        [FromQuery] int take = 50,
        [FromQuery] string sheet = "L7160")
    {
        if (!LabelSheetSpec.Known.TryGetValue(sheet, out LabelSheetSpec? spec))
        {
            return TypedResults.Problem(
                $"Unknown label sheet '{sheet}'. Known sheets: {string.Join(", ", LabelSheetSpec.Known.Keys)}.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        Ok<IReadOnlyCollection<QrLabel>> rendered =
            await LabelsAsync(db, caller, cancellationToken, locationId, take).ConfigureAwait(false);

        LabelContent[] content =
        [
            .. (rendered.Value ?? [])
                .Select(label => new LabelContent(
                    label.AssetNumber,
                    label.AssetName,
                    label.QrCodeValue))
        ];

        byte[] pdf = LabelSheet.Render(content, spec);

        // Named, so a downloads folder with three of these in it says which
        // stock each was laid out for.
        return TypedResults.File(
            pdf,
            "application/pdf",
            LabelSheet.FileName(spec, clock.Today));
    }
}
