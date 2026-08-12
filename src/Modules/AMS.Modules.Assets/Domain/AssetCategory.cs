namespace AMS.Modules.Assets.Domain;

/// <summary>
/// Mirrors <c>[Assets].[AssetCategory]</c> in AMS_Consolidated_Design_v2.sql.
/// </summary>
public sealed class AssetCategory
{
    public int Id { get; set; }

    public required string CategoryName { get; set; }

    public int? ParentCategoryId { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public string? ModifiedBy { get; set; }
}
