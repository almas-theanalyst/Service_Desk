using AMS.DiscoveryAgent.Collection;
using AMS.DiscoveryAgent.Transport;
using Microsoft.Extensions.Options;

namespace AMS.DiscoveryAgent;

/// <summary>
/// Collects a full snapshot on a schedule and gets it to the server eventually.
/// </summary>
/// <remarks>
/// "Eventually" is the design. Every snapshot is written to the queue first and
/// sent from there, so the collect-and-send path is the same whether or not
/// there is a network — which means the offline path is the one exercised on
/// every run rather than the one nobody tries until a laptop goes off-site.
/// </remarks>
public sealed class InventoryWorker(
    IInventoryCollector collector,
    PendingSnapshots queue,
    AmsClient client,
    IOptions<AgentOptions> options,
    ILogger<InventoryWorker> logger) : BackgroundService
{
    private readonly AgentOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // A queue left from before the last restart goes first: it is older than
        // anything this run will collect, and the server applies snapshots in
        // the order they arrive.
        await DrainAsync(stoppingToken).ConfigureAwait(false);

        using PeriodicTimer timer = new(_options.InventoryInterval);

        do
        {
            await CollectAndSendAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await SafeWaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    /// <summary>Collects one snapshot, queues it, and drains what is waiting.</summary>
    public async Task CollectAndSendAsync(CancellationToken cancellationToken)
    {
        try
        {
            InventorySnapshot snapshot = await collector.CollectAsync(cancellationToken).ConfigureAwait(false);

            await queue.EnqueueAsync(PendingSnapshots.Serialise(snapshot), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // One unreadable WMI class must not stop the agent. A machine that
            // reports most of its specification is worth more than one that
            // reports none, and a crashed service reports nothing until
            // somebody notices it is not running.
            logger.LogError(exception, "Inventory collection failed; the previous snapshot stands.");

            return;
        }

        await DrainAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends what is queued, oldest first, stopping at the first failure.</summary>
    public async Task DrainAsync(CancellationToken cancellationToken)
    {
        foreach (string path in queue.Pending())
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            string? payload = await queue.ReadAsync(path, cancellationToken).ConfigureAwait(false);

            if (payload is null)
            {
                // Unreadable — a partial write from a machine that lost power
                // mid-save. Nothing will ever make it readable.
                queue.Discard(path);

                continue;
            }

            PostOutcome outcome = await client.PostInventoryAsync(payload, cancellationToken).ConfigureAwait(false);

            switch (outcome)
            {
                case PostOutcome.Accepted:
                    queue.Remove(path);
                    break;

                case PostOutcome.Rejected:
                    // The server will refuse it again. Keeping it would mean
                    // posting the same bad snapshot every day forever.
                    queue.Discard(path);
                    break;

                case PostOutcome.Unreachable:
                default:
                    // Still offline. The rest of the queue is in the same
                    // position, and trying each one only drains the battery.
                    return;
            }
        }
    }

    private static async Task<bool> SafeWaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
