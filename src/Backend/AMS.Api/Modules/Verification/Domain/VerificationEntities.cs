using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Verification.Domain;

/// <summary>What the verifier found.</summary>
public enum WorkingCondition
{
    Good = 0,
    Repair = 1,
    Scrap = 2,
    Missing = 3,
}

/// <summary>A verification campaign — annual, quarterly, or ad hoc.</summary>
/// <remarks>
/// One active cycle at a time is the intent. It is not a database constraint,
/// because closing one cycle and opening the next is a two-step the finance team
/// does at their own pace, and a constraint would make the overlap impossible
/// rather than merely unusual.
/// </remarks>
public sealed class PhysicalVerificationCycle : IAuditable
{
    public int Id { get; set; }

    public string CycleName { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public bool IsActive { get; set; }

    public DateTime? ClosedOnUtc { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>
/// One asset checked in one cycle, with the evidence.
/// </summary>
/// <remarks>
/// The scanned QR value is stored raw as well as resolved. A mismatch against
/// <c>Asset.QrCodeValue</c> is itself a finding — it means a label has been
/// moved, swapped or reprinted onto the wrong machine, which is exactly the kind
/// of thing a physical verification exists to catch. Discarding the raw value
/// and keeping only the resolved asset would throw that signal away.
/// </remarks>
public sealed class PhysicalVerification : IAuditable, IBranchScoped
{
    public int Id { get; set; }

    public int PhysicalVerificationCycleId { get; set; }

    public PhysicalVerificationCycle? Cycle { get; set; }

    public int AssetId { get; set; }

    /// <summary>Exactly what the scanner read, before any lookup.</summary>
    public string? ScannedQrValue { get; set; }

    /// <summary>True when the scanned value did not match the asset's registered one.</summary>
    public bool HasQrMismatch { get; set; }

    public WorkingCondition WorkingCondition { get; set; }

    /// <summary>Confirms the physical serial matches what the registry says.</summary>
    public bool SerialVerified { get; set; }

    /// <summary>Six decimal places — roughly 0.1 m, which is the useful resolution for anti-fraud evidence.</summary>
    public decimal? GpsLatitude { get; set; }

    public decimal? GpsLongitude { get; set; }

    /// <summary>Path to the captured photo. The image lives in blob or disk storage.</summary>
    public string? PhotoPath { get; set; }

    public int? LocationId { get; set; }

    public int? HolderEmployeeId { get; set; }

    /// <summary>Set when the condition moved the asset to a different status.</summary>
    public int? StatusUpdatedToId { get; set; }

    public int VerifiedByUserId { get; set; }

    public DateTime VerifiedOnUtc { get; set; }

    public string? Remarks { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}
