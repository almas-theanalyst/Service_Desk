using AMS.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.Assets.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[Assets].[Asset]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("Asset", table =>
        {
            table.HasCheckConstraint("CK_Asset_CalibrationWindow", "([CalibrationEndDate] IS NULL OR [CalibrationStartDate] IS NULL OR [CalibrationEndDate] >= [CalibrationStartDate])");
            table.IsTemporal(temporal =>
            {
                temporal.HasPeriodStart("SysStartTime");
                temporal.HasPeriodEnd("SysEndTime");
                temporal.UseHistoryTable("AssetHistory", "Assets");
            });
        });

        builder.HasKey(x => x.Id).HasName("PK_Asset");

        builder.Property(x => x.Id).IsRequired();
        builder.Property(x => x.AssetNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.AssetName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SerialNumber).HasMaxLength(100);
        builder.Property(x => x.Hostname).HasMaxLength(100);
        builder.Property(x => x.AssetCategoryId).IsRequired();
        builder.Property(x => x.AssetStatusId).IsRequired();
        builder.Property(x => x.CostCenter).HasMaxLength(40);
        builder.Property(x => x.QrCodeValue).HasMaxLength(100);
        builder.Property(x => x.BarcodeValue).HasMaxLength(100);
        builder.Property(x => x.ErpAssetNumber).HasMaxLength(50);
        builder.Property(x => x.SapAssetNumber).HasMaxLength(50);
        builder.Property(x => x.SapAssetClass).HasMaxLength(50);
        builder.Property(x => x.SapPlant).HasMaxLength(20);
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        builder.Property(x => x.IsDeleted).IsRequired();
        builder.Property(x => x.CreatedOnUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.ModifiedBy).HasMaxLength(100);
        // R2-22: the token for a system-versioned table. SysStartTime is history only.
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasOne<AssetCategory>()
            .WithMany()
            .HasForeignKey(x => x.AssetCategoryId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Asset_AssetCategory_AssetCategoryId");

        builder.HasOne<AssetStatus>()
            .WithMany()
            .HasForeignKey(x => x.AssetStatusId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Asset_AssetStatus_AssetStatusId");

        builder.HasIndex(x => x.AssetNumber)
            .IsUnique()
            .HasDatabaseName("UX_Asset_Number");

        builder.HasIndex(x => x.QrCodeValue)
            .IsUnique()
            .HasFilter("[QrCodeValue] IS NOT NULL")
            .HasDatabaseName("UX_Asset_QrCode");

        builder.HasIndex(x => x.SapAssetNumber)
            .IsUnique()
            .HasFilter("[SapAssetNumber] IS NOT NULL")
            .HasDatabaseName("UX_Asset_SapNumber");

        builder.HasIndex(x => new { x.CurrentLocationId, x.AssetStatusId })
            .HasDatabaseName("IX_Asset_LocationStatus");

        builder.HasIndex(x => x.SerialNumber)
            .HasDatabaseName("IX_Asset_Serial");

        builder.HasIndex(x => x.AssetCategoryId)
            .HasDatabaseName("IX_Asset_AssetCategoryId");

        builder.HasIndex(x => x.AssetStatusId)
            .HasDatabaseName("IX_Asset_AssetStatusId");
    }
}
