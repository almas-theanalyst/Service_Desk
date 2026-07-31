using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Transfers.Contracts;
using AMS.Api.Modules.Transfers.Data;
using AMS.Api.Modules.Transfers.Features.CompleteTransfer;

namespace AMS.Api.Modules.Transfers;

/// <summary>
/// Employee, department, branch and cost-centre transfers, with the approval
/// step in front of each.
/// </summary>
/// <remarks>
/// Completing a transfer queues it for SAP rather than pushing inline. SAP being
/// unreachable must never fail a transfer that has already happened on the shop
/// floor; the worker drains the queue and retries what failed.
/// </remarks>
internal sealed class TransfersModule : IModule
{
    public string Name => "Transfers";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Published port: the SAP module reports on this queue and can requeue a
        // failure, but the transfer row stays this module's to own.
        services.AddScoped<ISapOutbox, SapOutbox>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/transfers")
                 .WithTags("Transfers")
                 .MapTransfers();
    }
}
