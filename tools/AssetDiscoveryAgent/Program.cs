using AssetDiscoveryAgent;
using AssetDiscoveryAgent.Services;
using AssetDiscoveryAgent.Time;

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
