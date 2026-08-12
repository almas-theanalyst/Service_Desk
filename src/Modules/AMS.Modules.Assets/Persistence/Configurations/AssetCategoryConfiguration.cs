using AMS.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Modules.Assets.Persistence.Configurations;

/// <summary>
/// Mirrors <c>[Assets].[AssetCategory]</c> in AMS_Consolidated_Design_v2.sql,
/// including every constraint and index NAME (docs/03 §3).
/// </summary>
public sealed class AssetCategoryConfiguration : IEntityTypeConfiguration<AssetCategory>
{
    public void Configure(EntityTypeBuilder<AssetCategory> builder)
    {
        builder.ToTable("AssetCategory");

        builder.HasKey(x => x.Id).HasName("PK_AssetCategory");

        builder.Property(x => x.Id).IsRequired();
        builder.Property(x => x.CategoryName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.CreatedOnUtc).IsRequired();
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.ModifiedBy).HasMaxLength(100);

        builder.HasOne<AssetCategory>()
            .WithMany()
            .HasForeignKey(x => x.ParentCategoryId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_AssetCategory_AssetCategory_ParentCategoryId");

        builder.HasIndex(x => x.CategoryName)
            .IsUnique()
            .HasDatabaseName("UX_AssetCategory_Name");

        builder.HasIndex(x => x.ParentCategoryId)
            .HasDatabaseName("IX_AssetCategory_ParentCategoryId");
    }
}
