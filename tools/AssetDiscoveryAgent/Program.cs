using AssetDiscoveryAgent.Services;
using AssetDiscoveryAgent.Time;

namespace AssetDiscoveryAgent;

/// <summary>
/// The agent's entry point.
/// </summary>
/// <remarks>
/// A named class rather than top-level statements. Both this and AMS.Api would
/// otherwise emit a <c>Program</c> into the global namespace, and the test
/// project that proves the two halves of discovery meet has to reference both —
/// at which point it cannot say which one it means.
/// </remarks>
internal static class AgentProgram
{
    private static async Task Main(string[] args)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

        // Runs as a console app when launched directly (useful for testing a rollout batch),
        // or as a Windows Service when installed via install.ps1.
        builder.Services.AddWindowsService(options => options.ServiceName = "AssetDiscoveryAgent");

        builder.Services.AddSingleton<IClock, SystemClock>();
        builder.Services.AddSingleton<HardwareCollector>();
        builder.Services.AddSingleton<SoftwareCollector>();
        builder.Services.AddSingleton<MonitoringCollector>();
        builder.Services.AddHttpClient<ApiClient>();
        builder.Services.AddHostedService<Worker>();

        builder.Logging.AddEventLog(settings => settings.SourceName = "AssetDiscoveryAgent");

        using IHost host = builder.Build();
        await host.RunAsync().ConfigureAwait(false);
    }
}
