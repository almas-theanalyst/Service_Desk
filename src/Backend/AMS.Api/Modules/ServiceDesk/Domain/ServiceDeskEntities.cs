using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.ServiceDesk.Domain;

/// <summary>What kind of thing was raised. One pipeline, three shapes.</summary>
public enum RequestKind
{
    /// <summary>A general IT problem with no particular asset.</summary>
    SupportTicket = 0,

    /// <summary>A fault on an asset the requester holds.</summary>
    AssetIssue = 1,

    /// <summary>A request for something new — a joiner, a machine, an access grant.</summary>
    NewService = 2,
}

public enum RequestPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3,
}

/// <summary>
/// A status in the ticket workflow. A lookup row rather than an enum because
/// <see cref="IsClosedState"/> is what every open-queue filter tests, and an
/// administrator adding "Awaiting Vendor" should not need a release.
/// </summary>
public sealed class RequestStatus
{
    public int Id { get; set; }

    public string StatusName { get; set; } = string.Empty;

    /// <summary>The whole point of the table: what counts as off the queue.</summary>
    public bool IsClosedState { get; set; }

    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class RequestCategory
{
    public int Id { get; set; }

    public string CategoryName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

public sealed class RequestSubCategory
{
    public int Id { get; set; }

    public int RequestCategoryId { get; set; }

    public RequestCategory? RequestCategory { get; set; }

    public string SubCategoryName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// A ticket, an asset issue or a new-service request — all three in one table.
/// </summary>
/// <remarks>
/// Unified because the queue, the assignment, the SLA clock, the status machine
/// and the history are identical across all three. Splitting them would mean
/// three copies of the same workflow that drift apart, and a technician's
/// "what's open" question would need three queries.
/// </remarks>
public sealed class ServiceRequest : IAuditable, IConcurrencyTracked, IBranchScoped
{
    public int Id { get; set; }

    /// <summary>Human-facing number, e.g. TKT-2026-000123. Generated from a sequence, never by counting rows.</summary>
    public string RequestNumber { get; set; } = string.Empty;

    public RequestKind RequestKind { get; set; }

    public string Subject { get; set; } = string.Empty;

    public string? Description { get; set; }

    public RequestPriority Priority { get; set; }

    public int RequestStatusId { get; set; }

    public RequestStatus? RequestStatus { get; set; }

    public int? RequestCategoryId { get; set; }

    public int? RequestSubCategoryId { get; set; }

    /// <summary>Set for an asset issue. Null when the fault is on something not in the registry.</summary>
    public int? AssetId { get; set; }

    /// <summary>What the requester typed when the asset is not in the registry — better than losing it.</summary>
    public string? ManualAssetText { get; set; }

    public int RequestedByEmployeeId { get; set; }

    /// <summary>Set when someone raises a request for another person, e.g. HR for a joiner.</summary>
    public int? OnBehalfOfEmployeeId { get; set; }

    public int? LocationId { get; set; }

    public int? AssignedToUserId { get; set; }

    public DateTime? AssignedOnUtc { get; set; }

    public DateTime? ResolvedOnUtc { get; set; }

    public DateTime? ClosedOnUtc { get; set; }

    public string? Resolution { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}

/// <summary>
/// Every status change and reassignment, appended as it happens.
/// </summary>
/// <remarks>
/// Written in the same transaction as the change it records. "Who sat on this
/// for three days" is the question a service desk gets asked, and it cannot be
/// answered from the current row alone.
/// </remarks>
public sealed class RequestHistory
{
    public long Id { get; set; }

    public int ServiceRequestId { get; set; }

    public ServiceRequest? ServiceRequest { get; set; }

    public string EntryText { get; set; } = string.Empty;

    public int? FromStatusId { get; set; }

    public int? ToStatusId { get; set; }

    public int? AssignedToUserId { get; set; }

    public DateTime OccurredOnUtc { get; set; }

    public string PerformedBy { get; set; } = string.Empty;
}

/// <summary>A file attached by the requester or by whoever resolved it.</summary>
public sealed class RequestAttachment
{
    public int Id { get; set; }

    public int ServiceRequestId { get; set; }

    public ServiceRequest? ServiceRequest { get; set; }

    /// <summary>Requester or Resolution — the resolution evidence is worth telling apart.</summary>
    public string AttachmentType { get; set; } = "Requester";

    public string FilePath { get; set; } = string.Empty;

    public string? FileName { get; set; }

    public DateTime UploadedOnUtc { get; set; }
}

/// <summary>The extra fields a new-joiner or new-service request carries.</summary>
public sealed class NewServiceRequestDetail
{
    public int ServiceRequestId { get; set; }

    public ServiceRequest? ServiceRequest { get; set; }

    public bool NeedsEmail { get; set; }

    public bool NeedsErp { get; set; }

    public bool NeedsDms { get; set; }

    public bool NeedsVpn { get; set; }

    public DateOnly? RequiredByDate { get; set; }

    public string? Notes { get; set; }
}

/// <summary>A line item on a new-service request: this category, this many.</summary>
public sealed class NewServiceRequestItem
{
    public int Id { get; set; }

    public int ServiceRequestId { get; set; }

    public ServiceRequest? ServiceRequest { get; set; }

    public int AssetCategoryId { get; set; }

    public int Quantity { get; set; }

    public string? Specification { get; set; }
}
