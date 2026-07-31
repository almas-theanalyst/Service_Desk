using AMS.Api.Modules.Discovery.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Discovery.Data;

internal sealed class AssetHealthConfiguration : IEntityTypeConfiguration<AssetHealth>
{
    public void Configure(EntityTypeBuilder<AssetHealth> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetHealth", "Discovery");

        // Keyed on the asset: one current reading per machine, overwritten in place.
        builder.HasKey(health => health.AssetId);

        // The key is supplied, never generated. EF assumes an int primary key is
        // an identity column unless a relationship tells it otherwise — and this
        // module may not declare one to Assets.Domain, so nothing tells it. The
        // result was SQL rejecting every heartbeat with "cannot insert explicit
        // value for identity column", which is the module boundary and an EF
        // convention interacting in a way neither one is wrong about.
        builder.Property(health => health.AssetId).ValueGeneratedNever();

        builder.Property(health => health.Hostname).HasMaxLength(100).IsRequired();
        builder.Property(health => health.LoggedInUser).HasMaxLength(150);

        builder.Property(health => health.CpuPercent).HasColumnType("decimal(5,2)");
        builder.Property(health => health.MemoryPercent).HasColumnType("decimal(5,2)");
        builder.Property(health => health.SystemDrivePercent).HasColumnType("decimal(5,2)");
        builder.Property(health => health.BatteryHealthPercent).HasColumnType("decimal(5,2)");

        // Drives the stale-agent report, which is the missing-asset early warning.
        builder.HasIndex(health => health.LastSeenOnUtc)
               .HasDatabaseName("IX_AssetHealth_LastSeen");
    }
}

internal sealed class AssetHealthHistoryConfiguration : IEntityTypeConfiguration<AssetHealthHistory>
{
    public void Configure(EntityTypeBuilder<AssetHealthHistory> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetHealthHistory", "Discovery");
        builder.HasKey(sample => sample.Id);

        builder.Property(sample => sample.CpuPercent).HasColumnType("decimal(5,2)");
        builder.Property(sample => sample.MemoryPercent).HasColumnType("decimal(5,2)");
        builder.Property(sample => sample.SystemDrivePercent).HasColumnType("decimal(5,2)");

        // Leading with the timestamp because the purge job deletes by age across
        // all assets, and that is the query that touches the most rows.
        builder.HasIndex(sample => sample.CapturedOnUtc)
               .HasDatabaseName("IX_AssetHealthHistory_Captured");

        builder.HasIndex(sample => new { sample.AssetId, sample.CapturedOnUtc })
               .HasDatabaseName("IX_AssetHealthHistory_AssetTrend");
    }
}

internal sealed class AssetInstalledSoftwareConfiguration : IEntityTypeConfiguration<AssetInstalledSoftware>
{
    public void Configure(EntityTypeBuilder<AssetInstalledSoftware> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AssetInstalledSoftware", "Discovery");
        builder.HasKey(software => software.Id);

        builder.Property(software => software.SoftwareName).HasMaxLength(300).IsRequired();
        builder.Property(software => software.Version).HasMaxLength(80);
        builder.Property(software => software.Publisher).HasMaxLength(200);

        // The agent upserts on this triple every day, so it has to be a seek.
        builder.HasIndex(software => new { software.AssetId, software.SoftwareName, software.Version })
               .IsUnique()
               .HasDatabaseName("UX_AssetInstalledSoftware_Install");

        builder.HasIndex(software => software.SoftwareName)
               .HasDatabaseName("IX_AssetInstalledSoftware_Name");
    }
}

internal sealed class SoftwareCatalogConfiguration : IEntityTypeConfiguration<SoftwareCatalog>
{
    public void Configure(EntityTypeBuilder<SoftwareCatalog> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("SoftwareCatalog", "Discovery");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.SoftwareName).HasMaxLength(300).IsRequired();
        builder.Property(entry => entry.Publisher).HasMaxLength(200);

        builder.HasIndex(entry => entry.SoftwareName)
               .IsUnique()
               .HasDatabaseName("UX_SoftwareCatalog_Name");
    }
}

internal sealed class DiscoveredDeviceConfiguration : IEntityTypeConfiguration<DiscoveredDevice>
{
    public void Configure(EntityTypeBuilder<DiscoveredDevice> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("DiscoveredDevice", "Discovery");
        builder.HasKey(device => device.Id);

        builder.Property(device => device.Hostname).HasMaxLength(100).IsRequired();
        builder.Property(device => device.SerialNumber).HasMaxLength(100);
        builder.Property(device => device.Manufacturer).HasMaxLength(150);
        builder.Property(device => device.Model).HasMaxLength(150);
        builder.Property(device => device.OperatingSystem).HasMaxLength(150);
        builder.Property(device => device.MacAddress).HasMaxLength(50);
        builder.Property(device => device.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(device => device.CreatedBy).HasMaxLength(100);
        builder.Property(device => device.ModifiedBy).HasMaxLength(100);

        // The raw payload is genuinely long, and it is the one column here that
        // justifies nvarchar(max) — it exists so a reviewer can see exactly what
        // the agent sent, truncation included would defeat that.
        builder.Property(device => device.RawPayloadJson).HasColumnType("nvarchar(max)");

        // One row per machine, keyed on what the agent can actually report. The
        // same unmatched laptop reporting daily must update its row rather than
        // fill the review queue with copies of itself.
        builder.HasIndex(device => new { device.Hostname, device.SerialNumber })
               .IsUnique()
               .HasDatabaseName("UX_DiscoveredDevice_Machine");

        builder.HasIndex(device => device.Status)
               .HasDatabaseName("IX_DiscoveredDevice_Status");
    }
}

internal sealed class AgentApiKeyConfiguration : IEntityTypeConfiguration<AgentApiKey>
{
    public void Configure(EntityTypeBuilder<AgentApiKey> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AgentApiKey", "Discovery");
        builder.HasKey(key => key.Id);

        builder.Property(key => key.KeyName).HasMaxLength(100).IsRequired();
        builder.Property(key => key.KeyPrefix).HasMaxLength(12).IsRequired();
        builder.Property(key => key.KeyHash).HasMaxLength(500).IsRequired();
        builder.Property(key => key.CreatedBy).HasMaxLength(100);
        builder.Property(key => key.ModifiedBy).HasMaxLength(100);

        // Every agent request looks a key up by prefix before verifying the hash,
        // so the prefix has to be selective.
        builder.HasIndex(key => key.KeyPrefix)
               .HasDatabaseName("IX_AgentApiKey_Prefix");
    }
}
