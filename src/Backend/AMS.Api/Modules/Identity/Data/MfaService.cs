using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AMS.Api.Common.Configuration;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AMS.Api.Modules.Identity.Data;

/// <summary>What an enrollment attempt hands back for the user to scan.</summary>
public sealed record MfaEnrollment(string Secret, string ProvisioningUri);

/// <summary>Enrollment, verification and recovery for the second factor.</summary>
internal sealed class MfaService(
    AmsDbContext db,
    IDataProtectionProvider protectionProvider,
    IPasswordHasher<object> hasher,
    IOptions<AmsOptions> options,
    IClock clock)
{
    /// <summary>
    /// Purpose string for the data-protection key. Scoping it means a ciphertext
    /// from elsewhere in the application cannot be replayed as an MFA secret.
    /// </summary>
    private const string ProtectorPurpose = "AMS.Identity.MfaSecret";

    /// <summary>How many recovery codes a user gets. Enough to survive a lost phone more than once.</summary>
    private const int RecoveryCodeCount = 10;

    private readonly IDataProtector _protector = protectionProvider.CreateProtector(ProtectorPurpose);

    /// <summary>
    /// Starts enrollment: generates a secret and returns it with the
    /// <c>otpauth://</c> URI. The secret is stored but MFA stays off until
    /// <see cref="ConfirmAsync"/> proves the user can produce a code from it —
    /// enabling on generation locks out anyone whose scan silently failed.
    /// </summary>
    public async Task<MfaEnrollment> BeginEnrollmentAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        string secret = TotpService.GenerateSecret();

        user.MfaSecretEncrypted = _protector.Protect(Encoding.UTF8.GetBytes(secret));
        user.MfaEnabled = false;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new MfaEnrollment(
            secret,
            TotpService.BuildProvisioningUri(secret, user.Username, options.Value.BrandName));
    }

    /// <summary>
    /// Completes enrollment if the code matches, and returns the recovery codes —
    /// the only time their plaintext exists.
    /// </summary>
    public async Task<IReadOnlyCollection<string>?> ConfirmAsync(
        User user,
        string code,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (user.MfaSecretEncrypted is null || !VerifyTotp(user, code))
        {
            return null;
        }

        user.MfaEnabled = true;
        user.MfaEnrolledOnUtc = clock.UtcNow;
        user.MfaEnrollmentRequired = false;

        IReadOnlyCollection<string> codes = await ReplaceRecoveryCodesAsync(user, cancellationToken)
            .ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return codes;
    }

    /// <summary>
    /// Accepts either a current authenticator code or an unused recovery code.
    /// A recovery code is consumed on use.
    /// </summary>
    public async Task<bool> VerifyAsync(User user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (VerifyTotp(user, code))
        {
            return true;
        }

        return await TryConsumeRecoveryCodeAsync(user, code, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Issues a fresh set of recovery codes, invalidating any that remain.</summary>
    public async Task<IReadOnlyCollection<string>> ReplaceRecoveryCodesAsync(
        User user,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        await db.Set<UserRecoveryCode>()
            .Where(existing => existing.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        List<string> plaintext = [];

        for (int index = 0; index < RecoveryCodeCount; index++)
        {
            string code = GenerateRecoveryCode();
            plaintext.Add(code);

            db.Add(new UserRecoveryCode
            {
                UserId = user.Id,
                CodeHash = hasher.HashPassword(user, code),
                CreatedOnUtc = clock.UtcNow,
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return plaintext;
    }

    /// <summary>Turns MFA off and discards the secret and every recovery code.</summary>
    public async Task DisableAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        user.MfaEnabled = false;
        user.MfaSecretEncrypted = null;
        user.MfaEnrolledOnUtc = null;

        await db.Set<UserRecoveryCode>()
            .Where(code => code.UserId == user.Id)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private bool VerifyTotp(User user, string code)
    {
        if (user.MfaSecretEncrypted is null)
        {
            return false;
        }

        string secret = Encoding.UTF8.GetString(_protector.Unprotect(user.MfaSecretEncrypted));

        return TotpService.Verify(secret, code, clock.UtcNow);
    }

    private async Task<bool> TryConsumeRecoveryCodeAsync(
        User user,
        string code,
        CancellationToken cancellationToken)
    {
        List<UserRecoveryCode> unused = await db.Set<UserRecoveryCode>()
            .Where(entry => entry.UserId == user.Id && entry.UsedOnUtc == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Codes are hashed, so the match is by verification rather than lookup —
        // every unused code has to be tried.
        foreach (UserRecoveryCode candidate in unused)
        {
            if (hasher.VerifyHashedPassword(user, candidate.CodeHash, code) == PasswordVerificationResult.Failed)
            {
                continue;
            }

            candidate.UsedOnUtc = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }

        return false;
    }

    /// <summary>
    /// Ten hex characters in two groups. Enough entropy to be unguessable,
    /// short enough to read off a printed sheet without transcription errors.
    /// </summary>
    private static string GenerateRecoveryCode()
    {
        string raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToUpperInvariant();

        return string.Create(CultureInfo.InvariantCulture, $"{raw[..5]}-{raw[5..]}");
    }
}
