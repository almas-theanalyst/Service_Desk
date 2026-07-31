using AMS.Api.Modules.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AMS.Api.Modules.Notifications.Data;

internal sealed class EmailOutboxConfiguration : IEntityTypeConfiguration<EmailOutbox>
{
    public void Configure(EntityTypeBuilder<EmailOutbox> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("EmailOutbox", "Notifications");
        builder.HasKey(email => email.Id);

        builder.Property(email => email.ToAddress).HasMaxLength(256).IsRequired();
        builder.Property(email => email.Subject).HasMaxLength(300).IsRequired();
        builder.Property(email => email.Body).IsRequired();
        builder.Property(email => email.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(email => email.LastError).HasMaxLength(500);

        // The drain reads exactly this: oldest pending first. Filtered, because
        // the table is mostly sent mail within a week of go-live and scanning it
        // to find the few pending rows gets slower every day.
        builder.HasIndex(email => new { email.Status, email.CreatedOnUtc })
               .HasFilter("[Status] = 'Pending'")
               .HasDatabaseName("IX_EmailOutbox_PendingOldest");
    }
}
