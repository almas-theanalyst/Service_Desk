using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using AssetDiscoveryAgent.Models;
using AssetDiscoveryAgent.Time;

namespace AssetDiscoveryAgent.Services;

/// <summary>
/// Posts collected data to the AssetManagement web API.
/// </summary>
/// <remarks>
/// Endpoints:
/// <list type="bullet">
///   <item><description><c>POST {BaseUrl}/api/agent/inventory</c> — full snapshot, matched on BIOS serial then hostname.</description></item>
///   <item><description><c>POST {BaseUrl}/api/agent/heartbeat</c> — lightweight metrics.</description></item>
/// </list>
/// Both authenticate with an <c>X-Api-Key</c> header. The server stores only the hash of
/// the key plus a prefix for identification, so a stolen database does not yield working
/// agent credentials.
/// <para>
/// Inventory posts are queued to disk when the server is unreachable and flushed on the
/// next success — a laptop that spends a week off the network must not lose the RAM swap
/// that happened on day one. Heartbeats are deliberately <em>not</em> queued: a CPU
/// reading from four hours ago is not information, and replaying it would overwrite a
/// fresher one.
/// </para>
/// </remarks>
public sealed class ApiClient
{
    /// <summary>Cap on queued inventory files. Older ones are superseded by any newer full scan anyway.</summary>
    private const int MaxQueuedInventories = 20;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    private readonly HttpClient _http;
    private readonly ILogger<ApiClient> _log;
    private readonly IClock _clock;
    private readonly string _offlineDir;

    /// <summary>Configures the client from <c>Agent:*</c> settings and prepares the offline queue directory.</summary>
    /// <param name="http">Typed client supplied by <c>AddHttpClient</c>.</param>
    /// <param name="config">Application configuration.</param>
    /// <param name="log">Logger.</param>
    /// <param name="clock">Clock used to name queued files.</param>
    public ApiClient(HttpClient http, IConfiguration config, ILogger<ApiClient> log, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(config);

        _http = http;
        _log = log;
        _clock = clock;

        string baseUrl = config["Agent:ApiBaseUrl"]
                         ?? throw new InvalidOperationException("Agent:ApiBaseUrl missing in appsettings.json");

        _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/", UriKind.Absolute);
        _http.Timeout = TimeSpan.FromSeconds(config.GetValue("Agent:HttpTimeoutSeconds", 60));

        string? apiKey = config["Agent:ApiKey"];

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            _http.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        }

        _offlineDir = Path.Combine(AppContext.BaseDirectory, "offline-queue");
        Directory.CreateDirectory(_offlineDir);
    }

    /// <summary>Posts a full inventory snapshot, queueing it to disk if the server is unreachable.</summary>
    /// <param name="inventory">Snapshot to send.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when the server accepted the post.</returns>
    public async Task<bool> SendInventoryAsync(AssetInventory inventory, CancellationToken ct)
    {
        // Flattened onto the shape the endpoint binds. Posting the nested
        // snapshot bound nothing but the hostname and still answered 200.
        if (await PostAsync("api/agent/inventory", inventory.ToRequest(), ct).ConfigureAwait(false))
        {
            await FlushOfflineQueueAsync(ct).ConfigureAwait(false);
            return true;
        }

        await QueueOfflineAsync("inventory", inventory, ct).ConfigureAwait(false);
        return false;
    }

    /// <summary>Posts a metrics heartbeat. Never queued — stale metrics have no value.</summary>
    /// <param name="snapshot">Metrics to send.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when the server accepted the post.</returns>
    public Task<bool> SendHeartbeatAsync(MonitoringSnapshot snapshot, CancellationToken ct) =>
        PostAsync("api/agent/heartbeat", snapshot.ToRequest(), ct);

    private async Task<bool> PostAsync<T>(string route, T payload, CancellationToken ct)
    {
        try
        {
            using HttpResponseMessage response = await _http
                .PostAsJsonAsync(route, payload, JsonOptions, ct)
                .ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                _log.LogInformation("POST {Route} -> {Status}", route, (int)response.StatusCode);
                return true;
            }

            string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            _log.LogWarning("POST {Route} failed: {Status} {Body}", route, (int)response.StatusCode, body);
            return false;
        }
        catch (HttpRequestException ex)
        {
            _log.LogWarning("POST {Route} unreachable: {Message}", route, ex.Message);
            return false;
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // Client-side timeout, not service shutdown: treat as unreachable so the
            // payload is queued rather than lost.
            _log.LogWarning("POST {Route} timed out: {Message}", route, ex.Message);
            return false;
        }
    }

    /// <summary>Saves a failed inventory payload to disk so nothing is lost while offline.</summary>
    private async Task QueueOfflineAsync<T>(string kind, T payload, CancellationToken ct)
    {
        try
        {
            string stamp = _clock.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            string file = Path.Combine(_offlineDir, $"{kind}-{stamp}.json");

            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(payload, JsonOptions), ct).ConfigureAwait(false);
            _log.LogInformation("Queued offline: {File}", file);

            foreach (string old in Directory.GetFiles(_offlineDir)
                                            .OrderByDescending(path => path, StringComparer.Ordinal)
                                            .Skip(MaxQueuedInventories))
            {
                File.Delete(old);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _log.LogWarning(ex, "Offline queue write failed");
        }
    }

    private async Task FlushOfflineQueueAsync(CancellationToken ct)
    {
        foreach (string file in Directory.GetFiles(_offlineDir, "inventory-*.json")
                                         .OrderBy(path => path, StringComparer.Ordinal))
        {
            AssetInventory? queued;

            try
            {
                string json = await File.ReadAllTextAsync(file, ct).ConfigureAwait(false);
                queued = JsonSerializer.Deserialize<AssetInventory>(json, JsonOptions);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _log.LogWarning(ex, "Offline flush failed for {File}", file);
                File.Delete(file); // corrupt or unreadable — discard rather than retry forever
                continue;
            }

            if (queued is null || await PostAsync("api/agent/inventory", queued.ToRequest(), ct).ConfigureAwait(false))
            {
                File.Delete(file);
            }
            else
            {
                break; // still offline, stop trying
            }
        }
    }
}
