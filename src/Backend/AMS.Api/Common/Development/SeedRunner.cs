using AMS.Api.Common.Abstractions;
using AMS.Api.Common.Configuration;
using AMS.Api.Common.Persistence;
using Microsoft.Extensions.Options;

namespace AMS.Api.Common.Development;

/// <summary>
/// Runs every module's seeder, in dependency order.
/// </summary>
/// <remarks>
/// Knows about <see cref="IModuleSeeder"/> and nothing else — it never names a
/// module, which is what keeps <c>Common</c> free of dependencies on the modules
/// it serves.
/// </remarks>
public static class SeedRunner
{
    public static async Task RunAsync(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();

        AmsDbContext db = scope.ServiceProvider.GetRequiredService<AmsDbContext>();
        AmsOptions options = scope.ServiceProvider.GetRequiredService<IOptions<AmsOptions>>().Value;

        bool includeSampleData = options.SeedDevelopmentData && app.Environment.IsDevelopment();

        IEnumerable<IModuleSeeder> seeders = scope.ServiceProvider
            .GetServices<IModuleSeeder>()
            .OrderBy(seeder => seeder.Order);

        foreach (IModuleSeeder seeder in seeders)
        {
            // Sequentially, not in parallel: the order exists because foreign
            // keys do, and a seeder that runs before the rows it points at
            // fails in a way that looks like a bug in the schema.
            await seeder.SeedAsync(db, includeSampleData, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
