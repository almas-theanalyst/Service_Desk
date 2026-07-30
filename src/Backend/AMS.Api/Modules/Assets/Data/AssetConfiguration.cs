using AMS.Api.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Assets.Data;

internal sealed class AssetCategoryConfiguration : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetCategory", "Assets");
        builder.HasKey(category => category.Id);

        builder.Property(category => category.CategoryName).HasMaxLength(100).IsRequired();

        builder.HasIndex(category => category.CategoryName)
               .IsUnique()
               .HasDatabaseName("UX_AssetCategory_Name");

        builder.HasOne(category => category.ParentCategory)
               .WithMany()
               .HasForeignKey(category => category.ParentCategoryId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetStatusConfiguration : IEntityTypeConfiguration<AssetStatus>
{
    public void Configure(EntityTypeBuilder<AssetStatus> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetStatus", "Assets");
        builder.HasKey(status => status.Id);

        builder.Property(status => status.StatusName).HasMaxLength(50).IsRequired();

        builder.HasIndex(status => status.StatusName)
               .IsUnique()
               .HasDatabaseName("UX_AssetStatus_Name");
    }
}

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Asset", "Assets");
        builder.HasKey(asset => asset.Id);

        builder.Property(asset => asset.AssetNumber).HasMaxLength(40).IsRequired();
        builder.Property(asset => asset.AssetName).HasMaxLength(200).IsRequired();
        builder.Property(asset => asset.SerialNumber).HasMaxLength(100);
        builder.Property(asset => asset.Hostname).HasMaxLength(100);
        builder.Property(asset => asset.CostCenter).HasMaxLength(40);
        builder.Property(asset => asset.QrCodeValue).HasMaxLength(100);
        builder.Property(asset => asset.BarcodeValue).HasMaxLength(100);
        builder.Property(asset => asset.ErpAssetNumber).HasMaxLength(50);
        builder.Property(asset => asset.SapAssetNumber).HasMaxLength(50);
        builder.Property(asset => asset.SapAssetClass).HasMaxLength(50);
        builder.Property(asset => asset.SapPlant).HasMaxLength(20);
        builder.Property(asset => asset.Remarks).HasMaxLength(1000);
        builder.Property(asset => asset.CreatedBy).HasMaxLength(100);
        builder.Property(asset => asset.ModifiedBy).HasMaxLength(100);
        builder.Property(asset => asset.RowVersion).IsRowVersion();

        builder.HasIndex(asset => asset.AssetNumber)
               .IsUnique()
               .HasDatabaseName("UX_Asset_Number");

        // Filtered uniques: most assets have no QR value yet, no SAP number and
        // no serial. Unfiltered, they would all collide on NULL.
        builder.HasIndex(asset => asset.QrCodeValue)
               .IsUnique()
               .HasFilter("[QrCodeValue] IS NOT NULL")
               .HasDatabaseName("UX_Asset_QrCode");

        builder.HasIndex(asset => asset.SapAssetNumber)
               .IsUnique()
               .HasFilter("[SapAssetNumber] IS NOT NULL")
               .HasDatabaseName("UX_Asset_SapNumber");

        builder.HasIndex(asset => asset.SerialNumber)
               .HasDatabaseName("IX_Asset_Serial");

        // Branch leads: every scoped register read filters on it before anything else.
        builder.HasIndex(asset => new { asset.CurrentLocationId, asset.AssetStatusId })
               .HasDatabaseName("IX_Asset_LocationStatus");

        builder.HasOne(asset => asset.AssetCategory)
               .WithMany()
               .HasForeignKey(asset => asset.AssetCategoryId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(asset => asset.AssetStatus)
               .WithMany()
               .HasForeignKey(asset => asset.AssetStatusId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.ToTable(table => table.HasCheckConstraint(
            "CK_Asset_CalibrationWindow",
            "[CalibrationEndDate] IS NULL OR [CalibrationStartDate] IS NULL OR [CalibrationEndDate] >= [CalibrationStartDate]"));
    }
}

internal sealed class AssetEventConfiguration : IEntityTypeConfiguration<AssetEvent>
{
    public void Configure(EntityTypeBuilder<AssetEvent> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetEvent", "Assets");
        // Matching soft-delete filter. Asset is filtered on IsDeleted, and this
        // is the required end of that relationship — without the same filter
        // here, querying this table directly returns rows whose asset has been
        // deleted, which is the one thing the soft delete was supposed to stop.
        builder.HasQueryFilter(assetEvent => !assetEvent.Asset!.IsDeleted);

        builder.HasKey(assetEvent => assetEvent.Id);

        builder.Property(assetEvent => assetEvent.EventType).HasMaxLength(50).IsRequired();
        builder.Property(assetEvent => assetEvent.Description).HasMaxLength(500).IsRequired();
        builder.Property(assetEvent => assetEvent.PerformedBy).HasMaxLength(100).IsRequired();
        builder.Property(assetEvent => assetEvent.EmployeeNameSnapshot).HasMaxLength(150);
        builder.Property(assetEvent => assetEvent.LocationNameSnapshot).HasMaxLength(100);

        builder.HasOne(assetEvent => assetEvent.Asset)
               .WithMany()
               .HasForeignKey(assetEvent => assetEvent.AssetId)
               .OnDelete(DeleteBehavior.Restrict);

        // Descending on time: the timeline is always read newest-first, and this
        // lets it come straight off the index.
        builder.HasIndex(assetEvent => new { assetEvent.AssetId, assetEvent.EventOnUtc })
               .IsDescending(false, true)
               .HasDatabaseName("IX_AssetEvent_Asset");
    }
}

internal sealed class AssetHardwareDetailConfiguration : IEntityTypeConfiguration<AssetHardwareDetail>
{
    public void Configure(EntityTypeBuilder<AssetHardwareDetail> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetHardwareDetail", "Assets");
        // Matching soft-delete filter. Asset is filtered on IsDeleted, and this
        // is the required end of that relationship — without the same filter
        // here, querying this table directly returns rows whose asset has been
        // deleted, which is the one thing the soft delete was supposed to stop.
        builder.HasQueryFilter(detail => !detail.Asset!.IsDeleted);

        builder.HasKey(detail => detail.AssetId);

        builder.Property(detail => detail.Make).HasMaxLength(100);
        builder.Property(detail => detail.Model).HasMaxLength(100);
        builder.Property(detail => detail.ChassisType).HasMaxLength(50);
        builder.Property(detail => detail.Processor).HasMaxLength(150);
        builder.Property(detail => detail.MonitorModel).HasMaxLength(100);
        builder.Property(detail => detail.MonitorSerialNumber).HasMaxLength(100);
        builder.Property(detail => detail.MacAddress).HasMaxLength(50);
        builder.Property(detail => detail.IpAddress).HasMaxLength(45);
        builder.Property(detail => detail.CreatedBy).HasMaxLength(100);
        builder.Property(detail => detail.ModifiedBy).HasMaxLength(100);

        builder.HasOne(detail => detail.Asset)
               .WithOne()
               .HasForeignKey<AssetHardwareDetail>(detail => detail.AssetId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AssetSoftwareDetailConfiguration : IEntityTypeConfiguration<AssetSoftwareDetail>
{
    public void Configure(EntityTypeBuilder<AssetSoftwareDetail> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetSoftwareDetail", "Assets");
        // Matching soft-delete filter. Asset is filtered on IsDeleted, and this
        // is the required end of that relationship — without the same filter
        // here, querying this table directly returns rows whose asset has been
        // deleted, which is the one thing the soft delete was supposed to stop.
        builder.HasQueryFilter(detail => !detail.Asset!.IsDeleted);

        builder.HasKey(detail => detail.AssetId);

        builder.Property(detail => detail.OperatingSystem).HasMaxLength(120);
        builder.Property(detail => detail.OperatingSystemBuild).HasMaxLength(60);
        builder.Property(detail => detail.Architecture).HasMaxLength(20);
        builder.Property(detail => detail.OfficeVersion).HasMaxLength(80);
        builder.Property(detail => detail.Antivirus).HasMaxLength(120);
        builder.Property(detail => detail.CreatedBy).HasMaxLength(100);
        builder.Property(detail => detail.ModifiedBy).HasMaxLength(100);

        builder.HasOne(detail => detail.Asset)
               .WithOne()
               .HasForeignKey<AssetSoftwareDetail>(detail => detail.AssetId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AssetPurchaseDetailConfiguration : IEntityTypeConfiguration<AssetPurchaseDetail>
{
    public void Configure(EntityTypeBuilder<AssetPurchaseDetail> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetPurchaseDetail", "Assets");
        // Matching soft-delete filter. Asset is filtered on IsDeleted, and this
        // is the required end of that relationship — without the same filter
        // here, querying this table directly returns rows whose asset has been
        // deleted, which is the one thing the soft delete was supposed to stop.
        builder.HasQueryFilter(detail => !detail.Asset!.IsDeleted);

        builder.HasKey(detail => detail.AssetId);

        builder.Property(detail => detail.PurchaseOrderNumber).HasMaxLength(50);
        builder.Property(detail => detail.InvoiceNumber).HasMaxLength(50);
        builder.Property(detail => detail.CreatedBy).HasMaxLength(100);
        builder.Property(detail => detail.ModifiedBy).HasMaxLength(100);

        builder.HasOne(detail => detail.Asset)
               .WithOne()
               .HasForeignKey<AssetPurchaseDetail>(detail => detail.AssetId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable(table => table.HasCheckConstraint(
            "CK_AssetPurchaseDetail_WarrantyWindow",
            "[WarrantyEndDate] IS NULL OR [WarrantyStartDate] IS NULL OR [WarrantyEndDate] >= [WarrantyStartDate]"));
    }
}
