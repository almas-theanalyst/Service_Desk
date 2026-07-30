using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace AMS.Api.Common.Auth;

/// <summary>Bearer authentication plus capability-based authorization.</summary>
public static class AuthRegistrationExtensions
{
    public static IServiceCollection AddAmsAuth(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<JwtOptions>()
                .Bind(configuration.GetSection(JwtOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

        JwtOptions jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(bearer =>
                {
                    bearer.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = jwt.Issuer,
                        ValidAudience = jwt.Audience,
                        IssuerSigningKey = new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes(
                                string.IsNullOrEmpty(jwt.SigningKey)
                                    ? new string('0', 32)
                                    : jwt.SigningKey)),
                        // No leeway. A token that expired is expired; the default
                        // five-minute skew quietly extends every session.
                        ClockSkew = TimeSpan.Zero,
                    };
                });

        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, CapabilityPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, CapabilityHandler>();
        services.AddSingleton<AccessTokenIssuer>();
        services.AddHttpContextAccessor();
        services.AddScoped<IUserContext, HttpUserContext>();

        // Schema v2 owns Users/Roles, so only the hasher is taken from Identity —
        // not the user store, not the sign-in manager.
        services.AddSingleton<IPasswordHasher<object>, PasswordHasher<object>>();

        return services;
    }
}
