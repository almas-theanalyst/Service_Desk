using AMS.Api.Common.Abstractions;
using AMS.Api.Common.Security;
using AMS.Api.Modules.Identity.Contracts;
using AMS.Api.Modules.Identity.Data;
using AMS.Api.Modules.Identity.Features.ChangePassword;
using AMS.Api.Modules.Identity.Features.ManageRoles;
using AMS.Api.Modules.Identity.Features.ManageUsers;
using AMS.Api.Modules.Identity.Features.Mfa;
using AMS.Api.Modules.Identity.Features.SignIn;

namespace AMS.Api.Modules.Identity;

/// <summary>
/// Logins, roles, capabilities and the second factor.
/// </summary>
/// <remarks>
/// A user holds many roles and reaches many branches, and their effective
/// permissions are resolved from those roles plus per-user overrides at
/// sign-in. Every other module authorises against the resulting capability set
/// and never against a role name — so adding a role, or moving one capability
/// between roles, is configuration rather than a change to any of them.
/// </remarks>
internal sealed class IdentityModule : IModule
{
    public string Name => "Identity";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IModuleSeeder, IdentitySeeder>();

        // Published port: other modules hold employee ids, but a notification
        // has to reach an account, and that mapping belongs here.
        services.AddScoped<IUserDirectory, UserDirectory>();

        services.AddScoped<SignInService>();
        services.AddScoped<MfaService>();
        services.AddSingleton<MfaChallengeIssuer>();

        // Protects the TOTP secret with a keyring persisted outside the
        // database, so a database copy alone is not a second factor.
        services.AddDataProtection();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/identity")
                 .WithTags("Identity")
                 .RequireRateLimiting(SecurityRegistrationExtensions.CredentialRateLimit)
                 .MapSignIn()
                 .MapMfa()
                 .MapRoleAdmin()
                 .MapChangePassword()
                 .MapUserAdmin();
    }
}
