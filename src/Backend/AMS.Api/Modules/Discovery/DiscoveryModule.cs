using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Discovery.Contracts;
using AMS.Api.Modules.Discovery.Data;
using AMS.Api.Modules.Discovery.Features.AgentIntake;
using AMS.Api.Modules.Discovery.Features.ListDevices;
using AMS.Api.Modules.Discovery.Features.ReviewDevices;
using AMS.Api.Modules.Discovery.Features.SoftwareCatalogue;

namespace AMS.Api.Modules.Discovery;

/// <summary>
/// What the machines report about themselves: hardware and software inventory,
/// live health, and the queue of devices that matched no asset.
/// </summary>
/// <remarks>
/// The only module whose callers are not people. Agents authenticate with a
/// revocable per-batch API key rather than a JWT — they run unattended as
/// LocalSystem across hundreds of machines with no user to sign in as.
/// <para>
/// Everything here is advisory. It updates specification and health and never
/// touches ownership, status or anything financial, and it never creates an
/// asset.
/// </para>
/// </remarks>
internal sealed class DiscoveryModule : IModule
{
    public string Name => "Discovery";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<AgentApiKeyAuthenticator>();
        services.AddScoped<DeviceHealthAlertService>();
        services.AddScoped<HealthHistoryPurgeService>();
        services.AddScoped<IDeviceHealthAlerting>(
            provider => provider.GetRequiredService<DeviceHealthAlertService>());
        services.AddScoped<IHealthHistoryPurge>(
            provider => provider.GetRequiredService<HealthHistoryPurgeService>());
        services.AddScoped<AgentApiKeyFilter>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        // Two separate groups because they authenticate differently: the agent
        // routes carry an API key and no user, the device screens carry a JWT
        // and no agent. Mixing them under one prefix would make it easy to add
        // an endpoint under the wrong guard.
        endpoints.MapGroup("/api/agent")
                 .WithTags("Discovery agent")
                 .MapAgentIntake();

        endpoints.MapGroup("/api/devices")
                 .WithTags("Devices")
                 .MapDevices()
                 .MapReviewDevices();

        endpoints.MapGroup("/api/software-catalog")
                 .WithTags("Software catalogue")
                 .MapSoftwareCatalog();
    }
}
