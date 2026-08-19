using AMS.Modules.ServiceLevel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.ServiceLevel.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[ServiceLevel].[BranchOperationalDay]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class BranchOperationalDayConfiguration : IEntityTypeConfiguration<BranchOperationalDay>
{
    public void Configure(EntityTypeBuilder<BranchOperationalDay> builder)
    {
        builder.ToTable("BranchOperationalDay", table =>
        {
            table.HasCheckConstraint("CK_BranchOperationalDay_DayOfWeek", "([DayOfWeek] BETWEEN 0 AND 6)");
            table.HasCheckConstraint("CK_BranchOperationalDay_DayType", "([DayType] IN (N'Standard', N'Custom', N'TwentyFourHour'))");
            table.HasCheckConstraint("CK_BranchOperationalDay_CustomTimes", "([DayType] <> N'Custom' OR ([StartTime] IS NOT NULL AND [EndTime] IS NOT NULL AND [EndTime] > [StartTime]))");
            table.HasCheckConstraint("CK_BranchOperationalDay_CustomBreak", "(([BreakStartTime] IS NULL AND [BreakEndTime] IS NULL) OR ([BreakStartTime] IS NOT NULL AND [BreakEndTime] IS NOT NULL AND [BreakEndTime] > [BreakStartTime]))");
        });

        builder.HasKey(x => x.Id).HasName("PK_BranchOperationalDay");

        builder.Property(x => x.Id).IsRequired();
        builder.Property(x => x.BranchOperationalHourId).IsRequired();
        builder.Property(x => x.DayOfWeek).IsRequired();
        builder.Property(x => x.IsWorkingDay).IsRequired();
        builder.Property(x => x.DayType).HasMaxLength(20).IsRequired();

        builder.HasOne<BranchOperationalHour>()
            .WithMany()
            .HasForeignKey(x => x.BranchOperationalHourId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_BranchOperationalDay_BranchOperationalHour_BranchOperationalHourId");

        builder.HasIndex(x => new { x.BranchOperationalHourId, x.DayOfWeek })
            .IsUnique()
            .HasDatabaseName("UX_BranchOperationalDay_Day");
    }
}
