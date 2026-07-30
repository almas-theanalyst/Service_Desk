using AMS.Api.Common.Persistence.Auditing;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Common.Persistence;

/// <summary>Registers the context, its interceptors and the acting-identity source.</summary>
public static class PersistenceRegistrationExtensions
{
    public static IServiceCollection AddAmsPersistence(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddHttpContextAccessor();
        services.AddScoped<IAuditIdentity, HttpAuditIdentity>();
        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<AmsDbContext>((provider, builder) =>
        {
            builder.UseSqlServer(
                configuration.GetConnectionString("AssetManagement"),
                sql => sql.EnableRetryOnFailure());

            builder.AddInterceptors(provider.GetRequiredService<AuditSaveChangesInterceptor>());
        });

        return services;
    }
}
