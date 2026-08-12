namespace AMS.Modules.Organization.PublicApi.Organization;

/// <summary>Where a branch is, in the only sense other modules need.</summary>
/// <remarks>
/// Separate from <see cref="IEmployeeDirectory"/> because the consumer is
/// different: the operational calendar needs a branch's time zone and nothing
/// about its people. A branch opens at 09:00 where it stands, and the only way
/// to turn that into an instant is to know which 09:00 is meant.
/// </remarks>
public interface ILocationDirectory
{
    /// <summary>
    /// The branch's time zone id, or null if the branch is unknown.
    /// </summary>
    /// <remarks>
    /// A Windows time zone id — <c>India Standard Time</c> — because that is
    /// what <c>Organization.Location.TimeZoneId</c> stores and defaults to.
    /// </remarks>
    Task<string?> TimeZoneOfAsync(int locationId, CancellationToken ct);

    /// <summary>Whether a branch exists and is in use.</summary>
    Task<bool> IsActiveAsync(int locationId, CancellationToken ct);
}
