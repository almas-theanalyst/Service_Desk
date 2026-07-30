using AMS.Api.Modules.Allocations.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Allocations.Data;

internal sealed class AssetAllocationConfiguration : IEntityTypeConfiguration<AssetAllocation>
{
    public void Configure(EntityTypeBuilder<AssetAllocation> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetAllocation", "Allocations");
        builder.HasKey(allocation => allocation.Id);

        builder.Property(allocation => allocation.Remarks).HasMaxLength(500);
        builder.Property(allocation => allocation.CreatedBy).HasMaxLength(100);
        builder.Property(allocation => allocation.ModifiedBy).HasMaxLength(100);
        builder.Property(allocation => allocation.RowVersion).IsRowVersion();

        // Derived in C# from the timestamps — never stored, never mapped.
        builder.Ignore(allocation => allocation.AllocationStatus);

        // The rule the whole module rests on: one open allocation per asset.
        // Filtered on ReturnedOnUtc so the closed history can hold as many rows
        // as the asset has had holders. Callers catch the unique violation
        // (SQL Server 2601) and show a conflict rather than a 500.
        builder.HasIndex(allocation => allocation.AssetId)
               .IsUnique()
               .HasFilter("[ReturnedOnUtc] IS NULL")
               .HasDatabaseName("UX_AssetAllocation_OneActivePerAsset");

        builder.HasIndex(allocation => new { allocation.LocationId, allocation.EmployeeId })
               .HasDatabaseName("IX_AssetAllocation_LocationEmployee");
    }
}

internal sealed class AssetAllocationApprovalConfiguration : IEntityTypeConfiguration<AssetAllocationApproval>
{
    public void Configure(EntityTypeBuilder<AssetAllocationApproval> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetAllocationApproval", "Allocations");
        builder.HasKey(approval => approval.Id);

        builder.Property(approval => approval.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(approval => approval.DecisionRemarks).HasMaxLength(500);
        builder.Property(approval => approval.CreatedBy).HasMaxLength(100);
        builder.Property(approval => approval.ModifiedBy).HasMaxLength(100);

        // The pending queue is the screen this table exists for.
        builder.HasIndex(approval => new { approval.Status, approval.LocationId })
               .HasDatabaseName("IX_AssetAllocationApproval_Queue");
    }
}

internal sealed class AssetReturnImageConfiguration : IEntityTypeConfiguration<AssetReturnImage>
{
    public void Configure(EntityTypeBuilder<AssetReturnImage> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetReturnImage", "Allocations");
        builder.HasKey(image => image.Id);

        builder.Property(image => image.ImagePath).HasMaxLength(400).IsRequired();
        builder.Property(image => image.Caption).HasMaxLength(200);

        builder.HasOne(image => image.Allocation)
               .WithMany()
               .HasForeignKey(image => image.AllocationId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AssetAcknowledgementConfiguration : IEntityTypeConfiguration<AssetAcknowledgement>
{
    public void Configure(EntityTypeBuilder<AssetAcknowledgement> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetAcknowledgement", "Allocations");
        builder.HasKey(acknowledgement => acknowledgement.Id);

        builder.Property(acknowledgement => acknowledgement.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(acknowledgement => acknowledgement.DocumentPath).HasMaxLength(400);
        builder.Property(acknowledgement => acknowledgement.SignatureImagePath).HasMaxLength(400);
        builder.Property(acknowledgement => acknowledgement.CreatedBy).HasMaxLength(100);
        builder.Property(acknowledgement => acknowledgement.ModifiedBy).HasMaxLength(100);

        builder.HasOne(acknowledgement => acknowledgement.Allocation)
               .WithMany()
               .HasForeignKey(acknowledgement => acknowledgement.AllocationId)
               .OnDelete(DeleteBehavior.Cascade);

        // One consent form per allocation.
        builder.HasIndex(acknowledgement => acknowledgement.AllocationId)
               .IsUnique()
               .HasDatabaseName("UX_AssetAcknowledgement_Allocation");
    }
}

internal sealed class CustomerSiteConfiguration : IEntityTypeConfiguration<CustomerSite>
{
    public void Configure(EntityTypeBuilder<CustomerSite> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("CustomerSite", "Allocations");
        builder.HasKey(site => site.Id);

        builder.Property(site => site.SiteName).HasMaxLength(200).IsRequired();
        builder.Property(site => site.City).HasMaxLength(100);
        builder.Property(site => site.Address).HasMaxLength(500);
        builder.Property(site => site.CreatedBy).HasMaxLength(100);
        builder.Property(site => site.ModifiedBy).HasMaxLength(100);

        // Six decimal places is roughly 0.1 m — a site pin, not a survey.
        builder.Property(site => site.Latitude).HasColumnType("decimal(9,6)");
        builder.Property(site => site.Longitude).HasColumnType("decimal(9,6)");
    }
}

internal sealed class AssetSiteMappingConfiguration : IEntityTypeConfiguration<AssetSiteMapping>
{
    public void Configure(EntityTypeBuilder<AssetSiteMapping> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetSiteMapping", "Allocations");
        builder.HasKey(mapping => mapping.Id);

        builder.Property(mapping => mapping.CreatedBy).HasMaxLength(100);
        builder.Property(mapping => mapping.ModifiedBy).HasMaxLength(100);

        builder.HasOne(mapping => mapping.CustomerSite)
               .WithMany()
               .HasForeignKey(mapping => mapping.CustomerSiteId)
               .OnDelete(DeleteBehavior.Restrict);

        // An asset is installed at one site at a time. History keeps the rest.
        builder.HasIndex(mapping => mapping.AssetId)
               .IsUnique()
               .HasFilter("[RemovedOnUtc] IS NULL")
               .HasDatabaseName("UX_AssetSiteMapping_OneActivePerAsset");
    }
}
