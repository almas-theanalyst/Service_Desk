using System.Text.Json;
using Microsoft.Extensions.Options;

namespace AMS.DiscoveryAgent.Transport;

/// <summary>
/// Inventory snapshots that have not reached the server yet.
/// </summary>
/// <remarks>
/// The agent runs on laptops. A machine spends the week off the corporate
/// network, comes back on for ten minutes, and everything collected in between
/// has to survive that — including a reboot, which rules out keeping it in
/// memory.
/// <para>
/// Only inventory is queued. A heartbeat says what a machine's CPU and free disk
/// were at a moment; replaying yesterday's is worse than sending nothing,
/// because it would land in <c>AssetHealth</c> as if it were current and clear a
/// low-disk alert that is still true.
/// </para>
/// </remarks>
public sealed class PendingSnapshots(
    IOptions<AgentOptions> options,
    TimeProvider time,
    ILogger<PendingSnapshots> logger)
{
    private const string Extension = ".snapshot.json";

    private readonly AgentOptions _options = options.Value;

    /// <summary>Writes a snapshot to disk, trimming the oldest if the queue is full.</summary>
    public async Task EnqueueAsync(string payload, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_options.QueueDirectory);

        // Sortable and unique. The name carries the order because the queue is
        // drained oldest first and a file system's own ordering is not a
        // promise anybody should rely on.
        string name = string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{time.GetUtcNow().UtcDateTime:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}{Extension}");

        await File.WriteAllTextAsync(
            Path.Combine(_options.QueueDirectory, name),
            payload,
            cancellationToken).ConfigureAwait(false);

        Trim();
    }

    /// <summary>Everything waiting, oldest first.</summary>
    public IReadOnlyList<string> Pending()
    {
        if (!Directory.Exists(_options.QueueDirectory))
        {
            return [];
        }

        return [.. Directory.GetFiles(_options.QueueDirectory, $"*{Extension}").Order(StringComparer.Ordinal)];
    }

    /// <summary>Reads one queued snapshot, or null if it cannot be read.</summary>
    public async Task<string?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            logger.LogWarning(exception, "Queued snapshot {Path} could not be read.", path);

            return null;
        }
    }

    /// <summary>Removes a snapshot the server has accepted.</summary>
    public void Remove(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException exception)
        {
            // Left behind, it is sent again. The intake is an upsert keyed on
            // the machine, so a duplicate costs a round trip rather than a
            // duplicate row — which is why this logs instead of throwing.
            logger.LogWarning(exception, "Queued snapshot {Path} could not be removed.", path);
        }
    }

    /// <summary>Discards a snapshot the server has refused for good.</summary>
    public void Discard(string path)
    {
        logger.LogWarning("Discarding {Path}: the server rejected it and retrying will not help.", path);

        Remove(path);
    }

    /// <summary>Serialises a payload the way the API reads it.</summary>
    public static string Serialise<TPayload>(TPayload payload) =>
        JsonSerializer.Serialize(payload, AgentJson.Options);

    private void Trim()
    {
        IReadOnlyList<string> pending = Pending();

        if (pending.Count <= _options.MaxQueuedSnapshots)
        {
            return;
        }

        // Oldest first: a laptop off the network for a month has thirty
        // snapshots of a machine that has not changed, and the newest is the
        // only one worth having.
        foreach (string stale in pending.Take(pending.Count - _options.MaxQueuedSnapshots))
        {
            logger.LogInformation("Queue is full; dropping the oldest snapshot {Path}.", stale);

            Remove(stale);
        }
    }
}

/// <summary>The serializer settings both the queue and the client use.</summary>
public static class AgentJson
{
    /// <summary>
    /// Web defaults, so property names match what the API's model binder expects
    /// without either side declaring an attribute for every field.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);
}
