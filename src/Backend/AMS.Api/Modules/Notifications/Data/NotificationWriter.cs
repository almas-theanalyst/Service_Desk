using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.Notifications.Domain;

namespace AMS.Api.Modules.Notifications.Data;

/// <summary>Implements the notification write port.</summary>
internal sealed class NotificationWriter(AmsDbContext db, IClock clock) : INotificationWriter
{
    public Task WriteAsync(IReadOnlyCollection<NotificationEntry> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);

        foreach (NotificationEntry entry in entries)
        {
            // A recipient of zero means the caller had no linked user — an
            // employee with no login, for instance. Dropping it is right:
            // there is nobody to tell, and a row addressed to user 0 would sit
            // in the table forever being nobody's.
            if (entry.UserId <= 0 || string.IsNullOrWhiteSpace(entry.Text))
            {
                continue;
            }

            db.Add(new Notification
            {
                UserId = entry.UserId,
                Text = entry.Text,
                DeepLink = entry.DeepLink,
                CreatedOnUtc = clock.UtcNow,
            });
        }

        return Task.CompletedTask;
    }
}
