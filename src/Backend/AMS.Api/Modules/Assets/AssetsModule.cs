using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Data;
using AMS.Api.Modules.Assets.Features.ListAssets;
using AMS.Api.Modules.Assets.Features.ManageCustomFields;

namespace AMS.Api.Modules.Assets;

/// <summary>
/// The asset registry: the row every other module's foreign keys point at,
/// its 1:1 specification tables, and the append-only event timeline.
/// </summary>
internal sealed class AssetsModule : IModule
{
    public string Name => "Assets";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IModuleSeeder, AssetsSeeder>();

        // Published ports. Other modules read asset descriptors and change asset
        // state through these, never through a join into Assets.Domain.
        services.AddScoped<IAssetHoldingReads, AssetHoldingReads>();
        services.AddScoped<IAssetDescriptorReads, AssetDescriptorReads>();
        services.AddScoped<IAssetStateWrites, AssetStateWrites>();
        services.AddScoped<IAssetInventoryWrites, AssetInventoryWrites>();
        services.AddScoped<IAssetCustomValueWrites, AssetCustomValueWrites>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/assets")
                 .WithTags("Assets")
                 .MapListAssets()
                 .MapCustomFields();
    }
}
