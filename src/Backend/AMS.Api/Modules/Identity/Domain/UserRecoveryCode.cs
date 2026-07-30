namespace AMS.Api.Modules.Identity.Domain;

/// <summary>
/// A single-use code that stands in for the authenticator app when the phone is
/// lost.
/// </summary>
/// <remarks>
/// Stored hashed, exactly like a password — a recovery code is a credential that
/// bypasses the second factor, so a readable copy in the database is a bypass
/// for anyone who can read the database. Shown to the user once, at generation,
/// and never again.
/// </remarks>
public sealed class UserRecoveryCode
{
    public long Id { get; set; }

    public int UserId { get; set; }

    public User? User { get; set; }

    /// <summary>PBKDF2 hash of the code. The plaintext exists only in the response that generated it.</summary>
    public string CodeHash { get; set; } = string.Empty;

    public DateTime CreatedOnUtc { get; set; }

    /// <summary>Set the moment the code is accepted. A used code is kept, not deleted, so the audit shows it was spent.</summary>
    public DateTime? UsedOnUtc { get; set; }
}
