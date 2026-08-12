using AMS.Modules.Identity.Features.CreateUser;
using AMS.Modules.Identity.Features.GetUserCapabilities;
using AMS.Modules.Identity.Persistence;
using AMS.Modules.Identity.PublicApi;
using AMS.SharedKernel.Messaging;
using AMS.SharedKernel.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AMS.Modules.Identity;

/// <summary>
/// The module's single registration point. <c>Program.cs</c> is a list of
/// these calls and nothing else (docs/02 §9).
/// </summary>
public static class IdentityModuleExtensions
{
    public static IServiceCollection AddIdentityModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("Ams")
            ?? throw new InvalidOperationException("Connection string 'Ams' is not configured.");

        services.AddDbContext<IdentityDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable(
                "__EFMigrationsHistory", IdentityDbContext.SchemaName)));

        services.AddScoped<IPasswordHasher, Pbkdf2PasswordHasher>();

        services.AddScoped<IRequestHandler<CreateUserCommand, CreateUserResponse>, CreateUserHandler>();
        services.AddScoped<IRequestHandler<GetUserCapabilitiesQuery, GetUserCapabilitiesResponse>, GetUserCapabilitiesHandler>();

        services.AddValidatorsFromAssemblyContaining<CreateUserValidator>(ServiceLifetime.Scoped);

        // Every filtered unique index this module relies on registers the 409
        // it produces. An unregistered index surfaces as a raw SQL Server
        // message, which is not something to show a branch administrator
        // (docs/03 §7).
        services.AddSingleton(new SqlErrorTranslator()
            .Register("UX_User_Username", "User.UsernameTaken",
                "That username is already in use.")
            .Register("UX_User_Employee", "User.EmployeeAlreadyLinked",
                "That employee already has a login.")
            .Register("UX_UserBranch_OnePrimary", "User.OnePrimaryBranch",
                "A user can have only one primary branch."));

        return services;
    }

    /// <summary>
    /// Contributes this module's routes. Discovered by the host at startup;
    /// the host knows the group, the module knows the endpoints (01 §5).
    /// </summary>
    public static IEndpointRouteBuilder MapIdentityModule(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var group = endpoints.MapGroup("/api/v1/identity").RequireAuthorization();

        CreateUserEndpoint.Map(group);
        GetUserCapabilitiesEndpoint.Map(group);

        return endpoints;
    }
}
