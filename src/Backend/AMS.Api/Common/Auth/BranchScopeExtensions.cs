using System.Linq.Expressions;

namespace AMS.Api.Common.Auth;

/// <summary>
/// Narrows a query to the branches the caller may see.
/// </summary>
/// <remarks>
/// Not a global query filter, deliberately: branch scope depends on the caller,
/// and a filter that reads ambient request state from inside the model produces
/// a context whose results differ by who resolved it — including in background
/// jobs, where there is no caller at all. Calling this explicitly is one visible
/// line per read.
/// <para>
/// The branch column is passed as an expression rather than read from an
/// interface property. It has to be: on <c>Asset</c> the branch is
/// <c>CurrentLocationId</c>, on a movement it is the destination, on a transfer
/// it is the origin — and the interface property that unified them was a
/// computed C# property mapped as <c>Ignore</c>, which EF cannot translate. That
/// produced a 500 on the asset register for every branch-scoped user while the
/// all-branches path returned early and looked fine.
/// </para>
/// </remarks>
public static class BranchScopeExtensions
{
    /// <summary>
    /// Restricts <paramref name="query"/> to rows whose branch the caller reaches.
    /// </summary>
    /// <param name="query">The query to narrow.</param>
    /// <param name="user">The caller.</param>
    /// <param name="branchSelector">
    /// The mapped column holding the row's branch. Must be a real column — a
    /// computed property cannot be translated to SQL.
    /// </param>
    public static IQueryable<TEntity> InCallerBranches<TEntity>(
        this IQueryable<TEntity> query,
        IUserContext user,
        Expression<Func<TEntity, int?>> branchSelector)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(branchSelector);

        if (user.HasAllBranches)
        {
            return query;
        }

        int[] branches = [.. user.BranchIds];

        // A row with no branch stays visible to anyone who passed the capability
        // check — an unlocated spare belongs to nobody in particular, and hiding
        // it from everyone is not what "no branch" means.
        //
        // An empty reach therefore yields only the unbranched rows, never
        // everything: the failure direction matters more here than the edge case.
        ParameterExpression parameter = branchSelector.Parameters[0];

        Expression body = Expression.OrElse(
            Expression.Equal(branchSelector.Body, Expression.Constant(null, typeof(int?))),
            Expression.Call(
                typeof(Enumerable),
                nameof(Enumerable.Contains),
                [typeof(int)],
                Expression.Constant(branches),
                Expression.Property(branchSelector.Body, nameof(Nullable<int>.Value))));

        return query.Where(Expression.Lambda<Func<TEntity, bool>>(body, parameter));
    }
}
