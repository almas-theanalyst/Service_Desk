using AMS.Api.Common.Persistence;

namespace AMS.Api.Common.Health;

/// <summary>
/// Liveness and readiness. <c>/health/live</c> answers "is the process up",
/// <c>/health/ready</c> answers "can it reach the database" — a load balancer
/// that cannot tell those apart will happily route traffic to an instance whose
/// database is gone.
/// </summary>
public static class HealthRegistrationExtensions
{
    public static IServiceCollection AddAmsHealthChecks(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHealthChecks()
                .AddDbContextCheck<AmsDbContext>("database", tags: ["ready"]);

        return services;
    }

    public static IEndpointRouteBuilder MapAmsHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapHealthChecks("/health/live", new()
        {
            Predicate = _ => false,
        });

        endpoints.MapHealthChecks("/health/ready", new()
        {
            Predicate = check => check.Tags.Contains("ready"),
        });

        return endpoints;
    }
}
