using AMS.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Modules.Identity.Persistence;

/// <summary>
/// The Identity module's context. Owns schema <c>[Identity]</c> and nothing
/// else (docs/01 §2 rule 1).
/// </summary>
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    /// <summary>The schema this module owns, and the migrations-history schema.</summary>
    public const string SchemaName = "Identity";

    public DbSet<Capability> Capabilities => Set<Capability>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<User> Users => Set<User>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RoleCapability> RoleCapabilities => Set<RoleCapability>();

    public DbSet<UserCapabilityOverride> UserCapabilityOverrides => Set<UserCapabilityOverride>();

    public DbSet<UserBranch> UserBranches => Set<UserBranch>();

    public DbSet<UserRecoveryCode> UserRecoveryCodes => Set<UserRecoveryCode>();

    // The parameter must be named modelBuilder: CA1725 requires an override to
    // keep the base class's parameter names, and warnings are errors here.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        // This assembly only. A configuration from another module appearing in
        // this model would put another schema's table under this context.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
    }
}
