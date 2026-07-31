using AMS.Api.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Assets.Data;

internal sealed class CustomFieldDefinitionConfiguration : IEntityTypeConfiguration<CustomFieldDefinition>
{
    public void Configure(EntityTypeBuilder<CustomFieldDefinition> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("CustomFieldDefinition", "Assets");
        builder.HasKey(definition => definition.Id);

        builder.Property(definition => definition.FieldName).HasMaxLength(80).IsRequired();
        builder.Property(definition => definition.DisplayLabel).HasMaxLength(150).IsRequired();
        builder.Property(definition => definition.FieldType).HasConversion<string>().HasMaxLength(20);
        builder.Property(definition => definition.ValidationRegex).HasMaxLength(300);
        builder.Property(definition => definition.DefaultValue).HasMaxLength(300);

        // Four places, not two: a battery health of 87.5% is a percentage with a
        // fraction, and rounding it at storage loses the only digit that moves.
        builder.Property(definition => definition.MinValue).HasColumnType("decimal(18,4)");
        builder.Property(definition => definition.MaxValue).HasColumnType("decimal(18,4)");

        builder.HasOne(definition => definition.AssetCategory)
               .WithMany()
               .HasForeignKey(definition => definition.AssetCategoryId)
               .OnDelete(DeleteBehavior.Restrict);

        // One field name per category. The name is a stable integration key, so
        // two fields sharing it in one category would make "battery_health"
        // ambiguous for the agent that writes it.
        builder.HasIndex(definition => new { definition.AssetCategoryId, definition.FieldName })
               .IsUnique()
               .HasDatabaseName("UX_CustomFieldDefinition_CategoryField");

        builder.ToTable(table => table.HasCheckConstraint(
            "CK_CustomFieldDefinition_Range",
            "[MinValue] IS NULL OR [MaxValue] IS NULL OR [MaxValue] >= [MinValue]"));
    }
}

internal sealed class CustomFieldOptionConfiguration : IEntityTypeConfiguration<CustomFieldOption>
{
    public void Configure(EntityTypeBuilder<CustomFieldOption> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("CustomFieldOption", "Assets");
        builder.HasKey(option => option.Id);

        builder.Property(option => option.OptionValue).HasMaxLength(150).IsRequired();

        builder.HasOne(option => option.Definition)
               .WithMany(definition => definition.Options)
               .HasForeignKey(option => option.CustomFieldDefinitionId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(option => new { option.CustomFieldDefinitionId, option.OptionValue })
               .IsUnique()
               .HasDatabaseName("UX_CustomFieldOption_Value");
    }
}

internal sealed class AssetCustomValueConfiguration : IEntityTypeConfiguration<AssetCustomValue>
{
    public void Configure(EntityTypeBuilder<AssetCustomValue> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetCustomValue", "Assets");

        // Matching soft-delete filter, for the same reason as the other Asset
        // dependents: without it, querying this table returns values belonging
        // to assets that have been deleted.
        builder.HasQueryFilter(value => !value.Asset!.IsDeleted);

        builder.HasKey(value => value.Id);

        builder.Property(value => value.Value).HasMaxLength(1000);
        builder.Property(value => value.ValueNumber).HasColumnType("decimal(18,4)");
        builder.Property(value => value.UpdatedBy).HasMaxLength(100);

        builder.HasOne(value => value.Asset)
               .WithMany()
               .HasForeignKey(value => value.AssetId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(value => value.Definition)
               .WithMany()
               .HasForeignKey(value => value.CustomFieldDefinitionId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(value => value.Option)
               .WithMany()
               .HasForeignKey(value => value.OptionId)
               .OnDelete(DeleteBehavior.Restrict);

        // One value per field per asset. Without it an upsert that raced itself
        // would leave two rows and the form would show whichever came back first.
        builder.HasIndex(value => new { value.AssetId, value.CustomFieldDefinitionId })
               .IsUnique()
               .HasDatabaseName("UX_AssetCustomValue_AssetField");

        // The reporting shape: "every asset whose battery health is under 80".
        builder.HasIndex(value => new { value.CustomFieldDefinitionId, value.ValueNumber })
               .HasDatabaseName("IX_AssetCustomValue_NumericLookup");
    }
}
