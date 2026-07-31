using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Organization.Contracts;
using AMS.Api.Modules.Organization.Data;
using AMS.Api.Modules.Organization.Features.AppAccess;
using AMS.Api.Modules.Organization.Features.ListMasterData;
using AMS.Api.Modules.Organization.Features.ManageEmployees;
using AMS.Api.Modules.Organization.Features.ManageMasterData;

namespace AMS.Api.Modules.Organization;

/// <summary>
/// Branches, departments, vendors, employees and application access — the
/// master data every other module's foreign keys point at.
/// </summary>
internal sealed class OrganizationModule : IModule
{
    public string Name => "Organization";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IModuleSeeder, OrganizationSeeder>();

        // Published ports. Other modules hold LocationId and EmployeeId but may
        // not join to these tables, so the names they display come through here.
        services.AddScoped<ILocationLookup, LocationLookup>();
        services.AddScoped<IDepartmentLookup, DepartmentLookup>();
        services.AddScoped<IEmployeeLookup, EmployeeLookup>();
        services.AddScoped<IVendorLookup, VendorLookup>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/organization")
                 .WithTags("Organization")
                 .MapMasterData()
                 .MapMasterDataWrites()
                 .MapEmployeeWrites()
                 .MapAppAccess();
    }
}
