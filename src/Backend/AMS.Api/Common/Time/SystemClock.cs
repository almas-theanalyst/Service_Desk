using AMS.Api.Common.Configuration;
using Microsoft.Extensions.Options;

namespace AMS.Api.Common.Time;

/// <summary>
/// The production <see cref="IClock"/>. Resolves the configured IANA time zone
/// once; an unknown id fails here at startup rather than producing quietly wrong
/// dates for the life of the deployment.
/// </summary>
internal sealed class SystemClock : IClock
{
    private readonly TimeZoneInfo _localZone;

    public SystemClock(IOptions<AmsOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _localZone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);
    }

    // RS0030: TimeProvider.System is banned so that no feature reads the clock
    // directly. This class is the one implementation the ban exists to funnel
    // everything through — the ambient provider has to be touched exactly once,
    // and this is the line. Suppressed here and nowhere else.
#pragma warning disable RS0030
    public DateTime UtcNow => TimeProvider.System.GetUtcNow().UtcDateTime;
#pragma warning restore RS0030

    public DateOnly Today => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeFromUtc(UtcNow, _localZone));
}
