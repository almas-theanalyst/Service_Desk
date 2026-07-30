using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Allocations.Domain;

/// <summary>Where an allocation request has got to.</summary>
public enum AllocationApprovalStatus
{
    Pending = 0,
    BranchApproved = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4,
}

/// <summary>
/// One asset issued to one employee.
/// </summary>
/// <remarks>
/// At most one open allocation per asset, enforced by a filtered unique index
/// rather than a check in application code — two admins allocating the same
/// spare laptop at the same moment both pass a read-then-write check, and only
/// the database can actually stop the second one.
/// </remarks>
public sealed class AssetAllocation : IAuditable, IConcurrencyTracked, IBranchScoped
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public int EmployeeId { get; set; }

    /// <summary>Branch the allocation belongs to, copied at issue so scoped reads do not need a join.</summary>
    public int? LocationId { get; set; }

    public DateTime AllocatedOnUtc { get; set; }

    /// <summary>Set for temporary issues. Overdue is any active allocation past this date.</summary>
    public DateOnly? ExpectedReturnDate { get; set; }

    /// <summary>Set when the employee asks to hand the asset back.</summary>
    public DateTime? ReturnRequestedOnUtc { get; set; }

    /// <summary>Set when an administrator confirms receipt. Until then the employee still holds it.</summary>
    public DateTime? ReturnedOnUtc { get; set; }

    public int? ReceivedByUserId { get; set; }

    public string? Remarks { get; set; }

    /// <summary>
    /// Derived from the timestamps rather than stored: Active, ReturnRequested,
    /// Returned. A stored status is a second source of truth that eventually
    /// contradicts the dates beside it.
    /// </summary>
    public string AllocationStatus =>
        ReturnedOnUtc is not null ? "Returned"
        : ReturnRequestedOnUtc is not null ? "ReturnRequested"
        : "Active";

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}

/// <summary>The approval an allocation waits behind before the asset actually moves.</summary>
public sealed class AssetAllocationApproval : IAuditable
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public int EmployeeId { get; set; }

    public int? LocationId { get; set; }

    public AllocationApprovalStatus Status { get; set; }

    public int RequestedByUserId { get; set; }

    public DateTime RequestedOnUtc { get; set; }

    public int? DecidedByUserId { get; set; }

    public DateTime? DecidedOnUtc { get; set; }

    /// <summary>Required on rejection — "rejected" with no reason generates a support call.</summary>
    public string? DecisionRemarks { get; set; }

    /// <summary>Set once approval produces a real allocation.</summary>
    public int? AllocationId { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>Photo evidence of an asset's condition when it came back.</summary>
public sealed class AssetReturnImage
{
    public int Id { get; set; }

    public int AllocationId { get; set; }

    public AssetAllocation? Allocation { get; set; }

    /// <summary>Path to the stored file. The image itself never goes in the database.</summary>
    public string ImagePath { get; set; } = string.Empty;

    public string? Caption { get; set; }

    public DateTime CapturedOnUtc { get; set; }
}

/// <summary>Where a consent form has got to.</summary>
public enum AcknowledgementStatus
{
    NotGenerated = 0,
    PendingSignature = 1,
    PendingManagerApproval = 2,
    Completed = 3,
}

/// <summary>The signed undertaking for one allocation.</summary>
public sealed class AssetAcknowledgement : IAuditable
{
    public int Id { get; set; }

    public int AllocationId { get; set; }

    public AssetAllocation? Allocation { get; set; }

    public AcknowledgementStatus Status { get; set; }

    /// <summary>Generated consent PDF. Path only — the file lives in blob or disk storage.</summary>
    public string? DocumentPath { get; set; }

    public string? SignatureImagePath { get; set; }

    public DateTime? SignedOnUtc { get; set; }

    /// <summary>Taken from the employee's reporting manager when the form is generated.</summary>
    public int? ManagerUserId { get; set; }

    public DateTime? ManagerApprovedOnUtc { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>A customer or project site that installed assets live at.</summary>
public sealed class CustomerSite : IAuditable
{
    public int Id { get; set; }

    public string SiteName { get; set; } = string.Empty;

    public string? City { get; set; }

    public string? Address { get; set; }

    /// <summary>Decimal, six places — enough for a few centimetres, which is what a site pin needs.</summary>
    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>An installed asset's placement at a customer site.</summary>
/// <remarks>Removal sets <see cref="RemovedOnUtc"/>; one active site per asset.</remarks>
public sealed class AssetSiteMapping : IAuditable
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public int CustomerSiteId { get; set; }

    public CustomerSite? CustomerSite { get; set; }

    public DateTime MappedOnUtc { get; set; }

    public DateTime? RemovedOnUtc { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}
