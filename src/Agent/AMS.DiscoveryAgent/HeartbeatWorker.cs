using AMS.DiscoveryAgent.Collection;
using AMS.DiscoveryAgent.Transport;
using Microsoft.Extensions.Options;

namespace AMS.DiscoveryAgent;

/// <summary>
/// Reports live load every few minutes, and forgets anything it could not send.
/// </summary>
/// <remarks>
/// The deliberate asymmetry with inventory. A heartbeat says what this machine's
/// CPU, memory and free disk were at a moment. Queueing one and replaying it an
/// hour later would write an hour-old reading into <c>AssetHealth</c> as though
/// it were current — clearing a low-disk alert that is still true, or raising
/// one that has already been dealt with. A missed heartbeat costs a gap in a
/// trend; a replayed one costs a wrong decision.
/// </remarks>
public sealed class HeartbeatWorker(
    IHeartbeatCollector collector,
    AmsClient client,
    IOptions<AgentOptions> options,
    ILogger<HeartbeatWorker> logger) : BackgroundService
{
    private readonly AgentOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(_options.HeartbeatInterval);

        do
        {
            await SendOnceAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await SafeWaitAsync(timer, stoppingToken).ConfigureAwait(false));
    }

    /// <summary>Takes one reading and sends it. Never retried, never stored.</summary>
    public async Task SendOnceAsync(CancellationToken cancellationToken)
    {
        HeartbeatReading reading;

        try
        {
            reading = await collector.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Could not read machine health; skipping this heartbeat.");

            return;
        }

        PostOutcome outcome = await client.PostHeartbeatAsync(reading, cancellationToken).ConfigureAwait(false);

        if (outcome is PostOutcome.Unreachable)
        {
            // Not an error worth a warning. A laptop is off the network most
            // evenings, and the stale-agent report already treats seven days of
            // silence as something to look at.
            logger.LogDebug("Heartbeat not delivered; the next one will carry current figures.");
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
