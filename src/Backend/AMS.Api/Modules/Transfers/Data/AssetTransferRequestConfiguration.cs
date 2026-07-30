using AMS.Api.Modules.Transfers.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Transfers.Data;

internal sealed class AssetTransferRequestConfiguration : IEntityTypeConfiguration<AssetTransferRequest>
{
    public void Configure(EntityTypeBuilder<AssetTransferRequest> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetTransferRequest", "Transfers");
        builder.HasKey(request => request.Id);

        builder.Property(request => request.TransferType).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.SapSyncStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(request => request.FromCostCenter).HasMaxLength(40);
        builder.Property(request => request.ToCostCenter).HasMaxLength(40);
        builder.Property(request => request.Remarks).HasMaxLength(500);
        builder.Property(request => request.CreatedBy).HasMaxLength(100);
        builder.Property(request => request.ModifiedBy).HasMaxLength(100);
        builder.Property(request => request.RowVersion).IsRowVersion();

        builder.Ignore(request => request.LocationId);

        builder.HasIndex(request => new { request.Status, request.FromLocationId })
               .HasDatabaseName("IX_AssetTransferRequest_Queue");

        // The background job that pushes to SAP drains on this.
        builder.HasIndex(request => request.SapSyncStatus)
               .HasFilter("[SapSyncStatus] = 'Pending'")
               .HasDatabaseName("IX_AssetTransferRequest_SapPending");

        // Each type requires its own pair. Enforced in SQL because the row is
        // also written by the SAP inbound sync, which does not come through the
        // application's validation.
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_AssetTransferRequest_TypePair",
            """
            ([TransferType] = 'Employee'   AND [ToEmployeeId]   IS NOT NULL) OR
            ([TransferType] = 'Department' AND [ToDepartmentId] IS NOT NULL) OR
            ([TransferType] = 'Branch'     AND [ToLocationId]   IS NOT NULL) OR
            ([TransferType] = 'CostCenter' AND [ToCostCenter]   IS NOT NULL)
            """));
    }
}
