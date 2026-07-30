using System.Reflection;
using AMS.Api.Common.Abstractions;

namespace AMS.Api.Common.Modules;

/// <summary>
/// Discovers and wires up <see cref="IModule"/> implementations.
/// Adding a module means adding a folder — this file never changes.
/// </summary>
public static class ModuleRegistrationExtensions
{
    /// <summary>Discovers every module in this assembly and registers its services.</summary>
    public static IServiceCollection AddAmsModules(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        IReadOnlyList<IModule> modules = DiscoverModules();

        foreach (IModule module in modules)
        {
            module.RegisterServices(services, configuration);
        }

        services.AddSingleton(new ModuleRegistry(modules));

        return services;
    }

    /// <summary>Maps the endpoints of every module registered by <see cref="AddAmsModules"/>.</summary>
    public static IEndpointRouteBuilder MapAmsModules(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        ModuleRegistry registry = endpoints.ServiceProvider.GetRequiredService<ModuleRegistry>();

        foreach (IModule module in registry.Modules)
        {
            module.MapEndpoints(endpoints);
        }

        return endpoints;
    }

    /// <summary>
    /// Finds concrete <see cref="IModule"/> types in this assembly.
    /// Ordered by name so registration is deterministic across processes and deployments.
    /// </summary>
    private static IReadOnlyList<IModule> DiscoverModules() =>
        [.. Assembly.GetExecutingAssembly()
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IModule).IsAssignableFrom(type))
            .Select(Activator.CreateInstance)
            .OfType<IModule>()
            .OrderBy(module => module.GetType().FullName, StringComparer.Ordinal)];
}
