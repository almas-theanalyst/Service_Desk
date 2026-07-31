using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Reporting.Data;
using AMS.Api.Modules.Reporting.Features.GetReports;

namespace AMS.Api.Modules.Reporting;

/// <summary>
/// The read side: the dashboard and the exception reports.
/// </summary>
/// <remarks>
/// The only module with no tables of its own and no writes at all. It is also
/// the only one that legitimately spans every other module — a dashboard that
/// cannot count assets, requests and contracts together is not a dashboard — so
/// it reads with Dapper over SQL rather than through a dozen ports, and holds no
/// domain logic to justify the coupling with.
/// </remarks>
internal sealed class ReportingModule : IModule
{
    public string Name => "Reporting";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ReportQueries>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/reports")
                 .WithTags("Reports")
                 .MapReports();
    }
}
