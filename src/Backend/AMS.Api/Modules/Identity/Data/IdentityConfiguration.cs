using AMS.Api.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Identity.Data;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("User", "Identity");
        builder.HasKey(user => user.Id);

        builder.Property(user => user.Username).HasMaxLength(100).IsRequired();
        builder.Property(user => user.DisplayName).HasMaxLength(150).IsRequired();
        builder.Property(user => user.PasswordHash).HasMaxLength(500).IsRequired();
        builder.Property(user => user.Email).HasMaxLength(256);
        builder.Property(user => user.CreatedBy).HasMaxLength(100);
        builder.Property(user => user.ModifiedBy).HasMaxLength(100);
        builder.Property(user => user.RowVersion).IsRowVersion();

        builder.HasIndex(user => user.Username)
               .IsUnique()
               .HasDatabaseName("UX_User_Username");

        // One login per employee. Filtered so the many users with no employee
        // link do not all collide on NULL.
        builder.HasIndex(user => user.EmployeeId)
               .IsUnique()
               .HasFilter("[EmployeeId] IS NOT NULL")
               .HasDatabaseName("UX_User_Employee");
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Role", "Identity");
        builder.HasKey(role => role.Id);

        builder.Property(role => role.RoleName).HasMaxLength(80).IsRequired();
        builder.Property(role => role.Description).HasMaxLength(300);
        builder.Property(role => role.CreatedBy).HasMaxLength(100);
        builder.Property(role => role.ModifiedBy).HasMaxLength(100);

        builder.HasIndex(role => role.RoleName)
               .IsUnique()
               .HasDatabaseName("UX_Role_Name");
    }
}

internal sealed class CapabilityConfiguration : IEntityTypeConfiguration<Capability>
{
    public void Configure(EntityTypeBuilder<Capability> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Capability", "Identity");
        builder.HasKey(capability => capability.Name);

        builder.Property(capability => capability.Name).HasMaxLength(80);
        builder.Property(capability => capability.Module).HasMaxLength(60).IsRequired();
        builder.Property(capability => capability.Description).HasMaxLength(300);
    }
}

internal sealed class RoleCapabilityConfiguration : IEntityTypeConfiguration<RoleCapability>
{
    public void Configure(EntityTypeBuilder<RoleCapability> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RoleCapability", "Identity");
        builder.HasKey(grant => new { grant.RoleId, grant.CapabilityName });

        builder.Property(grant => grant.CapabilityName).HasMaxLength(80);

        builder.HasOne(grant => grant.Role)
               .WithMany(role => role.Capabilities)
               .HasForeignKey(grant => grant.RoleId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("UserRole", "Identity");
        builder.HasKey(membership => new { membership.UserId, membership.RoleId });

        builder.HasOne(membership => membership.User)
               .WithMany(user => user.Roles)
               .HasForeignKey(membership => membership.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(membership => membership.Role)
               .WithMany()
               .HasForeignKey(membership => membership.RoleId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UserBranchConfiguration : IEntityTypeConfiguration<UserBranch>
{
    public void Configure(EntityTypeBuilder<UserBranch> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("UserBranch", "Identity");
        builder.HasKey(reach => new { reach.UserId, reach.LocationId });

        builder.HasOne(reach => reach.User)
               .WithMany(user => user.Branches)
               .HasForeignKey(reach => reach.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // At most one primary branch per user — the UI opens on it, and two
        // candidates means the screen picks arbitrarily and differently per load.
        builder.HasIndex(reach => reach.UserId)
               .IsUnique()
               .HasFilter("[IsPrimary] = 1")
               .HasDatabaseName("UX_UserBranch_OnePrimary");
    }
}

internal sealed class UserCapabilityOverrideConfiguration : IEntityTypeConfiguration<UserCapabilityOverride>
{
    public void Configure(EntityTypeBuilder<UserCapabilityOverride> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("UserCapabilityOverride", "Identity");
        builder.HasKey(entry => new { entry.UserId, entry.CapabilityName });

        builder.Property(entry => entry.CapabilityName).HasMaxLength(80);
        builder.Property(entry => entry.Reason).HasMaxLength(300);

        builder.HasOne(entry => entry.User)
               .WithMany(user => user.CapabilityOverrides)
               .HasForeignKey(entry => entry.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
