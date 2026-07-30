using AMS.Api.Modules.ServiceDesk.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.ServiceDesk.Data;

internal sealed class RequestStatusConfiguration : IEntityTypeConfiguration<RequestStatus>
{
    public void Configure(EntityTypeBuilder<RequestStatus> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RequestStatus", "ServiceDesk");
        builder.HasKey(status => status.Id);
        builder.Property(status => status.StatusName).HasMaxLength(50).IsRequired();

        builder.HasIndex(status => status.StatusName)
               .IsUnique()
               .HasDatabaseName("UX_RequestStatus_Name");
    }
}

internal sealed class RequestCategoryConfiguration : IEntityTypeConfiguration<RequestCategory>
{
    public void Configure(EntityTypeBuilder<RequestCategory> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RequestCategory", "ServiceDesk");
        builder.HasKey(category => category.Id);
        builder.Property(category => category.CategoryName).HasMaxLength(100).IsRequired();

        builder.HasIndex(category => category.CategoryName)
               .IsUnique()
               .HasDatabaseName("UX_RequestCategory_Name");
    }
}

internal sealed class RequestSubCategoryConfiguration : IEntityTypeConfiguration<RequestSubCategory>
{
    public void Configure(EntityTypeBuilder<RequestSubCategory> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RequestSubCategory", "ServiceDesk");
        builder.HasKey(subCategory => subCategory.Id);
        builder.Property(subCategory => subCategory.SubCategoryName).HasMaxLength(100).IsRequired();

        builder.HasOne(subCategory => subCategory.RequestCategory)
               .WithMany()
               .HasForeignKey(subCategory => subCategory.RequestCategoryId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(subCategory => new { subCategory.RequestCategoryId, subCategory.SubCategoryName })
               .IsUnique()
               .HasDatabaseName("UX_RequestSubCategory_Name");
    }
}

internal sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("ServiceRequest", "ServiceDesk");
        builder.HasKey(request => request.Id);

        builder.Property(request => request.RequestNumber).HasMaxLength(30).IsRequired();
        builder.Property(request => request.RequestKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.Subject).HasMaxLength(300).IsRequired();
        builder.Property(request => request.Description).HasMaxLength(4000);
        builder.Property(request => request.ManualAssetText).HasMaxLength(200);
        builder.Property(request => request.Resolution).HasMaxLength(4000);
        builder.Property(request => request.CreatedBy).HasMaxLength(100);
        builder.Property(request => request.ModifiedBy).HasMaxLength(100);
        builder.Property(request => request.RowVersion).IsRowVersion();

        builder.HasOne(request => request.RequestStatus)
               .WithMany()
               .HasForeignKey(request => request.RequestStatusId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(request => request.RequestNumber)
               .IsUnique()
               .HasDatabaseName("UX_ServiceRequest_Number");

        // The open queue, which is the screen this table exists for.
        builder.HasIndex(request => new { request.RequestStatusId, request.LocationId, request.Priority })
               .HasDatabaseName("IX_ServiceRequest_Queue");

        // An employee's own tickets — the Employee role's only view of this table.
        builder.HasIndex(request => request.RequestedByEmployeeId)
               .HasDatabaseName("IX_ServiceRequest_Requester");
    }
}

internal sealed class RequestHistoryConfiguration : IEntityTypeConfiguration<RequestHistory>
{
    public void Configure(EntityTypeBuilder<RequestHistory> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RequestHistory", "ServiceDesk");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.EntryText).HasMaxLength(500).IsRequired();
        builder.Property(entry => entry.PerformedBy).HasMaxLength(100).IsRequired();

        builder.HasOne(entry => entry.ServiceRequest)
               .WithMany()
               .HasForeignKey(entry => entry.ServiceRequestId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(entry => new { entry.ServiceRequestId, entry.OccurredOnUtc })
               .HasDatabaseName("IX_RequestHistory_Request");
    }
}

internal sealed class RequestAttachmentConfiguration : IEntityTypeConfiguration<RequestAttachment>
{
    public void Configure(EntityTypeBuilder<RequestAttachment> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RequestAttachment", "ServiceDesk");
        builder.HasKey(attachment => attachment.Id);

        builder.Property(attachment => attachment.AttachmentType).HasMaxLength(30).IsRequired();
        builder.Property(attachment => attachment.FilePath).HasMaxLength(400).IsRequired();
        builder.Property(attachment => attachment.FileName).HasMaxLength(260);

        builder.HasOne(attachment => attachment.ServiceRequest)
               .WithMany()
               .HasForeignKey(attachment => attachment.ServiceRequestId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NewServiceRequestDetailConfiguration : IEntityTypeConfiguration<NewServiceRequestDetail>
{
    public void Configure(EntityTypeBuilder<NewServiceRequestDetail> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("NewServiceRequestDetail", "ServiceDesk");
        builder.HasKey(detail => detail.ServiceRequestId);

        builder.Property(detail => detail.Notes).HasMaxLength(1000);

        builder.HasOne(detail => detail.ServiceRequest)
               .WithOne()
               .HasForeignKey<NewServiceRequestDetail>(detail => detail.ServiceRequestId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class NewServiceRequestItemConfiguration : IEntityTypeConfiguration<NewServiceRequestItem>
{
    public void Configure(EntityTypeBuilder<NewServiceRequestItem> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("NewServiceRequestItem", "ServiceDesk");
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Specification).HasMaxLength(500);

        builder.HasOne(item => item.ServiceRequest)
               .WithMany()
               .HasForeignKey(item => item.ServiceRequestId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable(table => table.HasCheckConstraint(
            "CK_NewServiceRequestItem_PositiveQuantity",
            "[Quantity] > 0"));
    }
}
