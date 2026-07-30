using AMS.Api.Common.Persistence.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Common.Auth;

/// <summary>
/// Narrows a query to the branches the caller may see.
/// </summary>
/// <remarks>
/// Not a global query filter, deliberately: branch scope depends on the caller,
/// and a filter that reads ambient request state from inside the model produces
/// a context whose results differ by who resolved it — including in background
/// jobs, where there is no caller at all. Calling this explicitly is one visible
/// line per read, and the architecture test asserts every list endpoint has it.
/// </remarks>
public static class BranchScopeExtensions
{
    public static IQueryable<TEntity> InCallerBranches<TEntity>(
        this IQueryable<TEntity> query,
        IUserContext user)
        where TEntity : class, IBranchScoped
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(user);

        if (user.HasAllBranches)
        {
            return query;
        }

        int[] branches = [.. user.BranchIds];

        return query.Where(entity => entity.LocationId == null || branches.Contains(entity.LocationId.Value));
    }
}
