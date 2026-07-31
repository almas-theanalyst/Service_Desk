using AMS.Api.Common.Persistence;

namespace AMS.Api.Common.Abstractions;

/// <summary>
/// Seeds the data one module owns.
/// </summary>
/// <remarks>
/// Per module rather than one central seeder, for the same reason modules own
/// their own EF configurations: a single seeder has to name every module's
/// entities, which puts a dependency on all thirteen in one file and breaks the
/// boundary the rest of the system keeps. An architecture test caught exactly
/// that and this interface is the answer.
/// <para>
/// Implementations must be idempotent and additive. Seeding runs on every
/// startup, and re-running it must never undo an administrator's work — in
/// particular, a capability removed from a role by hand must not come back.
/// </para>
/// </remarks>
public interface IModuleSeeder
{
    /// <summary>
    /// Run order. Lower runs first, because foreign keys point somewhere:
    /// Organization before Assets, Assets before anything holding an AssetId.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Seeds this module.
    /// </summary>
    /// <param name="db">The shared context. The runner owns saving boundaries.</param>
    /// <param name="includeSampleData">
    /// False outside Development. Reference data — lookups an endpoint fails
    /// without — is seeded regardless; demonstration rows are not.
    /// </param>
    /// <param name="cancellationToken">Cancellation.</param>
    Task SeedAsync(AmsDbContext db, bool includeSampleData, CancellationToken cancellationToken);
}
