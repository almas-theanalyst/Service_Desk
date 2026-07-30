using System.Globalization;
using System.Security.Claims;
using AMS.Api.Common.Auth;

namespace AMS.Api.Common.Persistence.Auditing;

/// <summary>Who is making the current change, for the audit stamps.</summary>
public interface IAuditIdentity
{
    /// <summary>Display name written to <c>CreatedBy</c>/<c>ModifiedBy</c>.</summary>
    string Name { get; }

    /// <summary><c>Users.Id</c>, when a user is signed in.</summary>
    int? UserId { get; }
}

/// <summary>Reads the acting identity from the current request's principal.</summary>
internal sealed class HttpAuditIdentity(IHttpContextAccessor accessor) : IAuditIdentity
{
    public string Name =>
        accessor.HttpContext?.User.Identity?.Name ?? "system";

    public int? UserId =>
        int.TryParse(
            accessor.HttpContext?.User.FindFirstValue(AmsClaimTypes.UserId),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out int userId)
            ? userId
            : null;
}

/// <summary>
/// Identity for background work. The worker has no request and no principal,
/// so its writes are stamped as the job rather than as whoever last signed in.
/// </summary>
public sealed class BackgroundAuditIdentity(string jobName) : IAuditIdentity
{
    public string Name { get; } = jobName;

    public int? UserId => null;
}
