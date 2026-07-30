using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Identity.Data;

/// <summary>Why a sign-in did not succeed. Distinguished because the responses differ.</summary>
public enum SignInFailure
{
    None = 0,
    UnknownUser,
    WrongPassword,
    Locked,
    Inactive,
}

/// <summary>
/// Outcome of a sign-in attempt.
/// </summary>
/// <param name="Succeeded">True only when an access token was issued. A correct password that still needs a second factor is not a success.</param>
/// <param name="Failure">Why it failed, or <see cref="SignInFailure.None"/>.</param>
/// <param name="Token">The issued access token, when <paramref name="Succeeded"/> is true.</param>
/// <param name="Subject">Roles, branches and capabilities the token was issued for.</param>
/// <param name="MustChangePassword">The account must set a new password before it can be used.</param>
/// <param name="MfaRequired">The password was accepted but a second factor is outstanding.</param>
/// <param name="ChallengeToken">Set when <paramref name="MfaRequired"/> is true — exchanged with a code at the verify endpoint.</param>
public sealed record SignInResult(
    bool Succeeded,
    SignInFailure Failure,
    AccessToken? Token,
    AccessTokenSubject? Subject,
    bool MustChangePassword,
    bool MfaRequired = false,
    string? ChallengeToken = null);

/// <summary>
/// Verifies credentials and resolves everything the token has to carry: every
/// role the user holds, every branch they reach, and the capability set those
/// produce once per-user overrides are applied.
/// </summary>
internal sealed class SignInService(
    AmsDbContext db,
    IPasswordHasher<object> hasher,
    AccessTokenIssuer issuer,
    MfaChallengeIssuer challengeIssuer,
    IClock clock)
{
    /// <summary>Attempts sign-in. Never reveals which half of the credential pair was wrong to the caller.</summary>
    public async Task<SignInResult> SignInAsync(
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        // Split query, not one join. Three collection includes against a single
        // root multiply: a user with 3 roles, 4 branches and 2 overrides returns
        // 24 rows carrying the whole user record — password hash and encrypted
        // MFA secret included — 24 times. EF warns about this at runtime, and
        // sign-in is the one query every single request path begins with.
        User? user = await db.Set<User>()
            .AsSplitQuery()
            .Include(entity => entity.Roles)
            .Include(entity => entity.Branches)
            .Include(entity => entity.CapabilityOverrides)
            .FirstOrDefaultAsync(entity => entity.Username == username, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return Failed(SignInFailure.UnknownUser);
        }

        if (!user.IsActive)
        {
            return Failed(SignInFailure.Inactive);
        }

        // Checked before the hash comparison: a locked account should not be a
        // password oracle that keeps answering while it is locked.
        if (user.IsLocked)
        {
            return Failed(SignInFailure.Locked);
        }

        PasswordVerificationResult verification =
            hasher.VerifyHashedPassword(user, user.PasswordHash, password);

        if (verification == PasswordVerificationResult.Failed)
        {
            user.FailedLoginAttempts++;

            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.IsLocked = true;
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return Failed(SignInFailure.WrongPassword);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, password);
        }

        user.FailedLoginAttempts = 0;

        // The password was right, but if a second factor is outstanding no
        // access token is issued and LastLoginOn is not stamped — the sign-in
        // has not happened yet, and recording it here would make the audit
        // trail claim access that was never granted.
        if (user.MfaEnabled)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new SignInResult(
                Succeeded: false,
                SignInFailure.None,
                Token: null,
                Subject: null,
                user.MustChangePassword,
                MfaRequired: true,
                ChallengeToken: challengeIssuer.Issue(user.Id));
        }

        user.LastLoginOnUtc = clock.UtcNow;

        AccessTokenSubject subject = await BuildSubjectAsync(user, cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new SignInResult(true, SignInFailure.None, issuer.Issue(subject), subject, user.MustChangePassword);
    }

    /// <summary>
    /// Resolves the token subject for a user: role names, branch reach and the
    /// effective capability set.
    /// </summary>
    public async Task<AccessTokenSubject> BuildSubjectAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        int[] roleIds = [.. user.Roles.Select(membership => membership.RoleId)];

        List<Role> roles = await db.Set<Role>()
            .AsNoTracking()
            .Include(role => role.Capabilities)
            .Where(role => roleIds.Contains(role.Id) && role.IsActive)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyCollection<string> capabilities = CapabilityResolver.Resolve(
            roles.Select(role => role.Capabilities.Select(grant => grant.CapabilityName)),
            user.CapabilityOverrides);

        return new AccessTokenSubject(
            user.Id,
            user.Username,
            user.DisplayName,
            [.. roles.Select(role => role.RoleName)],
            capabilities,
            [.. user.Branches.Select(branch => branch.LocationId)],
            user.HasAllBranches,
            user.EmployeeId);
    }

    /// <summary>
    /// Attempts before the account locks. Low enough to stop guessing, high
    /// enough that a mistyped password twice does not need an administrator.
    /// </summary>
    private const int MaxFailedAttempts = 5;

    private static SignInResult Failed(SignInFailure failure) =>
        new(false, failure, null, null, false);
}
