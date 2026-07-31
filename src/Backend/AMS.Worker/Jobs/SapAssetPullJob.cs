using AMS.Api.Modules.SapSync.Contracts;
using AMS.Api.Modules.SapSync.Data;
using AMS.Api.Modules.SapSync.Domain;
using Microsoft.Extensions.Options;

namespace AMS.Worker.Jobs;

/// <summary>
/// Pulls changed assets from SAP.
/// </summary>
/// <remarks>
/// Nightly and off-hours. The financial fields it brings back change on a
/// finance department's cadence, not an hourly one, and a delta pull run every
/// few minutes would spend most of its requests confirming nothing happened.
/// </remarks>
internal sealed class SapAssetPullJob(
    ISapAssetPull pull,
    IOptions<SapOptions> options,
    ILogger<SapAssetPullJob> logger) : IRecurringJob
{
    public const string Id = "sap:asset-pull";

    /// <summary>02:00 daily, after the finance day has closed and before anybody is in.</summary>
    public const string Cron = "0 2 * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        try
        {
            SapPullResult result = await pull.RunAsync(cancellationToken).ConfigureAwait(false);

            logger.LogInformation(
                "SAP pull applied {Processed} records, {Failed} unmatched; watermark now {Watermark}.",
                result.Processed,
                result.Failed,
                result.NewWatermark);
        }
        catch (SapException exception)
        {
            // Swallowed rather than rethrown. Hangfire would retry a throwing
            // job within minutes, and a SAP outage lasts longer than that — the
            // schedule already brings it back tomorrow, and the failure is
            // recorded in SapSyncLog where somebody looks for it.
            logger.LogError(exception, "The SAP asset pull failed and will be retried on schedule.");
        }
    }
}
