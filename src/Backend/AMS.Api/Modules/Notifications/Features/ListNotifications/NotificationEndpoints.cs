using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Notifications.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Notifications.Features.ListNotifications;

/// <summary>One alert in the caller's list.</summary>
public sealed record NotificationItem(
    long Id,
    string Text,
    string? DeepLink,
    bool IsRead,
    DateTime CreatedOnUtc);

/// <summary>The topbar badge count.</summary>
public sealed record UnreadCount(int Count);

/// <summary>The caller's own notifications. There is no endpoint for anyone else's.</summary>
internal static class NotificationEndpoints
{
    public static RouteGroupBuilder MapNotifications(this RouteGroupBuilder group)
    {
        group.MapGet("/", ListAsync)
             .RequireAuthorization()
             .WithName("ListNotifications")
             .WithSummary("The signed-in user's notifications.");

        group.MapGet("/unread-count", UnreadCountAsync)
             .RequireAuthorization()
             .WithName("GetUnreadNotificationCount")
             .WithSummary("Badge count for the topbar.");

        group.MapPost("/mark-read", MarkReadAsync)
             .RequireAuthorization()
             .WithName("MarkNotificationsRead")
             .WithSummary("Mark some or all of the caller's notifications read.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<NotificationItem>>> ListAsync(
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken,
        [FromQuery] int take = 50)
    {
        // Always the caller's own id from the token. There is deliberately no
        // userId parameter — an endpoint that accepts one is an endpoint that
        // reads anyone's notifications.
        List<NotificationItem> items = await db.Set<Notification>()
            .AsNoTracking()
            .Where(notification => notification.UserId == caller.UserId)
            .OrderByDescending(notification => notification.CreatedOnUtc)
            .Take(Math.Clamp(take, 1, 200))
            .Select(notification => new NotificationItem(
                notification.Id,
                notification.Text,
                notification.DeepLink,
                notification.IsRead,
                notification.CreatedOnUtc))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<NotificationItem>>(items);
    }

    private static async Task<Ok<UnreadCount>> UnreadCountAsync(
        AmsDbContext db,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        int count = await db.Set<Notification>()
            .AsNoTracking()
            .CountAsync(
                notification => notification.UserId == caller.UserId && !notification.IsRead,
                cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(new UnreadCount(count));
    }

    private static async Task<NoContent> MarkReadAsync(
        [FromBody] long[]? notificationIds,
        AmsDbContext db,
        IUserContext caller,
        IClock clock,
        CancellationToken cancellationToken)
    {
        IQueryable<Notification> query = db.Set<Notification>()
            .Where(notification => notification.UserId == caller.UserId && !notification.IsRead);

        // An empty or absent body means "mark all read" — that is what the
        // screen's one button does, and requiring it to send every id back
        // would break the moment the list is paged.
        if (notificationIds is { Length: > 0 })
        {
            query = query.Where(notification => notificationIds.Contains(notification.Id));
        }

        await query
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(notification => notification.IsRead, true)
                    .SetProperty(notification => notification.ReadOnUtc, clock.UtcNow),
                cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
