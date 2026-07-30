using AMS.Api.Common.Persistence.Abstractions;

namespace AMS.Api.Modules.Identity.Domain;

/// <summary>A login. Optionally linked 1:1 to an employee record.</summary>
public sealed class User : IAuditable, IConcurrencyTracked
{
    public int Id { get; set; }

    public string Username { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>PBKDF2 hash from ASP.NET Core's <c>PasswordHasher</c>. Never a plaintext password, never reversible.</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public string? Email { get; set; }

    /// <summary><c>Organization.Employee.Id</c>. Unique — one login per employee.</summary>
    public int? EmployeeId { get; set; }

    /// <summary>Forces a password change at next sign-in (first login, admin reset).</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>Set after repeated failures. Checked before the password is even compared.</summary>
    public bool IsLocked { get; set; }

    public int FailedLoginAttempts { get; set; }

    public DateTime? LastLoginOnUtc { get; set; }

    /// <summary>
    /// Scopes the user to every branch, present and future. Without it, reach is
    /// exactly the branches in <see cref="Branches"/>.
    /// </summary>
    public bool HasAllBranches { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// True once the user has completed authenticator enrollment. Sign-in then
    /// returns a challenge instead of an access token.
    /// </summary>
    public bool MfaEnabled { get; set; }

    /// <summary>
    /// The TOTP shared secret, encrypted with the data-protection key that lives
    /// outside the database. A secret stored readable is a second password
    /// factor that anyone with a database backup already has.
    /// </summary>
    public byte[]? MfaSecretEncrypted { get; set; }

    public DateTime? MfaEnrolledOnUtc { get; set; }

    /// <summary>
    /// Set when an administrator requires this user to enroll. The client routes
    /// to enrollment and no other screen answers until it is done.
    /// </summary>
    public bool MfaEnrollmentRequired { get; set; }

    public ICollection<UserRecoveryCode> RecoveryCodes { get; } = [];

    public ICollection<UserRole> Roles { get; } = [];

    public ICollection<UserBranch> Branches { get; } = [];

    public ICollection<UserCapabilityOverride> CapabilityOverrides { get; } = [];

    public DateTime CreatedOnUtc { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? ModifiedOnUtc { get; set; }
    public string? ModifiedBy { get; set; }
    public byte[]? RowVersion { get; set; }
}
