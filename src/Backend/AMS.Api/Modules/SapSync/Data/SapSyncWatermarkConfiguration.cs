using AMS.Api.Modules.SapSync.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.SapSync.Data;

internal sealed class SapSyncWatermarkConfiguration : IEntityTypeConfiguration<SapSyncWatermark>
{
    public void Configure(EntityTypeBuilder<SapSyncWatermark> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("SapSyncWatermark", "SapSync");
        builder.HasKey(watermark => watermark.Id);

        builder.Property(watermark => watermark.SyncType).HasMaxLength(100).IsRequired();

        // Unique so two overlapping runs cannot each create their own watermark
        // and then leapfrog one another, which reads as records being skipped at
        // random.
        builder.HasIndex(watermark => watermark.SyncType)
               .IsUnique()
               .HasDatabaseName("UX_SapSyncWatermark_Type");
    }
}
