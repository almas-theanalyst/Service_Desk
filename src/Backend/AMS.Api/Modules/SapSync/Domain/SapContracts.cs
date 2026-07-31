using System.Text.Json.Serialization;

namespace AMS.Api.Modules.SapSync.Domain;

/// <summary>
/// One fixed asset as SAP describes it.
/// </summary>
/// <remarks>
/// Only the fields SAP is the system of record for. Adding a hostname or a
/// holder here would mean the next person to change the pull could overwrite
/// something SAP never knew about.
/// </remarks>
public sealed record SapAssetRecord(
    [property: JsonPropertyName("AssetNumber")] string AssetNumber,
    [property: JsonPropertyName("AssetClass")] string? AssetClass,
    [property: JsonPropertyName("Plant")] string? Plant,
    [property: JsonPropertyName("CostCenter")] string? CostCenter,
    [property: JsonPropertyName("Description")] string? Description,
    [property: JsonPropertyName("SerialNumber")] string? SerialNumber,
    [property: JsonPropertyName("AcquisitionValue")] decimal? AcquisitionValue,
    [property: JsonPropertyName("Currency")] string? Currency,
    [property: JsonPropertyName("CapitalizationDate")] DateTime? CapitalizationDate,
    [property: JsonPropertyName("LastChangedOn")] DateTime? LastChangedOn);

/// <summary>A completed transfer, in the shape SAP's posting service takes.</summary>
public sealed record SapTransferPosting(
    [property: JsonPropertyName("AssetNumber")] string AssetNumber,
    [property: JsonPropertyName("TransferType")] string TransferType,
    [property: JsonPropertyName("FromCostCenter")] string? FromCostCenter,
    [property: JsonPropertyName("ToCostCenter")] string? ToCostCenter,
    [property: JsonPropertyName("FromPlant")] string? FromPlant,
    [property: JsonPropertyName("ToPlant")] string? ToPlant,
    [property: JsonPropertyName("PostingDate")] DateTime PostingDate,
    [property: JsonPropertyName("Reference")] string Reference);

/// <summary>What a pull did.</summary>
public sealed record SapPullResult(int Processed, int Failed, DateTime? NewWatermark);

/// <summary>What a drain did.</summary>
public sealed record SapDrainResult(int Sent, int Failed);
