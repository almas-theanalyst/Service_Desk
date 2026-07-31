using System.Net.Http.Headers;
using System.Text;
using AMS.Api.Modules.SapSync.Contracts;
using Microsoft.Extensions.Options;

namespace AMS.Api.Modules.SapSync.Data;

/// <summary>Wires the SAP client, its credentials and its resilience pipeline.</summary>
internal static class SapRegistrationExtensions
{
    public static IServiceCollection AddSapClient(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<SapOptions>()
                .Bind(configuration.GetSection(SapOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

        services.AddHttpClient<SapClient>((provider, client) =>
                {
                    SapOptions settings = provider.GetRequiredService<IOptions<SapOptions>>().Value;

                    if (!string.IsNullOrWhiteSpace(settings.BaseUrl))
                    {
                        // The trailing slash matters: without it the last path
                        // segment of the base address is replaced rather than
                        // appended to, and every call quietly goes to the wrong
                        // service.
                        client.BaseAddress = new Uri(
                            settings.BaseUrl.EndsWith('/') ? settings.BaseUrl : settings.BaseUrl + "/");
                    }

                    client.Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds);

                    if (!string.IsNullOrWhiteSpace(settings.Username))
                    {
                        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                            "Basic",
                            Convert.ToBase64String(
                                Encoding.UTF8.GetBytes($"{settings.Username}:{settings.Password}")));
                    }

                    client.DefaultRequestHeaders.Accept.Add(
                        new MediaTypeWithQualityHeaderValue("application/json"));
                })
                // The cookie container is what makes CSRF work at all: the token
                // SAP hands back is bound to the session cookie issued with it,
                // and a client that drops the cookie gets a 403 on every post
                // with a token that looks perfectly valid.
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
                {
                    UseCookies = true,
                    CookieContainer = new System.Net.CookieContainer(),
                })
                .AddStandardResilienceHandler();

        services.AddScoped<SapAssetPullService>();
        services.AddScoped<SapTransferDrainService>();

        // Also as their published interfaces, which is how the worker — a
        // different assembly — reaches them without seeing the implementation.
        services.AddScoped<ISapAssetPull>(provider => provider.GetRequiredService<SapAssetPullService>());
        services.AddScoped<ISapTransferDrain>(provider => provider.GetRequiredService<SapTransferDrainService>());

        return services;
    }
}
