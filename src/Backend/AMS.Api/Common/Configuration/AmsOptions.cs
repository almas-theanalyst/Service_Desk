using System.ComponentModel.DataAnnotations;

namespace AMS.Api.Common.Configuration;

/// <summary>
/// Instance-wide settings, bound from the <c>Ams</c> configuration section and
/// validated at startup.
/// </summary>
public sealed class AmsOptions
{
    public const string SectionName = "Ams";

    /// <summary>
    /// IANA time zone the organisation's calendar day is expressed in. Drives
    /// <see cref="Time.IClock.Today"/> — contract expiry countdowns, asset
    /// ageing bands and PV cycle deadlines are all "days", not instants.
    /// </summary>
    [Required]
    public string TimeZone { get; set; } = "Asia/Kolkata";

    /// <summary>
    /// Display name of the deployment, shown in the web client's top bar.
    /// </summary>
    [Required]
    public string BrandName { get; set; } = "AssetTrack";

    /// <summary>
    /// Seeds the development database with the reference data set when the
    /// database is created empty. Never enabled outside Development.
    /// </summary>
    public bool SeedDevelopmentData { get; set; }
}
