namespace AMS.Api.Modules.Organization.Contracts;

/// <summary>Branch names by id, for modules that hold a <c>LocationId</c> and need to show it.</summary>
/// <remarks>
/// The Organization module's published port. Every other module stores branch
/// and employee ids but may not join to those tables — the whole point of the
/// boundary is that Organization can restructure its own storage without
/// breaking eight other modules' queries.
/// </remarks>
public interface ILocationLookup
{
    /// <summary>Names for the given branch ids. Ids with no row are simply absent.</summary>
    Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> locationIds,
        CancellationToken cancellationToken);

    /// <summary>The head office's id, or null if none is flagged.</summary>
    Task<int?> GetHeadOfficeIdAsync(CancellationToken cancellationToken);
}

/// <summary>Vendor names by id, for the modules that reference suppliers — contracts and purchases.</summary>
public interface IVendorLookup
{
    Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> vendorIds,
        CancellationToken cancellationToken);
}

/// <summary>Department names by id, for modules that hold a <c>DepartmentId</c>.</summary>
/// <remarks>
/// Added for the transfer register, which stores a destination department and
/// could not render it: a department transfer showed "—" at both ends, so the
/// person approving it could not see where the asset was going.
/// </remarks>
public interface IDepartmentLookup
{
    /// <summary>Names for the given department ids. Ids with no row are simply absent.</summary>
    Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> departmentIds,
        CancellationToken cancellationToken);
}

/// <summary>Employee names by id, for modules that hold an <c>EmployeeId</c>.</summary>
public interface IEmployeeLookup
{
    Task<IReadOnlyDictionary<int, string>> GetNamesAsync(
        IReadOnlyCollection<int> employeeIds,
        CancellationToken cancellationToken);

    /// <summary>The employee's reporting manager, for approval routing.</summary>
    Task<int?> GetReportingManagerIdAsync(int employeeId, CancellationToken cancellationToken);

    /// <summary>
    /// Resolves employees by their business code.
    /// </summary>
    /// <remarks>
    /// For callers that know a person by <c>EMP-0141</c> rather than by surrogate
    /// key — seeders, the Excel import, and anything reconciling against a
    /// payroll extract. Returns only the codes that matched, so a caller can
    /// tell which of its inputs were unknown.
    /// </remarks>
    Task<IReadOnlyDictionary<string, int>> GetIdsByCodeAsync(
        IReadOnlyCollection<string> employeeCodes,
        CancellationToken cancellationToken);
}
