using AMS.Modules.Identity.Persistence;
using Microsoft.EntityFrameworkCore;

namespace AMS.Modules.Identity.Authentication;

/// <summary>
/// What one user may see and do, once roles, per-user overrides and branch
/// scope have been resolved.
/// </summary>
/// <param name="HasAllBranches">Head office. When true the branch list is empty and unused.</param>
/// <param name="BranchIds">The branches this login may see.</param>
/// <param name="Capabilities">The effective set, deny already applied.</param>
public sealed record EffectiveAccessSet(
    bool HasAllBranches,
    IReadOnlyList<int> BranchIds,
    IReadOnlyList<string> Capabilities);

/// <summary>
/// Resolves a user's effective capabilities and branch scope.
/// </summary>
/// <remarks>
/// <para>
/// Extracted so the sign-in slices and <c>GetUserCapabilities</c> cannot
/// disagree. They must not: the query is what an administrator reads off the
/// screen to check somebody's access, and the sign-in path is what actually
/// grants it. Two copies of "a deny beats a role grant" is two chances for the
/// screen to be a lie.
/// </para>
/// <para>
/// Not a public API of the module. Other modules read capabilities from the
/// token, never by asking Identity.
/// </para>
/// </remarks>
public sealed class EffectiveAccess(IdentityDbContext db)
{
    /// <summary>Resolves for one user. The user is assumed to exist.</summary>
    public async Task<EffectiveAccessSet> ResolveAsync(
        int userId,
        bool hasAllBranches,
        CancellationToken ct)
    {
        // Granted by any ACTIVE role the user holds. An inactive role grants
        // nothing, which is how a role is retired without unpicking it.
        var fromRoles = await db.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Join(db.Roles.Where(r => r.IsActive), ur => ur.RoleId, r => r.Id, (ur, r) => r.Id)
            .Join(db.RoleCapabilities, roleId => roleId, rc => rc.RoleId, (_, rc) => rc.CapabilityName)
            .Distinct()
            .ToListAsync(ct);

        var overrides = await db.UserCapabilityOverrides
            .AsNoTracking()
            .Where(o => o.UserId == userId)
            .Select(o => new { o.CapabilityName, o.IsGranted })
            .ToListAsync(ct);

        var denied = overrides
            .Where(o => !o.IsGranted)
            .Select(o => o.CapabilityName)
            .ToHashSet(StringComparer.Ordinal);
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

        var branchIds = hasAllBranches
            ? []
            : await db.UserBranches
                .AsNoTracking()
                .Where(b => b.UserId == userId)
                .Select(b => b.LocationId)
                .OrderBy(id => id)
                .ToListAsync(ct);

        return new EffectiveAccessSet(hasAllBranches, branchIds, effective);
    }
}
