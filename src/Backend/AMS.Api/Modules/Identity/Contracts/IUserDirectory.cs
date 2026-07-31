namespace AMS.Api.Modules.Identity.Contracts;

/// <summary>
/// Resolves which login belongs to which employee.
/// </summary>
/// <remarks>
/// The Identity module's published port. Other modules know employee ids —
/// allocations, requests and verifications are all about people — but a
/// notification has to reach an <em>account</em>, and the mapping between the
/// two belongs to Identity.
/// <para>
/// Not every employee has a login, so a missing entry is normal rather than an
/// error. Callers drop the notification instead of failing the action it was
/// about.
/// </para>
/// </remarks>
public interface IUserDirectory
{
    /// <summary>User ids for the given employees. Employees with no account are absent.</summary>
    Task<IReadOnlyDictionary<int, int>> GetUserIdsByEmployeeAsync(
        IReadOnlyCollection<int> employeeIds,
        CancellationToken cancellationToken);

    /// <summary>Ids of every user holding a given capability through any of their roles.</summary>
    /// <remarks>
    /// For alerts addressed to a job rather than a person — "somebody who can
    /// manage devices should look at this". Resolved through role grants so it
    /// stays correct when an administrator moves a capability between roles.
    /// </remarks>
    Task<IReadOnlyCollection<int>> GetUserIdsWithCapabilityAsync(
        string capability,
        CancellationToken cancellationToken);
}
