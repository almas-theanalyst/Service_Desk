using System.ComponentModel.DataAnnotations;

namespace AMS.Api.Modules.SapSync.Data;

/// <summary>Where SAP is and how to talk to it.</summary>
/// <remarks>
/// <see cref="Enabled"/> defaults to false so a fresh checkout, a test host and
/// a developer machine do not attempt to reach a system they have no credentials
/// for. Turning the integration on is a deliberate act in one place.
/// </remarks>
public sealed class SapOptions
{
    public const string SectionName = "Sap";

    /// <summary>Whether the pull and drain do anything at all.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gateway root, e.g. <c>https://sap.example.com/sap/opu/odata/sap/</c>.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Service path for the fixed-asset entity set.</summary>
    public string AssetServicePath { get; set; } = "ZAMS_ASSET_SRV/AssetSet";

    /// <summary>Service path the completed transfers are posted to.</summary>
    public string TransferServicePath { get; set; } = "ZAMS_ASSET_SRV/TransferSet";

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    /// <summary>Rows per page on the inbound pull.</summary>
    [Range(1, 5000)]
    public int PageSize { get; set; } = 500;

    /// <summary>Transfers drained per run.</summary>
    [Range(1, 1000)]
    public int DrainBatchSize { get; set; } = 100;

    /// <summary>
    /// How far back the first pull reaches when there is no watermark yet.
    /// </summary>
    /// <remarks>
    /// Not "everything": a first run against a live SAP with no bound would pull
    /// the entire asset history in one request and time out, leaving no
    /// watermark and guaranteeing the next run does the same.
    /// </remarks>
    [Range(1, 3650)]
    public int InitialLookbackDays { get; set; } = 90;

    /// <summary>Seconds before one SAP call is abandoned.</summary>
    [Range(1, 600)]
    public int TimeoutSeconds { get; set; } = 60;
}
