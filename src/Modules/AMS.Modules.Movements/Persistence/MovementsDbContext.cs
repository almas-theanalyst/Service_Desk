using AMS.Modules.Movements.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace AMS.Modules.Movements.Persistence;

/// <summary>
/// The Movements module's context. Owns schema <c>[Movements]</c> and nothing
/// else (docs/01 §2 rule 1).
/// </summary>
public sealed class MovementsDbContext(DbContextOptions<MovementsDbContext> options) : DbContext(options)
{
    /// <summary>The schema this module owns, and its migrations-history schema.</summary>
    public const string SchemaName = "Movements";

    public DbSet<AssetMovement> AssetMovements => Set<AssetMovement>();

    public DbSet<MovementBatch> MovementBatches => Set<MovementBatch>();

    /// <summary>
    /// Drops EF's automatic index-per-foreign-key convention.
    /// </summary>
    /// <remarks>
    /// The reviewed design decides its own indexes: it adds one where a
    /// query needs it (IX_UserRole_RoleId, IX_RoleCapability_CapabilityName)
    /// and leaves it out where nothing reads that way. Letting EF add one
    /// per foreign key produced 14 indexes the script never asked for -
    /// each of them a write cost on a table somebody measured.
    /// </remarks>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Conventions.Remove<ForeignKeyIndexConvention>();
    }

    // The parameter must be named modelBuilder: CA1725 requires an override
    // to keep the base member's parameter names, and warnings are errors.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        // Consignment numbers. A sequence and not MAX+1: two branches
        // despatching at the same moment would both read the same maximum,
        // and UX_MovementBatch_Number would reject one for no reason a user
        // could act on.
        modelBuilder.HasSequence<long>("MovementBatchNumberSequence", SchemaName)
            .StartsAt(1)
            .IncrementsBy(1);

        // This assembly only. A configuration from another module would put
        // another schema's table under this context.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MovementsDbContext).Assembly);
    }
}
