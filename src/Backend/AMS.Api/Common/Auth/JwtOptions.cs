using System.ComponentModel.DataAnnotations;

namespace AMS.Api.Common.Auth;

/// <summary>Bearer-token settings, bound from <c>Ams:Jwt</c> and validated at startup.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Ams:Jwt";

    [Required]
    public string Issuer { get; set; } = "ams";

    [Required]
    public string Audience { get; set; } = "ams-web";

    /// <summary>
    /// Signing key. Development supplies one from user-secrets; every other
    /// environment must supply its own or startup fails — a default signing key
    /// that ships in source is the same as no authentication at all.
    /// </summary>
    [Required]
    [MinLength(32, ErrorMessage = "Ams:Jwt:SigningKey must be at least 32 characters.")]
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>How long an issued access token stays valid.</summary>
    [Range(5, 720)]
    public int LifetimeMinutes { get; set; } = 480;
}
