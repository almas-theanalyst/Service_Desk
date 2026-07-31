using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AMS.Api.Common.Persistence;

/// <summary>
/// Runs work inside a transaction that survives a transient connection fault.
/// </summary>
/// <remarks>
/// The connection is configured with <c>EnableRetryOnFailure</c>, and EF refuses
/// a hand-rolled <c>BeginTransaction</c> under a retrying execution strategy —
/// it cannot know whether replaying the work is safe, so it declines to guess.
/// The refusal is an <c>InvalidOperationException</c> at run time, not a compile
/// error, which is why every multi-table write in this system failed the same
/// way and nothing caught it until an integration test called one.
/// <para>
/// The strategy owns the transaction, so a retry replays the whole unit rather
/// than half of it. Any work passed here must therefore be safe to run twice:
/// read state inside the callback, not before it.
/// </para>
/// </remarks>
public static class TransactionExtensions
{
    /// <summary>Executes <paramref name="work"/> in a retriable transaction and returns its result.</summary>
    public static async Task<TResult> ExecuteInTransactionAsync<TResult>(
        this AmsDbContext db,
        Func<CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(work);

        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(
            cancellationToken,
            async (token) =>
            {
                await using IDbContextTransaction transaction = await db.Database
                    .BeginTransactionAsync(token)
                    .ConfigureAwait(false);

                TResult result = await work(token).ConfigureAwait(false);

                await db.SaveChangesAsync(token).ConfigureAwait(false);
                await transaction.CommitAsync(token).ConfigureAwait(false);

                return result;
            }).ConfigureAwait(false);
    }
}
