namespace AMS.Modules.Assets.Domain;

/// <summary>
/// Mirrors <c>[Assets].[AssetType]</c> in AMS_Consolidated_Design_v2.sql.
/// </summary>
public sealed class AssetType
{
    public int Id { get; set; }

    public required string TypeName { get; set; }

    public int? ParentAssetTypeId { get; set; }

    public bool IsAllocatable { get; set; }

    public bool IsPhysical { get; set; }

    public bool IsBulkDefault { get; set; }

    public bool TracksHardware { get; set; }

    public bool TracksSoftware { get; set; }

    public bool TracksVehicle { get; set; }

    public bool TracksCalibration { get; set; }

    public bool IsActive { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? ModifiedOnUtc { get; set; }

    public string? ModifiedBy { get; set; }
}
