using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Allocations.Features.Acknowledgements;
using AMS.Api.Modules.Allocations.Features.ApproveAllocation;
using AMS.Api.Modules.Allocations.Features.CustomerSites;
using AMS.Api.Modules.Allocations.Features.ListAllocations;
using AMS.Api.Modules.Allocations.Features.ReturnAsset;

namespace AMS.Api.Modules.Allocations;

/// <summary>
/// Issuing assets to people and getting them back: the approval queue, the
/// allocation register, returns, and the signed acknowledgements that go with
/// them.
/// </summary>
/// <remarks>
/// Every state change here also moves the asset row and appends to its
/// timeline, through the Assets module's write port and inside one transaction.
/// The register and the asset can never disagree about who holds what.
/// </remarks>
internal sealed class AllocationsModule : IModule
{
    public string Name => "Allocations";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/allocations")
                 .WithTags("Allocations")
                 .MapListAllocations()
                 .MapApproveAllocation()
                 .MapReturnAsset()
                 .MapAcknowledgements()
                 .MapCustomerSites();
    }
}
