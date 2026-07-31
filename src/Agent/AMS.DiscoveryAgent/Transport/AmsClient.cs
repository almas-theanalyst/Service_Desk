using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;

namespace AMS.DiscoveryAgent.Transport;

/// <summary>What became of one attempt to post.</summary>
public enum PostOutcome
{
    /// <summary>The server took it.</summary>
    Accepted,

    /// <summary>Could not reach the server. Worth trying again later.</summary>
    Unreachable,

    /// <summary>The server refused it and will refuse it again.</summary>
    Rejected,
}

/// <summary>
/// Posts to the two agent endpoints.
/// </summary>
/// <remarks>
/// The distinction this class exists to draw is between "could not reach" and
/// "was refused". Retrying the first is the whole point of the queue; retrying
/// the second is an agent that posts a malformed snapshot every five minutes
/// until somebody notices the log volume.
/// </remarks>
public sealed class AmsClient(
    HttpClient http,
    IOptions<AgentOptions> options,
    ILogger<AmsClient> logger)
{
    private const string InventoryPath = "/api/agent/inventory";
    private const string HeartbeatPath = "/api/agent/heartbeat";

    private readonly AgentOptions _options = options.Value;

    /// <summary>Sends an already-serialised inventory snapshot.</summary>
    public Task<PostOutcome> PostInventoryAsync(string payload, CancellationToken cancellationToken) =>
        PostAsync(InventoryPath, payload, cancellationToken);

    /// <summary>Sends a heartbeat. Never queued — a stale reading is worse than none.</summary>
    public Task<PostOutcome> PostHeartbeatAsync<TPayload>(
        TPayload payload,
        CancellationToken cancellationToken) =>
        PostAsync(HeartbeatPath, PendingSnapshots.Serialise(payload), cancellationToken);

    private async Task<PostOutcome> PostAsync(
        string path,
        string payload,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path)
        {
            Content = new StringContent(payload, Encoding.UTF8),
        };

        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        // Per rollout batch, hashed on the server with only a prefix kept for
        // identification. The agent never holds a user's credentials.
        request.Headers.Add(AgentApiKeyHeader, _options.ApiKey);

        HttpResponseMessage response;

        try
        {
            response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            // Off the network, DNS gone, server down. The ordinary case for a
            // laptop, and not worth a warning every five minutes.
            logger.LogDebug(exception, "Could not reach the AMS server.");

            return PostOutcome.Unreachable;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("The AMS server did not respond within {Timeout}.", _options.RequestTimeout);

            return PostOutcome.Unreachable;
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                return PostOutcome.Accepted;
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                // A revoked or mistyped key. Loud, because every agent in the
                // batch is in the same position and nothing will arrive from
                // any of them until somebody reissues it.
                logger.LogError(
                    "The AMS server rejected this agent's API key ({Status}). Data will not be accepted until it is reissued.",
                    (int)response.StatusCode);

                return PostOutcome.Rejected;
            }

            if ((int)response.StatusCode >= 500)
            {
                // The server's problem, not the payload's. Worth retrying, so
                // it is treated the same as being unreachable.
                logger.LogDebug("The AMS server answered {Status}.", (int)response.StatusCode);

                return PostOutcome.Unreachable;
            }

            logger.LogWarning(
                "The AMS server refused this submission with {Status}.",
                (int)response.StatusCode);

            return PostOutcome.Rejected;
        }
    }

    /// <summary>The header the server authenticates agents with.</summary>
    public const string AgentApiKeyHeader = "X-Api-Key";
}
