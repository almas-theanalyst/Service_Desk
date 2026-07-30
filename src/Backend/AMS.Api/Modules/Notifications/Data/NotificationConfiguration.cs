using AMS.Api.Modules.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Notifications.Data;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Notification", "Notifications");
        builder.HasKey(notification => notification.Id);

        builder.Property(notification => notification.Text).HasMaxLength(500).IsRequired();
        builder.Property(notification => notification.DeepLink).HasMaxLength(200);

        // The badge count runs on every page load, so it gets its own filtered
        // index rather than scanning a table that only ever grows.
        builder.HasIndex(notification => new { notification.UserId, notification.CreatedOnUtc })
               .IsDescending(false, true)
               .HasFilter("[IsRead] = 0")
               .HasDatabaseName("IX_Notification_UserUnread");
    }
}

internal sealed class EmailSettingConfiguration : IEntityTypeConfiguration<EmailSetting>
{
    public void Configure(EntityTypeBuilder<EmailSetting> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("EmailSetting", "Notifications");
        builder.HasKey(setting => setting.Id);

        builder.Property(setting => setting.ProfileName).HasMaxLength(100).IsRequired();
        builder.Property(setting => setting.Host).HasMaxLength(200).IsRequired();
        builder.Property(setting => setting.FromAddress).HasMaxLength(256).IsRequired();
        builder.Property(setting => setting.Username).HasMaxLength(200);
        builder.Property(setting => setting.CreatedBy).HasMaxLength(100);
        builder.Property(setting => setting.ModifiedBy).HasMaxLength(100);

        builder.HasIndex(setting => setting.ProfileName)
               .IsUnique()
               .HasDatabaseName("UX_EmailSetting_Name");

        // Exactly one default. Two makes "which profile sent that" unanswerable
        // and the choice silently arbitrary per process.
        builder.HasIndex(setting => setting.IsDefault)
               .IsUnique()
               .HasFilter("[IsDefault] = 1")
               .HasDatabaseName("UX_EmailSetting_OneDefault");
    }
}
