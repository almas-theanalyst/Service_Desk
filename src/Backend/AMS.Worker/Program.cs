using AMS.Api.Common.Configuration;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Persistence.Auditing;
using AMS.Api.Common.Time;
using AMS.Worker.Jobs;
using Hangfire;
using Hangfire.SqlServer;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services
    .AddOptions<AmsOptions>()
    .Bind(builder.Configuration.GetSection(AmsOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddAmsTime();
builder.Services.AddAmsPersistence(builder.Configuration);

// The worker has no request and no signed-in principal, so its writes are
// stamped as the job rather than as whoever last used the API. Replaces the
// HTTP-bound identity that AddAmsPersistence installs.
builder.Services.AddScoped<IAuditIdentity>(_ => new BackgroundAuditIdentity("worker"));

builder.Services.AddScoped<ContractExpiryReminderJob>();
builder.Services.AddScoped<SapOutboundDrainJob>();

builder.Services.AddHangfire(configuration => configuration
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(
        builder.Configuration.GetConnectionString("AssetManagement"),
        new SqlServerStorageOptions
        {
            // Job state lives in the AssetManagement database rather than a
            // separate Redis instance — one thing to back up, one thing to
            // restore, and these jobs are far too low-volume for SQL Server
            // storage to be the bottleneck.
            PrepareSchemaIfNecessary = true,
            QueuePollInterval = TimeSpan.FromSeconds(15),
        }));

builder.Services.AddHangfireServer();

// Runs as a Windows Service in production and as a console app in development,
// from the same build. A separate service wrapper would be one more artefact
// that can end up a different version from the thing it hosts.
builder.Services.AddWindowsService(options => options.ServiceName = "AMS Worker");

IHost host = builder.Build();

using (IServiceScope scope = host.Services.CreateScope())
{
    IRecurringJobManager manager = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();

    // Registered explicitly rather than discovered by reflection: Hangfire
    // schedules jobs from an expression tree, and building one from a runtime
    // Type costs more clarity than the two lines it saves. AddOrUpdate, not
    // AddIfNotExists — a cron expression changed in code should take effect on
    // deploy rather than silently keeping whatever was registered the first
    // time this worker ever ran.
    manager.AddOrUpdate<ContractExpiryReminderJob>(
        ContractExpiryReminderJob.Id,
        job => job.RunAsync(CancellationToken.None),
        ContractExpiryReminderJob.Cron);

    manager.AddOrUpdate<SapOutboundDrainJob>(
        SapOutboundDrainJob.Id,
        job => job.RunAsync(CancellationToken.None),
        SapOutboundDrainJob.Cron);
}

await host.RunAsync();
