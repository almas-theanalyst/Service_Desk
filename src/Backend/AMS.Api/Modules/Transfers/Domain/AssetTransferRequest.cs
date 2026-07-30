using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Transfers.Domain;

/// <summary>What is changing about the asset's ownership.</summary>
public enum TransferType
{
    Employee = 0,
    Department = 1,
    Branch = 2,
    CostCenter = 3,
}

/// <summary>Where a transfer request has got to.</summary>
public enum TransferStatus
{
    Requested = 0,
    Approved = 1,
    Rejected = 2,
    Completed = 3,
    Cancelled = 4,
}

/// <summary>Whether a completed transfer has reached SAP yet.</summary>
public enum SapSyncStatus
{
    NotApplicable = 0,
    Pending = 1,
    Sent = 2,
    Failed = 3,
}

/// <summary>
/// A request to move an asset between employees, departments, branches or cost
/// centres.
/// </summary>
/// <remarks>
/// One table for all four types rather than four tables: the approval workflow,
/// the audit trail and the SAP push are identical, and only the pair of columns
/// that carries the from/to differs. Which pair is meaningful is decided by
/// <see cref="TransferType"/>, and the others stay null.
/// </remarks>
public sealed class AssetTransferRequest : IAuditable, IConcurrencyTracked, IBranchScoped
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public TransferType TransferType { get; set; }

    public TransferStatus Status { get; set; }

    public int? FromEmployeeId { get; set; }

    public int? ToEmployeeId { get; set; }

    public int? FromDepartmentId { get; set; }

    public int? ToDepartmentId { get; set; }

    public int? FromLocationId { get; set; }

    public int? ToLocationId { get; set; }

    public string? FromCostCenter { get; set; }

    public string? ToCostCenter { get; set; }

    /// <summary>Scoped reads use the origin branch — the branch giving the asset up is the one that has to see it.</summary>
    public int? LocationId => FromLocationId;

    public int RequestedByUserId { get; set; }

    public DateTime RequestedOnUtc { get; set; }

    public int? ApprovedByUserId { get; set; }

    public DateTime? ApprovedOnUtc { get; set; }

    public DateTime? CompletedOnUtc { get; set; }

    public string? Remarks { get; set; }

    /// <summary>A branch transfer spawns a shipment; this links the two.</summary>
    public int? MovementId { get; set; }

    public SapSyncStatus SapSyncStatus { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}
