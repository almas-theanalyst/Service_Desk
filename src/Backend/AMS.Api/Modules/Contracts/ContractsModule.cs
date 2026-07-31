using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Contracts.Features.ListContracts;
using AMS.Api.Modules.Contracts.Features.ManageContract;

namespace AMS.Api.Modules.Contracts;

/// <summary>
/// AMC, licence, lease and support agreements, the assets they cover, and the
/// expiry reminders the worker sends.
/// </summary>
/// <remarks>
/// Reminders are logged per contract per threshold so the daily scan is
/// idempotent. A job that runs twice — after a restart, or on two instances —
/// must not email everybody twice; the second copy is what gets the reminder
/// ignored.
/// </remarks>
internal sealed class ContractsModule : IModule
{
    public string Name => "Contracts";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/contracts")
                 .WithTags("Contracts")
                 .MapContracts()
                 .MapContractWrites();
    }
}
