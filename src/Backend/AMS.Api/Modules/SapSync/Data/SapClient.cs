using System.Globalization;
using System.Net;
using System.Text.Json;
using AMS.Api.Modules.SapSync.Domain;
using Microsoft.Extensions.Options;

namespace AMS.Api.Modules.SapSync.Data;

/// <summary>Raised when SAP answers with something the caller cannot use.</summary>
public sealed class SapException : Exception
{
    public SapException(string message)
        : base(message)
    {
    }

    public SapException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SapException()
    {
    }
}

/// <summary>
/// The SAP S/4HANA OData v2 client.
/// </summary>
/// <remarks>
/// Thin on purpose: it speaks HTTP and OData and knows nothing about assets or
/// transfers beyond their wire shape. Retry, timeout and the circuit breaker are
/// configured on the handler pipeline rather than written here, so every call
/// gets them and no call has to remember.
/// </remarks>
internal sealed class SapClient(HttpClient http, IOptions<SapOptions> options)
{
    /// <summary>
    /// The header SAP Gateway uses to hand out a CSRF token.
    /// </summary>
    /// <remarks>
    /// Any modifying request without one is rejected with 403 and the header set
    /// to <c>Required</c>. The token is fetched per drain rather than cached
    /// across runs: it is bound to the session cookie, and a stale token fails
    /// in exactly the same way as no token, which is a confusing hour to debug.
    /// </remarks>
    private const string CsrfHeader = "X-CSRF-Token";

    private readonly SapOptions settings = options.Value;

    /// <summary>Fetches one page of assets changed since the watermark.</summary>
    /// <remarks>
    /// The filter is built with <see cref="CultureInfo.InvariantCulture"/> and
    /// OData's own <c>datetime'...'</c> literal. A filter formatted under a
    /// local culture is either rejected outright or, worse, accepted with the
    /// day and month swapped.
    /// </remarks>
    public async Task<IReadOnlyList<SapAssetRecord>> GetAssetsChangedSinceAsync(
        DateTime changedSinceUtc,
        int skip,
        CancellationToken cancellationToken)
    {
        string filter = string.Format(
            CultureInfo.InvariantCulture,
            "LastChangedOn ge datetime'{0:yyyy-MM-ddTHH:mm:ss}'",
            changedSinceUtc);

        string url = string.Format(
            CultureInfo.InvariantCulture,
            "{0}?$filter={1}&$orderby=LastChangedOn asc&$top={2}&$skip={3}&$format=json",
            settings.AssetServicePath,
            Uri.EscapeDataString(filter),
            settings.PageSize,
            skip);

        using HttpResponseMessage response = await http
            .GetAsync(new Uri(url, UriKind.Relative), cancellationToken)
            .ConfigureAwait(false);

        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        ODataEnvelope<ODataCollection<SapAssetRecord>>? envelope;

        try
        {
            envelope = await response.Content
                .ReadFromJsonAsync<ODataEnvelope<ODataCollection<SapAssetRecord>>>(
                    ODataSerialization.Options,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            // A gateway that has fallen back to XML, or an HTML error page from
            // a reverse proxy, both land here. Saying so beats a raw parse error
            // three layers up.
            throw new SapException("SAP returned a body that is not OData v2 JSON.", exception);
        }

        // An empty result set is `{"d":{"results":[]}}`, and a service that
        // returns a single entity gives `d` with no `results` at all. Neither is
        // an error, and neither should throw.
        return envelope?.D?.Results ?? [];
    }

    /// <summary>Posts one completed transfer.</summary>
    public async Task PostTransferAsync(SapTransferPosting posting, CancellationToken cancellationToken)
    {
        string token = await FetchCsrfTokenAsync(cancellationToken).ConfigureAwait(false);

        using HttpRequestMessage request = new(
            HttpMethod.Post,
            new Uri($"{settings.TransferServicePath}?$format=json", UriKind.Relative))
        {
            Content = JsonContent.Create(posting, options: ODataSerialization.Options),
        };

        request.Headers.Add(CsrfHeader, token);

        using HttpResponseMessage response = await http
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);

        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> FetchCsrfTokenAsync(CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(
            HttpMethod.Get,
            new Uri($"{settings.TransferServicePath}?$top=1&$format=json", UriKind.Relative));

        request.Headers.Add(CsrfHeader, "Fetch");

        using HttpResponseMessage response = await http
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);

        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        if (response.Headers.TryGetValues(CsrfHeader, out IEnumerable<string>? values))
        {
            string? token = values.FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(token))
            {
                return token;
            }
        }

        throw new SapException(
            "SAP accepted the token request but returned no CSRF token. The service is "
            + "probably reachable through a proxy that strips the header.");
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        // The body carries SAP's own message, which is the only thing in the
        // whole exchange that says why. Truncated because an ABAP dump can be
        // hundreds of kilobytes of HTML and it goes into a log column.
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        string detail = body.Length > 1000 ? body[..1000] : body;

        throw new SapException(
            response.StatusCode == HttpStatusCode.Forbidden
                ? $"SAP rejected the call as forbidden — usually a stale CSRF token. {detail}"
                : $"SAP returned {(int)response.StatusCode}. {detail}");
    }
}
