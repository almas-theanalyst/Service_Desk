using AMS.Api.Modules.SapSync.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.SapSync.Data;

internal sealed class SapSyncLogConfiguration : IEntityTypeConfiguration<SapSyncLog>
{
    public void Configure(EntityTypeBuilder<SapSyncLog> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("SapSyncLog", "SapSync");
        builder.HasKey(log => log.Id);

        builder.Property(log => log.Direction).HasConversion<string>().HasMaxLength(20);
        builder.Property(log => log.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.Property(log => log.SyncType).HasMaxLength(100).IsRequired();
        builder.Property(log => log.Message).HasMaxLength(2000).IsRequired();
        builder.Property(log => log.SourceReference).HasMaxLength(100);

        // The dashboard opens on failures, so that is the query worth indexing.
        builder.HasIndex(log => new { log.Outcome, log.StartedOnUtc })
               .IsDescending(false, true)
               .HasDatabaseName("IX_SapSyncLog_Failures");

        builder.HasIndex(log => log.StartedOnUtc)
               .IsDescending(true)
               .HasDatabaseName("IX_SapSyncLog_Recent");
    }
}
