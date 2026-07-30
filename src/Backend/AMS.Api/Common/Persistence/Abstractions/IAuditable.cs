namespace AMS.Api.Common.Persistence.Abstractions;

/// <summary>
/// Carries the created/modified stamps every core table in Schema v2 has.
/// Filled by <see cref="Auditing.AuditSaveChangesInterceptor"/>, never by hand —
/// a stamp a caller can forget is a stamp that will be missing.
/// </summary>
public interface IAuditable
{
    DateTime CreatedOnUtc { get; set; }
    string? CreatedBy { get; set; }
    DateTime? ModifiedOnUtc { get; set; }
    string? ModifiedBy { get; set; }
}

/// <summary>
/// Soft delete. Assets and Contracts are never removed — history, allocations
/// and audit rows point at them long after they leave service.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
}

/// <summary>
/// Optimistic concurrency via SQL Server <c>rowversion</c>. Two branch admins
/// editing the same asset is normal; the second one silently overwriting the
/// first is not.
/// </summary>
public interface IConcurrencyTracked
{
    byte[]? RowVersion { get; set; }
}

/// <summary>
/// Rows that belong to one branch. A BranchAdmin's reads are narrowed to their
/// own <c>LocationId</c>; the leading column of the covering index is this one.
/// </summary>
public interface IBranchScoped
{
    int? LocationId { get; }
}
