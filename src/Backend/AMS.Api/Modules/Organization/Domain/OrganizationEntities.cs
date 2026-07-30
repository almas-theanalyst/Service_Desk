using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Organization.Domain;

/// <summary>A branch or the head office. The unit every branch-scoped read narrows on.</summary>
public sealed class Location : IAuditable
{
    public int Id { get; set; }

    public string LocationCode { get; set; } = string.Empty;

    public string LocationName { get; set; } = string.Empty;

    /// <summary>Drives handover logic — a movement to the head office is a handover, not a transfer.</summary>
    public bool IsHeadOffice { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

public sealed class Department : IAuditable
{
    public int Id { get; set; }

    public string DepartmentName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>A supplier. Referenced by purchases and contracts.</summary>
public sealed class Vendor : IAuditable
{
    public int Id { get; set; }

    public string VendorName { get; set; } = string.Empty;

    public string? ContactPerson { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>A person assets can be allocated to.</summary>
public sealed class Employee : IAuditable, IBranchScoped, IConcurrencyTracked
{
    public int Id { get; set; }

    public string EmployeeCode { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public int? DepartmentId { get; set; }

    public Department? Department { get; set; }

    public int? LocationId { get; set; }

    public Location? Location { get; set; }

    /// <summary>
    /// Self-referencing manager link. Replaces the separate branch-managers
    /// table: approval routing follows the reporting line, and holding it twice
    /// means the two copies eventually disagree.
    /// </summary>
    public int? ReportingManagerId { get; set; }

    public Employee? ReportingManager { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}

/// <summary>An internal application access can be granted to.</summary>
public sealed class Application : IAuditable
{
    public int Id { get; set; }

    public string ApplicationName { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}

/// <summary>
/// One employee's access to one application.
/// </summary>
/// <remarks>
/// Revoking sets <see cref="RevokedOnUtc"/> rather than deleting the row. The
/// offboarding question is "what did this person have", and a deleted row
/// cannot answer it.
/// </remarks>
public sealed class EmployeeApplication : IAuditable
{
    public int Id { get; set; }

    public int EmployeeId { get; set; }

    public Employee? Employee { get; set; }

    public int ApplicationId { get; set; }

    public Application? Application { get; set; }

    /// <summary>The login id inside that application, which is rarely the AMS username.</summary>
    public string? ApplicationLoginId { get; set; }

    public DateTime GrantedOnUtc { get; set; }

    public DateTime? RevokedOnUtc { get; set; }

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}
