using AMS.Modules.Verification.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.Verification.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[Verification].[PhysicalVerification]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class PhysicalVerificationConfiguration : IEntityTypeConfiguration<PhysicalVerification>
{
    public void Configure(EntityTypeBuilder<PhysicalVerification> builder)
    {
        builder.ToTable("PhysicalVerification", table =>
        {
            table.HasCheckConstraint("CK_PhysicalVerification_Condition", "([WorkingCondition] IN (N'Good', N'MinorDamage', N'Damaged', N'NotWorking', N'Missing'))");
        });

        builder.HasKey(x => x.Id).HasName("PK_PhysicalVerification");

        builder.Property(x => x.Id).IsRequired();
        builder.Property(x => x.PhysicalVerificationCycleId).IsRequired();
        builder.Property(x => x.AssetId).IsRequired();
        builder.Property(x => x.ScannedQrValue).HasMaxLength(200);
        builder.Property(x => x.HasQrMismatch).IsRequired();
        builder.Property(x => x.WorkingCondition).HasMaxLength(20).IsRequired();
        builder.Property(x => x.SerialVerified).IsRequired();
        builder.Property(x => x.GpsLatitude).HasPrecision(9, 6);
        builder.Property(x => x.GpsLongitude).HasPrecision(9, 6);
        builder.Property(x => x.PhotoPath).HasMaxLength(400);
        builder.Property(x => x.VerifiedByUserId).IsRequired();
        builder.Property(x => x.VerifiedOnUtc).IsRequired();
        builder.Property(x => x.Remarks).HasMaxLength(500);
        builder.Property(x => x.CreatedOnUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.ModifiedBy).HasMaxLength(100);

        builder.HasOne<PhysicalVerificationCycle>()
            .WithMany()
            .HasForeignKey(x => x.PhysicalVerificationCycleId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_PhysicalVerification_PhysicalVerificationCycle_PhysicalVerificationCycleId");

        builder.HasIndex(x => new { x.PhysicalVerificationCycleId, x.AssetId })
            .IsUnique()
            .HasDatabaseName("UX_PhysicalVerification_OnePerAssetPerCycle");

        builder.HasIndex(x => new { x.LocationId, x.WorkingCondition })
            .HasDatabaseName("IX_PhysicalVerification_Exceptions");

        builder.HasIndex(x => x.ClientCaptureId)
            .IsUnique()
            .HasFilter("[ClientCaptureId] IS NOT NULL")
            .HasDatabaseName("UX_PhysicalVerification_ClientCapture");
    }
}
