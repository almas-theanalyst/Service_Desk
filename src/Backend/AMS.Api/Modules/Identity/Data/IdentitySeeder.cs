using AMS.Api.Common.Abstractions;
using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Identity.Data;

/// <summary>
/// The capability registry, the shipped roles, and a development administrator.
/// </summary>
/// <remarks>
/// Capabilities and roles are reference data: a capability referenced by an
/// endpoint but missing from the registry denies everyone, silently, forever. So
/// they seed in every environment; only the administrator account is gated on
/// Development.
/// </remarks>
internal sealed class IdentitySeeder(IPasswordHasher<object> hasher) : IModuleSeeder
{
    /// <summary>After Organization, because the development user links to an employee.</summary>
    public int Order => 30;

    public async Task SeedAsync(AmsDbContext db, bool includeSampleData, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        await SeedCapabilitiesAsync(db, cancellationToken).ConfigureAwait(false);
        await SeedRolesAsync(db, cancellationToken).ConfigureAwait(false);

        if (includeSampleData)
        {
            await SeedAdministratorAsync(db, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Mirrors the constants the endpoints authorise against.
    /// </summary>
    /// <remarks>
    /// Derived from <see cref="Capabilities.All"/> rather than hand-listed, so
    /// the registry cannot drift from the code. A capability an endpoint
    /// requires but the registry lacks cannot be granted to any role, and the
    /// symptom is a screen that is merely empty.
    /// </remarks>
    private static async Task SeedCapabilitiesAsync(AmsDbContext db, CancellationToken cancellationToken)
    {
        HashSet<string> known = [.. await db.Set<Capability>()
            .Select(capability => capability.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        foreach (string name in Capabilities.All.Where(name => !known.Contains(name)))
        {
            db.Add(new Capability
            {
                Name = name,
                Module = name.Split('.', 2)[0],
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedRolesAsync(AmsDbContext db, CancellationToken cancellationToken)
    {
        foreach (string roleName in WellKnownRoles.All)
        {
            bool exists = await db.Set<Role>()
                .AnyAsync(role => role.RoleName == roleName, cancellationToken)
                .ConfigureAwait(false);

            // Never re-grant an existing role. An administrator who took
            // allocation.approve away from BranchAdmin must not find it restored
            // on the next restart — that is a permission changing itself back,
            // which nobody would think to look for.
            if (exists)
            {
                continue;
            }

            Role role = new()
            {
                RoleName = roleName,
                IsSystemRole = true,
                IsActive = true,
            };

            db.Add(role);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            foreach (string capability in WellKnownRoles.DefaultCapabilitiesFor(roleName))
            {
                db.Add(new RoleCapability { RoleId = role.Id, CapabilityName = capability });
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task SeedAdministratorAsync(AmsDbContext db, CancellationToken cancellationToken)
    {
        if (await db.Set<User>().AnyAsync(user => user.Username == "admin", cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        User admin = new()
        {
            Username = "admin",
            DisplayName = "Development Administrator",
            // Scoped to every branch rather than to a list, so the development
            // account exercises the all-branches path the branch scoping was
            // designed around.
            HasAllBranches = true,
            IsActive = true,
        };

        // Deliberately obvious. This only ever runs in Development, and a
        // plausible-looking password here is one somebody eventually reuses.
        admin.PasswordHash = hasher.HashPassword(admin, "development-only");

        db.Add(admin);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        int superAdminRoleId = await db.Set<Role>()
            .Where(role => role.RoleName == WellKnownRoles.SuperAdmin)
            .Select(role => role.Id)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);

        db.Add(new UserRole { UserId = admin.Id, RoleId = superAdminRoleId });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
