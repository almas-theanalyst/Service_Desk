using AMS.Api.Common.Configuration;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Persistence.Auditing;
using AMS.Api.Common.Time;
using AMS.Worker.Jobs;
using Hangfire;
using Hangfire.SqlServer;

namespace AMS.Worker;

/// <summary>
/// The worker's entry point.
/// </summary>
/// <remarks>
/// A named class rather than top-level statements. Both this and AMS.Api would
/// otherwise emit a <c>Program</c> into the global namespace, and a test project
/// referencing both cannot then say which one it means — which is exactly what
/// the integration tests need to do to reach the jobs.
/// </remarks>
internal static class WorkerProgram
{
    private static async Task Main(string[] args)
    {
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

        // The jobs themselves are thin: each resolves a service that lives in the
        // module owning the data and calls it. Putting the logic here instead would
        // mean the worker reaching across every module boundary the API respects, in
        // the one assembly the architecture test does not scan.
        builder.Services.AddScoped<ContractExpiryReminderJob>();
        builder.Services.AddScoped<SapOutboundDrainJob>();
        builder.Services.AddScoped<SapAssetPullJob>();
        builder.Services.AddScoped<DeviceHealthAlertJob>();
        builder.Services.AddScoped<HealthHistoryPurgeJob>();
        builder.Services.AddScoped<EmailOutboxDrainJob>();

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

            manager.AddOrUpdate<SapAssetPullJob>(
                SapAssetPullJob.Id,
                job => job.RunAsync(CancellationToken.None),
                SapAssetPullJob.Cron);

            manager.AddOrUpdate<DeviceHealthAlertJob>(
                DeviceHealthAlertJob.Id,
                job => job.RunAsync(CancellationToken.None),
                DeviceHealthAlertJob.Cron);

            manager.AddOrUpdate<HealthHistoryPurgeJob>(
                HealthHistoryPurgeJob.Id,
                job => job.RunAsync(CancellationToken.None),
                HealthHistoryPurgeJob.Cron);

            manager.AddOrUpdate<EmailOutboxDrainJob>(
                EmailOutboxDrainJob.Id,
                job => job.RunAsync(CancellationToken.None),
                EmailOutboxDrainJob.Cron);
        }

        await host.RunAsync();
    }
}
