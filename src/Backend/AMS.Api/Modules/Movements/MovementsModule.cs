using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Movements.Features.CreateMovement;
using AMS.Api.Modules.Movements.Features.ListMovements;

namespace AMS.Api.Modules.Movements;

/// <summary>
/// Physical shipment of assets between branches, and handover to the head
/// office.
/// </summary>
/// <remarks>
/// An asset in transit belongs to neither branch until it is received. Nothing
/// here changes the asset's branch on despatch — only on arrival.
/// </remarks>
internal sealed class MovementsModule : IModule
{
    public string Name => "Movements";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/movements")
                 .WithTags("Movements")
                 .MapMovements()
                 .MapCreateMovement();
    }
}
