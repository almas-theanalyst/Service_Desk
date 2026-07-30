using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Notifications.Domain;

/// <summary>An in-app alert for one user.</summary>
public sealed class Notification
{
    public long Id { get; set; }

    public int UserId { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Client route this alert points at, e.g. <c>/contracts/3</c>.
    /// </summary>
    /// <remarks>
    /// A route, not a URL. The notification outlives any particular host name,
    /// and an absolute link written today is a broken link after the first
    /// domain change.
    /// </remarks>
    public string? DeepLink { get; set; }

    public bool IsRead { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public DateTime? ReadOnUtc { get; set; }
}

/// <summary>An SMTP sender profile. Several may exist; exactly one is the default.</summary>
public sealed class EmailSetting : IAuditable
{
    public int Id { get; set; }

    public string ProfileName { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    public bool UseSsl { get; set; } = true;

    public string FromAddress { get; set; } = string.Empty;

    public string? Username { get; set; }

    /// <summary>Encrypted with a key outside the database. Never returned by any endpoint.</summary>
    public byte[]? SmtpPasswordEncrypted { get; set; }

    public bool IsDefault { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
}
