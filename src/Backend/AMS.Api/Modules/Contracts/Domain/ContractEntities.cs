using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Contracts.Domain;

/// <summary>What kind of agreement this is.</summary>
public enum ContractType
{
    AMC = 0,
    License = 1,
    Lease = 2,
    Support = 3,
}

/// <summary>An AMC, licence, lease or support agreement.</summary>
public sealed class Contract : IAuditable, ISoftDeletable, IConcurrencyTracked
{
    public int Id { get; set; }

    public string ContractNumber { get; set; } = string.Empty;

    public string ContractName { get; set; } = string.Empty;

    public ContractType ContractType { get; set; }

    public int? VendorId { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public decimal? ContractValue { get; set; }

    /// <summary>Seats or units licensed. Compared against installs for compliance.</summary>
    public int? LicensedSeats { get; set; }

    /// <summary>Encrypted with a key outside the database. Never stored readable, never logged.</summary>
    public byte[]? LicenseKeyEncrypted { get; set; }

    public bool AutoRenew { get; set; }

    /// <summary>Incremented each time the contract is renewed rather than replaced.</summary>
    public int RenewalCount { get; set; }

    public string? Remarks { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}

/// <summary>An asset covered by a contract.</summary>
public sealed class ContractAsset
{
    public int Id { get; set; }

    public int ContractId { get; set; }

    public Contract? Contract { get; set; }

    public int AssetId { get; set; }

    public DateTime LinkedOnUtc { get; set; }
}

/// <summary>A stored agreement or invoice. Path only — the file lives outside the database.</summary>
public sealed class ContractDocument
{
    public int Id { get; set; }

    public int ContractId { get; set; }

    public Contract? Contract { get; set; }

    public string FilePath { get; set; } = string.Empty;

    public string? FileName { get; set; }

    public DateTime UploadedOnUtc { get; set; }
}

/// <summary>
/// A record that one expiry reminder was sent.
/// </summary>
/// <remarks>
/// Exists so the daily scan is idempotent. Without it, a job that runs twice —
/// after a restart, or on two instances — emails everybody twice, and the
/// second copy is the one that gets the reminder ignored.
/// </remarks>
public sealed class ContractReminderLog
{
    public long Id { get; set; }

    public int ContractId { get; set; }

    public Contract? Contract { get; set; }

    /// <summary>Which threshold this was: 60, 30, 15 or 7 days out.</summary>
    public int DaysBeforeExpiry { get; set; }

    public DateOnly SentOnDate { get; set; }

    public string? SentTo { get; set; }
}
