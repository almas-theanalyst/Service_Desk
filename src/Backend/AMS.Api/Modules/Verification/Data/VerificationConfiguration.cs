using AMS.Api.Modules.Verification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Verification.Data;

internal sealed class PhysicalVerificationCycleConfiguration : IEntityTypeConfiguration<PhysicalVerificationCycle>
{
    public void Configure(EntityTypeBuilder<PhysicalVerificationCycle> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("PhysicalVerificationCycle", "Verification");
        builder.HasKey(cycle => cycle.Id);

        builder.Property(cycle => cycle.CycleName).HasMaxLength(120).IsRequired();
        builder.Property(cycle => cycle.CreatedBy).HasMaxLength(100);
        builder.Property(cycle => cycle.ModifiedBy).HasMaxLength(100);

        builder.HasIndex(cycle => cycle.CycleName)
               .IsUnique()
               .HasDatabaseName("UX_PhysicalVerificationCycle_Name");

        // One open cycle at a time, in the database rather than in a
        // read-then-write check. Two people opening the annual cycle at the same
        // moment both pass such a check, and the captures then split across two
        // campaigns with neither complete — found at the end, when it is too
        // late to merge them.
        builder.HasIndex(cycle => cycle.IsActive)
               .IsUnique()
               .HasFilter("[IsActive] = 1")
               .HasDatabaseName("UX_PhysicalVerificationCycle_OneActive");
    }
}

internal sealed class PhysicalVerificationConfiguration : IEntityTypeConfiguration<PhysicalVerification>
{
    public void Configure(EntityTypeBuilder<PhysicalVerification> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("PhysicalVerification", "Verification");
        builder.HasKey(verification => verification.Id);

        builder.Property(verification => verification.WorkingCondition).HasConversion<string>().HasMaxLength(20);
        builder.Property(verification => verification.ScannedQrValue).HasMaxLength(200);
        builder.Property(verification => verification.PhotoPath).HasMaxLength(400);
        builder.Property(verification => verification.Remarks).HasMaxLength(500);
        builder.Property(verification => verification.CreatedBy).HasMaxLength(100);
        builder.Property(verification => verification.ModifiedBy).HasMaxLength(100);

        builder.Property(verification => verification.GpsLatitude).HasColumnType("decimal(9,6)");
        builder.Property(verification => verification.GpsLongitude).HasColumnType("decimal(9,6)");

        builder.HasOne(verification => verification.Cycle)
               .WithMany()
               .HasForeignKey(verification => verification.PhysicalVerificationCycleId)
               .OnDelete(DeleteBehavior.Restrict);

        // One verification per asset per cycle. The mobile app syncs an offline
        // queue, so the same capture can arrive twice after a flaky connection —
        // the second is treated as "already verified, here is the existing
        // record", never as an error worth retrying forever.
        builder.HasIndex(verification => new
        {
            verification.PhysicalVerificationCycleId,
            verification.AssetId,
        })
               .IsUnique()
               .HasDatabaseName("UX_PhysicalVerification_OnePerAssetPerCycle");

        // Drives the pending-assets exception report, which is the whole reason
        // anyone looks at this table mid-cycle.
        builder.HasIndex(verification => new { verification.LocationId, verification.WorkingCondition })
               .HasDatabaseName("IX_PhysicalVerification_Exceptions");
    }
}
