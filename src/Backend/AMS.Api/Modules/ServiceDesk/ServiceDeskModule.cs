using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.ServiceDesk.Data;
using AMS.Api.Modules.ServiceDesk.Features.ListCategories;
using AMS.Api.Modules.ServiceDesk.Features.ListRequests;
using AMS.Api.Modules.ServiceDesk.Features.TransitionRequest;

namespace AMS.Api.Modules.ServiceDesk;

/// <summary>
/// One pipeline for support tickets, asset issues and new-service requests.
/// </summary>
/// <remarks>
/// Unified because the queue, assignment, SLA clock, status machine and history
/// are identical across all three kinds. Three tables would mean three copies of
/// the same workflow drifting apart, and "what is open" needing three queries.
/// </remarks>
internal sealed class ServiceDeskModule : IModule
{
    public string Name => "ServiceDesk";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IModuleSeeder, ServiceDeskSeeder>();

        services.AddScoped<RequestNumberGenerator>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/requests")
                 .WithTags("Service desk")
                 .MapServiceRequests()
                 .MapRequestCategories()
                 .MapTransitions();
    }
}
