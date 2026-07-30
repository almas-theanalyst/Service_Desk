using System.Linq.Expressions;
using System.Reflection;
using AMS.Api.Common.Persistence.Abstractions;
using AMS.Api.Common.Persistence.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AMS.Api.Common.Persistence;

/// <summary>
/// The single context over the AssetManagement database.
/// </summary>
/// <remarks>
/// One context, not one per module. Modules own their tables through their own
/// <c>IEntityTypeConfiguration</c> classes in <c>Modules/&lt;Name&gt;/Data</c>, which
/// this discovers by assembly scan — so a module is added by adding a folder.
/// The boundary between modules is enforced by the architecture test on
/// namespaces, not by splitting the connection.
/// </remarks>
public sealed class AmsDbContext(DbContextOptions<AmsDbContext> options) : DbContext(options)
{
    /// <summary>Field-level change trail. Append-only — never updated, never deleted.</summary>
    public DbSet<AssetFieldAudit> FieldAudits => Set<AssetFieldAudit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        modelBuilder.Entity<AssetFieldAudit>(audit =>
        {
            audit.ToTable("AssetFieldAudit", "Audit");
            audit.HasKey(row => row.Id);
            audit.Property(row => row.EntityName).HasMaxLength(100).IsRequired();
            audit.Property(row => row.EntityId).HasMaxLength(64).IsRequired();
            audit.Property(row => row.FieldName).HasMaxLength(128).IsRequired();
            audit.Property(row => row.OldValue).HasMaxLength(1024);
            audit.Property(row => row.NewValue).HasMaxLength(1024);
            audit.Property(row => row.ChangedBy).HasMaxLength(100).IsRequired();
            audit.HasIndex(row => new { row.AssetId, row.ChangedOnUtc }).HasDatabaseName("IX_AFA_Asset");
        });

        // Backs RequestNumberGenerator. Declared here rather than in the
        // ServiceDesk module's configuration because a sequence is a schema
        // object, not an entity, and EF only picks it up from the model root.
        // Without it the generator's SELECT NEXT VALUE FOR fails at runtime with
        // "invalid object name" — and only on the first ticket anyone raises.
        modelBuilder.HasSequence<long>("RequestNumberSequence", "ServiceDesk")
                    .StartsAt(1)
                    .IncrementsBy(1);

        ApplySoftDeleteFilters(modelBuilder);
        ApplyDecimalPrecision(modelBuilder);
    }

    /// <summary>
    /// Adds <c>WHERE IsDeleted = 0</c> to every soft-deletable entity.
    /// </summary>
    /// <remarks>
    /// Applied here by convention rather than per entity: a filter that has to
    /// be remembered on each new table is a filter that will be missing on the
    /// one that matters, and the symptom — scrapped assets reappearing in a
    /// register — reads as a data problem rather than a query problem.
    /// </remarks>
    private static void ApplySoftDeleteFilters(ModelBuilder modelBuilder)
    {
        foreach (IMutableEntityType entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
            {
                continue;
            }

            ParameterExpression parameter = Expression.Parameter(entityType.ClrType, "entity");
            MemberExpression isDeleted = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
            LambdaExpression filter = Expression.Lambda(Expression.Not(isDeleted), parameter);

            entityType.SetQueryFilter(filter);
        }
    }

    /// <summary>
    /// Money is <c>decimal(18,2)</c> everywhere. Left to convention SQL Server
    /// picks <c>decimal(18,2)</c> anyway but warns on every model build; stating
    /// it once here keeps purchase values, contract values and capitalization
    /// amounts consistent and the build quiet.
    /// </summary>
    private static void ApplyDecimalPrecision(ModelBuilder modelBuilder)
    {
        foreach (IMutableProperty property in modelBuilder.Model
                     .GetEntityTypes()
                     .SelectMany(entity => entity.GetProperties())
                     .Where(property => property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?)))
        {
            if (property.GetColumnType() is null)
            {
                property.SetPrecision(18);
                property.SetScale(2);
            }
        }
    }
}
