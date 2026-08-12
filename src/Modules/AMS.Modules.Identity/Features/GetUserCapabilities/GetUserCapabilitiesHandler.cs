using AMS.Modules.Identity.Persistence;
using AMS.SharedKernel.Messaging;
using AMS.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace AMS.Modules.Identity.Features.GetUserCapabilities;

/// <summary>
/// The reference query handler, and the rule that every other module's
/// authorisation depends on.
/// </summary>
/// <remarks>
/// <c>AsNoTracking</c>, projection straight to the Response, no
/// <c>SaveChanges</c> (docs/02 §4).
/// </remarks>
public sealed class GetUserCapabilitiesHandler(IdentityDbContext db)
    : IRequestHandler<GetUserCapabilitiesQuery, GetUserCapabilitiesResponse>
{
    public async Task<Result<GetUserCapabilitiesResponse>> HandleAsync(
        GetUserCapabilitiesQuery request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == request.UserId && !u.IsLocked && u.IsActive)
            .Select(u => new { u.Id, u.Username, u.HasAllBranches })
            .SingleOrDefaultAsync(ct);

        if (user is null)
        {
            return Error.NotFound("User", request.UserId);
        }

        // Granted by any ACTIVE role the user holds. An inactive role grants
        // nothing, which is how a role is retired without unpicking it.
        var fromRoles = await db.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == request.UserId)
            .Join(db.Roles.Where(r => r.IsActive), ur => ur.RoleId, r => r.Id, (ur, r) => r.Id)
            .Join(db.RoleCapabilities, roleId => roleId, rc => rc.RoleId, (_, rc) => rc.CapabilityName)
            .Distinct()
            .ToListAsync(ct);

        var overrides = await db.UserCapabilityOverrides
            .AsNoTracking()
            .Where(o => o.UserId == request.UserId)
            .Select(o => new { o.CapabilityName, o.IsGranted })
            .ToListAsync(ct);

        var denied = overrides.Where(o => !o.IsGranted).Select(o => o.CapabilityName).ToHashSet(StringComparer.Ordinal);
        var granted = overrides.Where(o => o.IsGranted).Select(o => o.CapabilityName);

        // A deny beats every role grant, in both directions, so that one
        // permission can be withdrawn from one person without touching their
        // roles. Applied LAST for exactly that reason.
        var effective = fromRoles
            .Concat(granted)
            .Where(name => !denied.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        var branchIds = user.HasAllBranches
            ? []
            : await db.UserBranches
                .AsNoTracking()
                .Where(b => b.UserId == request.UserId)
                .Select(b => b.LocationId)
                .OrderBy(id => id)
                .ToListAsync(ct);

        return new GetUserCapabilitiesResponse(
            user.Id,
            user.Username,
            user.HasAllBranches,
            branchIds,
            effective);
    }
}
