using AMS.Modules.ServiceLevel.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.ServiceLevel.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[ServiceLevel].[HolidayBranch]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class HolidayBranchConfiguration : IEntityTypeConfiguration<HolidayBranch>
{
    public void Configure(EntityTypeBuilder<HolidayBranch> builder)
    {
        builder.ToTable("HolidayBranch");

        builder.HasKey(x => new { x.HolidayCalendarId, x.BranchId }).HasName("PK_HolidayBranch");

        builder.Property(x => x.HolidayCalendarId).IsRequired();
        builder.Property(x => x.BranchId).IsRequired();
        builder.Property(x => x.CreatedOnUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);

        builder.HasOne<HolidayCalendar>()
            .WithMany()
            .HasForeignKey(x => x.HolidayCalendarId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_HolidayBranch_HolidayCalendar_HolidayCalendarId");

        builder.HasIndex(x => x.BranchId)
            .HasDatabaseName("IX_HolidayBranch_BranchId");
    }
}
