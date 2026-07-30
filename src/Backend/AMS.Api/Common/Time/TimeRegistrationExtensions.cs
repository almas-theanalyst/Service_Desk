namespace AMS.Api.Common.Time;

/// <summary>Registers the clock. Singleton — it holds only a resolved time zone.</summary>
public static class TimeRegistrationExtensions
{
    public static IServiceCollection AddAmsTime(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IClock, SystemClock>();

        return services;
    }
}
