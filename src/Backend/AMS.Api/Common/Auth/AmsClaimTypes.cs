namespace AMS.Api.Common.Auth;

/// <summary>Claims AMS puts in its own tokens, beyond the standard set.</summary>
public static class AmsClaimTypes
{
    /// <summary><c>Identity.User.Id</c>.</summary>
    public const string UserId = "ams:uid";

    /// <summary><c>Organization.Employee.Id</c>, absent for logins with no employee record.</summary>
    public const string EmployeeId = "ams:eid";

    /// <summary>
    /// One claim per branch the user may act in (<c>Identity.UserBranch</c>).
    /// Repeated — a user can be scoped to several branches at once, so this is a
    /// set, not a single value.
    /// </summary>
    public const string BranchId = "ams:branch";

    /// <summary>
    /// Present when the user's scope is every branch, current and future.
    /// Distinct from listing today's branches: a regional admin granted "all"
    /// should not lose sight of a branch opened next month.
    /// </summary>
    public const string AllBranches = "ams:all-branches";

    /// <summary>
    /// One claim per effective capability, resolved at sign-in from the user's
    /// roles and overrides.
    /// </summary>
    public const string Capability = "ams:cap";
}
