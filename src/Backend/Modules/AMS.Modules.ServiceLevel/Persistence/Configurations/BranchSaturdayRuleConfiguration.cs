using AMS.Modules.ServiceLevel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.ServiceLevel.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[ServiceLevel].[BranchSaturdayRule]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class BranchSaturdayRuleConfiguration : IEntityTypeConfiguration<BranchSaturdayRule>
{
    public void Configure(EntityTypeBuilder<BranchSaturdayRule> builder)
    {
        builder.ToTable("BranchSaturdayRule", table =>
        {
            table.HasCheckConstraint("CK_BranchSaturdayRule_Occurrence", "([Occurrence] BETWEEN 1 AND 5)");
        });

        builder.HasKey(x => x.Id).HasName("PK_BranchSaturdayRule");

        builder.Property(x => x.Id).IsRequired();
        builder.Property(x => x.BranchOperationalHourId).IsRequired();
        builder.Property(x => x.Occurrence).IsRequired();
        builder.Property(x => x.IsWorking).IsRequired();

        builder.HasOne<BranchOperationalHour>()
            .WithMany()
            .HasForeignKey(x => x.BranchOperationalHourId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_BranchSaturdayRule_BranchOperationalHour_BranchOperationalHourId");

        builder.HasIndex(x => new { x.BranchOperationalHourId, x.Occurrence })
            .IsUnique()
            .HasDatabaseName("UX_BranchSaturdayRule_Occurrence");
    }
}
