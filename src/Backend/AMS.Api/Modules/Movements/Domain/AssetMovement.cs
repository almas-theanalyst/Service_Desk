using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Movements.Domain;

/// <summary>Why an asset is in transit.</summary>
public enum MovementType
{
    /// <summary>Branch to branch.</summary>
    Transfer = 0,

    /// <summary>Branch returning an asset to the head office.</summary>
    HandoverToHO = 1,
}

/// <summary>Where a shipment has got to.</summary>
public enum MovementStatus
{
    InTransit = 0,
    Received = 1,
    Cancelled = 2,
}

/// <summary>
/// One physical shipment of one asset between branches.
/// </summary>
/// <remarks>
/// The asset's <c>CurrentLocationId</c> is not touched when a shipment starts —
/// only when it is received. An asset that has left but not arrived is at
/// neither branch, and pretending it is already at the destination makes it
/// findable in a place it is not.
/// </remarks>
public sealed class AssetMovement : IAuditable, IConcurrencyTracked, IBranchScoped
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public MovementType MovementType { get; set; }

    public int FromLocationId { get; set; }

    public int ToLocationId { get; set; }

    /// <summary>Destination branch — scoped reads use this, so the receiving side can see what is coming.</summary>
    public int? LocationId => ToLocationId;

    public MovementStatus Status { get; set; }

    public string? CourierName { get; set; }

    public string? TrackingNumber { get; set; }

    public string? ChallanNumber { get; set; }

    public string? InvoiceNumber { get; set; }

    /// <summary>Path to a scanned challan or gate pass. The file lives outside the database.</summary>
    public string? DocumentPath { get; set; }

    public DateTime ShippedOnUtc { get; set; }

    public DateTime? ReceivedOnUtc { get; set; }

    public int? ReceivedByUserId { get; set; }

    public string? Remarks { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}
