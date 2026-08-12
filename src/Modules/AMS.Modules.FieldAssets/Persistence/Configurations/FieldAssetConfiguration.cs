using AMS.Modules.FieldAssets.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.FieldAssets.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[FieldAssets].[FieldAsset]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class FieldAssetConfiguration : IEntityTypeConfiguration<FieldAsset>
{
    public void Configure(EntityTypeBuilder<FieldAsset> builder)
    {
        builder.ToTable("FieldAsset", table =>
        {
            table.HasCheckConstraint("CK_FieldAsset_Status", "([Status] IN (N'InService', N'UnderRepair', N'Idle', N'Scrapped'))");
        });

        builder.HasKey(x => x.Id).HasName("PK_FieldAsset");

        builder.Property(x => x.Id).IsRequired();
        builder.Property(x => x.AssetNo).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.Property(x => x.CategoryName).HasMaxLength(100);
        builder.Property(x => x.Make).HasMaxLength(100);
        builder.Property(x => x.Model).HasMaxLength(100);
        builder.Property(x => x.SerialNumber).HasMaxLength(100);
        builder.Property(x => x.SiteName).HasMaxLength(200);
        builder.Property(x => x.CustomerName).HasMaxLength(200);
        builder.Property(x => x.Status).HasMaxLength(30).IsRequired();
        builder.Property(x => x.PurchaseCost).HasPrecision(18, 2);
        builder.Property(x => x.Remarks).HasMaxLength(1000);
        builder.Property(x => x.IsDeleted).IsRequired();
        builder.Property(x => x.CreatedOnUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.ModifiedBy).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.AssetNo)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0")
            .HasDatabaseName("UX_FieldAsset_AssetNo");

        builder.HasIndex(x => new { x.LocationId, x.Status })
            .HasDatabaseName("IX_FieldAsset_LocationStatus");

        builder.HasIndex(x => x.ImportBatchId)
            .HasDatabaseName("IX_FieldAsset_ImportBatch");
    }
}
