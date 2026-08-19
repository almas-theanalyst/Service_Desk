using AMS.Modules.ServiceLevel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.ServiceLevel.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[ServiceLevel].[BranchOperationalHour]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class BranchOperationalHourConfiguration : IEntityTypeConfiguration<BranchOperationalHour>
{
    public void Configure(EntityTypeBuilder<BranchOperationalHour> builder)
    {
        builder.ToTable("BranchOperationalHour", table =>
        {
            table.HasCheckConstraint("CK_BranchOperationalHour_Window", "([IsRoundTheClock] = 1 OR [StandardEndTime] > [StandardStartTime])");
            table.HasCheckConstraint("CK_BranchOperationalHour_BreakPair", "(([BreakStartTime] IS NULL AND [BreakEndTime] IS NULL) OR ([BreakStartTime] IS NOT NULL AND [BreakEndTime] IS NOT NULL AND [BreakEndTime] > [BreakStartTime]))");
            table.HasCheckConstraint("CK_BranchOperationalHour_BreakInside", "([IsRoundTheClock] = 1 OR [BreakStartTime] IS NULL OR ([BreakStartTime] >= [StandardStartTime] AND [BreakEndTime] <= [StandardEndTime]))");
            table.HasCheckConstraint("CK_BranchOperationalHour_DeferMinutes", "([DeferFinalMinutes] BETWEEN 0 AND 480)");
            table.IsTemporal(temporal =>
            {
                temporal.HasPeriodStart("SysStartTime");
                temporal.HasPeriodEnd("SysEndTime");
                temporal.UseHistoryTable("BranchOperationalHourHistory", "ServiceLevel");
            });
        });

        builder.HasKey(x => x.Id).HasName("PK_BranchOperationalHour");

        builder.Property(x => x.Id).IsRequired();
        builder.Property(x => x.BranchId).IsRequired();
        builder.Property(x => x.IsRoundTheClock).IsRequired().HasDefaultValueSql("0", "DF_BranchOperationalHour_IsRoundTheClock").ValueGeneratedNever();
        builder.Property(x => x.StandardStartTime).IsRequired();
        builder.Property(x => x.StandardEndTime).IsRequired();
        builder.Property(x => x.DeferFinalMinutes).IsRequired().HasDefaultValueSql("30", "DF_BranchOperationalHour_DeferFinalMinutes").ValueGeneratedNever();
        builder.Property(x => x.DeferNewTicketsOnFriday).IsRequired().HasDefaultValueSql("0", "DF_BranchOperationalHour_DeferOnFriday").ValueGeneratedNever();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.CreatedOnUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.ModifiedBy).HasMaxLength(100);
        // R2-22: the token for a system-versioned table. SysStartTime is history only.
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken().HasDefaultValueSql("NEWID()", "DF_BranchOperationalHour_ConcurrencyStamp");

        builder.HasIndex(x => x.BranchId)
            .IsUnique()
            .HasDatabaseName("UX_BranchOperationalHour_Branch");
    }
}
