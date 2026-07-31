using AMS.DiscoveryAgent.Collection;
using AMS.DiscoveryAgent.Transport;
using Microsoft.Extensions.Options;

namespace AMS.DiscoveryAgent;

/// <summary>
/// The agent's entry point.
/// </summary>
/// <remarks>
/// One build, two shapes: a Windows Service on a managed machine and a console
/// application when somebody needs to see what it is doing. A separate wrapper
/// would be one more artefact that can end up a different version from the thing
/// it hosts.
/// </remarks>
internal static class AgentProgram
{
    private static async Task Main(string[] args)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

        builder.Services
            .AddOptions<AgentOptions>()
            .Bind(builder.Configuration.GetSection(AgentOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Typed client so the base address and timeout are set once. The
        // timeout is short by design: a hung post must not delay the reading
        // after it.
        builder.Services.AddHttpClient<AmsClient>((provider, http) =>
        {
            AgentOptions options = provider.GetRequiredService<IOptions<AgentOptions>>().Value;

            http.BaseAddress = new Uri(options.ApiBaseUrl, UriKind.Absolute);
            http.Timeout = options.RequestTimeout;
        });

        // The composition root is the one place allowed to name a concrete
        // clock; the ban exists to stop collection and transport code reaching
        // for ambient time, and both of those take it as a dependency.
#pragma warning disable RS0030
        builder.Services.AddSingleton(TimeProvider.System);
#pragma warning restore RS0030
        builder.Services.AddSingleton<PendingSnapshots>();

        builder.Services.AddSingleton<IInventoryCollector, WindowsInventoryCollector>();
        builder.Services.AddSingleton<IHeartbeatCollector, WindowsHeartbeatCollector>();

        builder.Services.AddHostedService<InventoryWorker>();
        builder.Services.AddHostedService<HeartbeatWorker>();

        builder.Services.AddWindowsService(options => options.ServiceName = "AMS Discovery Agent");

        await builder.Build().RunAsync().ConfigureAwait(false);
    }
}
