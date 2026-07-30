using AMS.Api.Modules.Movements.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Movements.Data;

internal sealed class AssetMovementConfiguration : IEntityTypeConfiguration<AssetMovement>
{
    public void Configure(EntityTypeBuilder<AssetMovement> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetMovement", "Movements");
        builder.HasKey(movement => movement.Id);

        builder.Property(movement => movement.MovementType).HasConversion<string>().HasMaxLength(20);
        builder.Property(movement => movement.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(movement => movement.CourierName).HasMaxLength(100);
        builder.Property(movement => movement.TrackingNumber).HasMaxLength(80);
        builder.Property(movement => movement.ChallanNumber).HasMaxLength(80);
        builder.Property(movement => movement.InvoiceNumber).HasMaxLength(80);
        builder.Property(movement => movement.DocumentPath).HasMaxLength(400);
        builder.Property(movement => movement.Remarks).HasMaxLength(500);
        builder.Property(movement => movement.CreatedBy).HasMaxLength(100);
        builder.Property(movement => movement.ModifiedBy).HasMaxLength(100);
        builder.Property(movement => movement.RowVersion).IsRowVersion();

        builder.Ignore(movement => movement.LocationId);

        builder.HasIndex(movement => new { movement.Status, movement.ToLocationId })
               .HasDatabaseName("IX_AssetMovement_Incoming");

        // A shipment from a branch to itself is always a data-entry mistake, and
        // it is cheaper to reject it here than to explain it later.
        builder.ToTable(table => table.HasCheckConstraint(
            "CK_AssetMovement_DifferentBranches",
            "[FromLocationId] <> [ToLocationId]"));
    }
}
