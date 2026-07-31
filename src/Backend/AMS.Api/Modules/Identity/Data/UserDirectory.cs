using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Identity.Contracts;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Identity.Data;

/// <summary>Implements the employee-to-account port.</summary>
internal sealed class UserDirectory(AmsDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<int, int>> GetUserIdsByEmployeeAsync(
        IReadOnlyCollection<int> employeeIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(employeeIds);

        if (employeeIds.Count == 0)
        {
            return new Dictionary<int, int>();
        }

        int[] ids = [.. employeeIds.Distinct()];

        return await db.Set<User>()
            .AsNoTracking()
            .Where(user => user.EmployeeId != null && ids.Contains(user.EmployeeId.Value) && user.IsActive)
            .ToDictionaryAsync(user => user.EmployeeId!.Value, user => user.Id, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<int>> GetUserIdsWithCapabilityAsync(
        string capability,
        CancellationToken cancellationToken)
    {
        // Through the role grants rather than a hard-coded role name, so it
        // stays correct after an administrator moves the capability elsewhere.
        // Per-user denies are honoured; per-user grants are included too, which
        // is why this is a union rather than a single join.
        List<int> fromRoles = await db.Set<UserRole>()
            .AsNoTracking()
            .Where(membership => db.Set<RoleCapability>()
                .Any(grant => grant.RoleId == membership.RoleId && grant.CapabilityName == capability))
            .Select(membership => membership.UserId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        List<int> granted = await db.Set<UserCapabilityOverride>()
            .AsNoTracking()
            .Where(entry => entry.CapabilityName == capability && entry.IsGranted)
            .Select(entry => entry.UserId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        HashSet<int> denied = [.. await db.Set<UserCapabilityOverride>()
            .AsNoTracking()
            .Where(entry => entry.CapabilityName == capability && !entry.IsGranted)
            .Select(entry => entry.UserId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        return [.. fromRoles.Concat(granted).Distinct().Where(userId => !denied.Contains(userId))];
    }
}
