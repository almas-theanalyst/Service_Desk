using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.Notifications.Data;
using AMS.Api.Modules.Notifications.Features.EmailSettings;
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
        services.AddScoped<IEmailDispatcher, EmailDispatcher>();

        // The sender is an interface so the drain can be tested without an SMTP
        // server standing behind it. Everything above it is ordinary code; only
        // this last hop needs a real socket.
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddScoped<EmailOutboxDrainService>();
        services.AddScoped<IEmailOutboxDrain>(
            provider => provider.GetRequiredService<EmailOutboxDrainService>());
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/notifications")
                 .WithTags("Notifications")
                 .MapNotifications();

        // A separate group: configuring where mail goes out from is an
        // administrator's settings screen, not part of anybody's alert list.
        endpoints.MapGroup("/api/settings")
                 .WithTags("Settings")
                 .MapEmailSettings();
    }
}
