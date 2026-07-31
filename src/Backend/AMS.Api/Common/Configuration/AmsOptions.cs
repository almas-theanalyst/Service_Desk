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

    /// <summary>
    /// Root directory for uploaded files — verification photos, return-condition
    /// images, contract documents, request attachments.
    /// </summary>
    /// <remarks>
    /// Files live on disk and the database holds only the path. A verification
    /// photo is a few hundred kilobytes and there is one per asset per cycle;
    /// putting those in the database turns every backup into a multi-gigabyte
    /// operation to protect bytes that a file share already protects.
    /// </remarks>
    [Required]
    public string FileStorageRoot { get; set; } = "App_Data/uploads";

    /// <summary>
    /// Sign-in and MFA attempts allowed per minute, per client address.
    /// </summary>
    /// <remarks>
    /// Configurable rather than a constant because the right number differs by
    /// deployment: a site behind a NAT gateway presents hundreds of users from
    /// one address, and a limit tuned for direct connections locks all of them
    /// out. The default suits a direct-connection deployment.
    /// </remarks>
    [Range(1, 10_000)]
    public int CredentialAttemptsPerMinute { get; set; } = 10;
}
