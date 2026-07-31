using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.Notifications.Data;
using AMS.Api.Modules.Notifications.Features.ListNotifications;

namespace AMS.Api.Modules.Notifications;

/// <summary>
/// In-app alerts and the SMTP profiles the worker sends mail through.
/// </summary>
/// <remarks>
/// Mail is never sent inline from a request. An allocation approval must not be
/// slower, or fail, because a mail server is unreachable — the domain action
/// commits and the notification is queued.
/// </remarks>
internal sealed class NotificationsModule : IModule
{
    public string Name => "Notifications";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Published port: other modules raise alerts inside their own
        // transaction, so a notification commits with the thing it is about.
        services.AddScoped<INotificationWriter, NotificationWriter>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/notifications")
                 .WithTags("Notifications")
                 .MapNotifications();
    }
}
