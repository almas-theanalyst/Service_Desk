using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.SapSync.Data;
using AMS.Api.Modules.SapSync.Features.ListSyncLogs;
using AMS.Api.Modules.SapSync.Features.RunSync;

namespace AMS.Api.Modules.SapSync;

/// <summary>
/// The audit trail for SAP S/4HANA synchronisation, and the controls for it.
/// </summary>
/// <remarks>
/// Every attempt is logged, successful or not. The failures are the point — an
/// integration that only records what worked cannot answer "why is that asset
/// still not in SAP", which is the only question anybody ever asks about it.
/// <para>
/// Nothing here posts to SAP directly. Retrying re-queues, so a retried record
/// goes through the same drain, batching and circuit breaker as everything else.
/// </para>
/// </remarks>
internal sealed class SapSyncModule : IModule
{
    public string Name => "SapSync";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSapClient(configuration);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/sap")
                 .WithTags("SAP sync")
                 .MapSapSync()
                 .MapRunSync();
    }
}
