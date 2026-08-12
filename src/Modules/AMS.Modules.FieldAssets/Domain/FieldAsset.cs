namespace AMS.Modules.FieldAssets.Domain;

/// <summary>
/// Mirrors <c>[FieldAssets].[FieldAsset]</c> in AMS_Consolidated_Design_v2.sql.
/// </summary>
public sealed class FieldAsset
{
    public int Id { get; set; }

    public required string AssetNo { get; set; }

    public required string Description { get; set; }

    public string? CategoryName { get; set; }

    public string? Make { get; set; }

    public string? Model { get; set; }

    public string? SerialNumber { get; set; }

    public string? SiteName { get; set; }

    public string? CustomerName { get; set; }

    public int? LocationId { get; set; }

    public int? CustodianEmployeeId { get; set; }

    public required string Status { get; set; }

    public DateOnly? CommissionedDate { get; set; }

    public decimal? PurchaseCost { get; set; }

    public string? Remarks { get; set; }

    public int? ImportBatchId { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public string? ModifiedBy { get; set; }

    /// <summary>Concurrency token. Never nullable (03 §1 rule 7a).</summary>
    public byte[] RowVersion { get; set; } = [];
}
