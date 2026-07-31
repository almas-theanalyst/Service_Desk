using System.Threading.RateLimiting;

namespace AMS.Api.Common.Security;

/// <summary>
/// The cross-cutting defences that are not any one module's job: rate limits on
/// the credential endpoints, response headers, and a CORS policy that names the
/// web client rather than allowing anything.
/// </summary>
public static class SecurityRegistrationExtensions
{
    /// <summary>Policy name for the endpoints that accept credentials or one-time codes.</summary>
    public const string CredentialRateLimit = "credentials";

    /// <summary>CORS policy allowing the Angular client's origin only.</summary>
    public const string WebClientCors = "web-client";

    public static IServiceCollection AddAmsSecurity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        string[] allowedOrigins = configuration.GetSection("Ams:AllowedOrigins").Get<string[]>()
                                  ?? ["http://localhost:1500"];

        services.AddCors(cors => cors.AddPolicy(WebClientCors, policy => policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials()));

        int permitLimit = configuration
            .GetSection(Configuration.AmsOptions.SectionName)
            .GetValue<int?>(nameof(Configuration.AmsOptions.CredentialAttemptsPerMinute)) ?? 10;

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Per-IP rather than per-username: limiting by username lets an
            // attacker lock a real user out by guessing at their account, and
            // does nothing about spraying one password across many usernames.
            limiter.AddPolicy(CredentialRateLimit, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
        });

        return services;
    }

    /// <summary>
    /// Adds the response headers that cost nothing and remove whole classes of
    /// attack. The API serves JSON only, so the content-security policy can be
    /// as narrow as "nothing".
    /// </summary>
    public static IApplicationBuilder UseAmsSecurityHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.Use(async (context, next) =>
        {
            IHeaderDictionary headers = context.Response.Headers;

            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            headers["Permissions-Policy"] = "geolocation=(), camera=(), microphone=()";

            await next().ConfigureAwait(false);
        });
    }
}
