using System.Globalization;
using System.Security.Claims;

namespace AMS.Api.Common.Auth;

/// <summary>
/// Who the caller is, in the terms the rest of the code cares about: which
/// capabilities they hold and which branches they may act in.
/// </summary>
/// <remarks>
/// Injected rather than read from <c>HttpContext.User</c> at each call site, so
/// a handler cannot accidentally check the wrong claim name and pass.
/// </remarks>
public interface IUserContext
{
    bool IsAuthenticated { get; }

    int? UserId { get; }

    int? EmployeeId { get; }

    string DisplayName { get; }

    /// <summary>Every role the user holds. A user commonly holds more than one.</summary>
    IReadOnlyCollection<string> Roles { get; }

    /// <summary>Effective capabilities: union of role grants, plus user grants, minus user denies.</summary>
    IReadOnlyCollection<string> Capabilities { get; }

    /// <summary>Branches the user may act in. Empty when <see cref="HasAllBranches"/> is true.</summary>
    IReadOnlyCollection<int> BranchIds { get; }

    /// <summary>True when the user is scoped to every branch, including ones created later.</summary>
    bool HasAllBranches { get; }

    bool Has(string capability);

    /// <summary>Whether the user may act on a row belonging to <paramref name="locationId"/>.</summary>
    bool CanReachBranch(int? locationId);
}

/// <summary>Reads the caller's identity from the current request's principal.</summary>
internal sealed class HttpUserContext(IHttpContextAccessor accessor) : IUserContext
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public int? UserId => ReadInt(AmsClaimTypes.UserId);

    public int? EmployeeId => ReadInt(AmsClaimTypes.EmployeeId);

    public string DisplayName => Principal?.Identity?.Name ?? "anonymous";

    public IReadOnlyCollection<string> Roles =>
        [.. Principal?.FindAll(ClaimTypes.Role).Select(claim => claim.Value) ?? []];

    public IReadOnlyCollection<string> Capabilities =>
        [.. Principal?.FindAll(AmsClaimTypes.Capability).Select(claim => claim.Value) ?? []];

    public IReadOnlyCollection<int> BranchIds =>
        [.. Principal?.FindAll(AmsClaimTypes.BranchId)
              .Select(claim => int.TryParse(claim.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ? id : (int?)null)
              .OfType<int>() ?? []];

    public bool HasAllBranches =>
        Principal?.HasClaim(AmsClaimTypes.AllBranches, bool.TrueString) ?? false;

    public bool Has(string capability) =>
        Principal?.HasClaim(AmsClaimTypes.Capability, capability) ?? false;

    public bool CanReachBranch(int? locationId)
    {
        if (HasAllBranches)
        {
            return true;
        }

        // A row with no branch (an unlocated spare, a global lookup) is visible
        // to anyone who got past the capability check — scoping it to nothing
        // would hide it from everybody, which is not what "no branch" means.
        return locationId is null || BranchIds.Contains(locationId.Value);
    }

    private int? ReadInt(string claimType) =>
        int.TryParse(
            Principal?.FindFirstValue(claimType),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out int value)
            ? value
            : null;
}
