using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.SapSync.Contracts;
using AMS.Api.Modules.SapSync.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AMS.Api.Modules.SapSync.Data;

/// <summary>
/// Pulls changed assets from SAP and applies them.
/// </summary>
/// <remarks>
/// A delta, not a reload: it asks for what changed since the watermark, applies
/// each record through the Assets port, and moves the watermark only as far as
/// the newest record it actually applied. A run that dies half way through
/// resumes from where it got to rather than from the beginning or the end.
/// </remarks>
internal sealed class SapAssetPullService(
    SapClient client,
    ISapAssetWrites assets,
    AmsDbContext db,
    IClock clock,
    IOptions<SapOptions> options,
    ILogger<SapAssetPullService> logger) : ISapAssetPull
{
    /// <summary>The watermark row this feed owns.</summary>
    public const string SyncType = "AssetPull";

    private readonly SapOptions settings = options.Value;

    public async Task<SapPullResult> RunAsync(CancellationToken cancellationToken)
    {
        DateTime startedOn = clock.UtcNow;
        SapSyncWatermark watermark = await LoadWatermarkAsync(cancellationToken).ConfigureAwait(false);

        int processed = 0;
        int unmatched = 0;
        int skip = 0;
        DateTime highest = watermark.LastChangedOnUtc;

        try
        {
            while (true)
            {
                IReadOnlyList<SapAssetRecord> page = await client
                    .GetAssetsChangedSinceAsync(watermark.LastChangedOnUtc, skip, cancellationToken)
                    .ConfigureAwait(false);

                if (page.Count == 0)
                {
                    break;
                }

                foreach (SapAssetRecord record in page)
                {
                    SapApplyOutcome outcome = await assets
                        .ApplyAsync(ToUpdate(record), cancellationToken)
                        .ConfigureAwait(false);

                    if (outcome == SapApplyOutcome.Unmatched)
                    {
                        unmatched++;

                        // Logged, not failed. One asset in SAP that is not in the
                        // register must not stop the other nine hundred from
                        // being updated.
                        logger.LogInformation(
                            "SAP asset {AssetNumber} matched nothing in the register.",
                            record.AssetNumber);
                    }
                    else
                    {
                        processed++;
                    }

                    if (record.LastChangedOn is { } changedOn && changedOn > highest)
                    {
                        highest = changedOn;
                    }
                }

                // Saved per page rather than at the end. A run that dies on page
                // forty has still done thirty-nine pages of real work, and
                // throwing it away means the retry does it all again.
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                if (page.Count < settings.PageSize)
                {
                    break;
                }

                skip += page.Count;
            }

            if (highest > watermark.LastChangedOnUtc)
            {
                watermark.LastChangedOnUtc = highest;
                watermark.UpdatedOnUtc = clock.UtcNow;
            }

            await WriteLogAsync(
                SyncOutcome.Success,
                $"Applied {processed} asset records; {unmatched} matched nothing.",
                processed,
                unmatched,
                startedOn,
                cancellationToken).ConfigureAwait(false);

            return new SapPullResult(processed, unmatched, watermark.LastChangedOnUtc);
        }
        catch (SapException exception)
        {
            logger.LogError(exception, "The SAP asset pull failed.");

            // The watermark is not moved. The next run asks for the same window
            // again, which is safe because the apply is an upsert, and is the
            // only behaviour that cannot lose a record.
            await WriteLogAsync(
                SyncOutcome.Failed,
                exception.Message,
                processed,
                unmatched,
                startedOn,
                cancellationToken).ConfigureAwait(false);

            throw;
        }
    }

    private static SapAssetUpdate ToUpdate(SapAssetRecord record) => new(
        record.AssetNumber,
        record.AssetClass,
        record.Plant,
        record.SerialNumber,
        record.AcquisitionValue,
        record.CapitalizationDate);

    private async Task<SapSyncWatermark> LoadWatermarkAsync(CancellationToken cancellationToken)
    {
        SapSyncWatermark? existing = await db.Set<SapSyncWatermark>()
            .FirstOrDefaultAsync(row => row.SyncType == SyncType, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            return existing;
        }

        // A first run with no bound would ask SAP for the entire asset history
        // in one request, time out, leave no watermark, and guarantee the next
        // run does exactly the same.
        SapSyncWatermark created = new()
        {
            SyncType = SyncType,
            LastChangedOnUtc = clock.UtcNow.AddDays(-settings.InitialLookbackDays),
            UpdatedOnUtc = clock.UtcNow,
        };

        db.Add(created);

        return created;
    }

    private async Task WriteLogAsync(
        SyncOutcome outcome,
        string message,
        int processed,
        int failed,
        DateTime startedOn,
        CancellationToken cancellationToken)
    {
        db.Add(new SapSyncLog
        {
            Direction = SyncDirection.Inbound,
            SyncType = SyncType,
            Outcome = outcome,
            Message = message.Length > 2000 ? message[..2000] : message,
            RecordsProcessed = processed,
            RecordsFailed = failed,
            StartedOnUtc = startedOn,
            CompletedOnUtc = clock.UtcNow,
            AttemptCount = 1,
        });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
