using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Security;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Identity.Data;
using AMS.Api.Modules.Identity.Domain;
using AMS.Api.Modules.Identity.Features.SignIn;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Identity.Features.Mfa;

/// <summary>The challenge token from sign-in, plus the code the user typed.</summary>
public sealed record MfaVerifyRequest(string ChallengeToken, string Code);

/// <summary>Secret and QR payload for the authenticator app.</summary>
public sealed record MfaEnrollmentResponse(string Secret, string ProvisioningUri);

/// <summary>Code confirming the user can produce one from the new secret.</summary>
public sealed record MfaConfirmRequest(string Code);

/// <summary>Recovery codes. Shown once — after this response their plaintext is gone.</summary>
public sealed record RecoveryCodesResponse(IReadOnlyCollection<string> Codes);

/// <summary>Second-factor enrollment and verification.</summary>
internal static class MfaEndpoints
{
    public static RouteGroupBuilder MapMfa(this RouteGroupBuilder group)
    {
        group.MapPost("/mfa/verify", VerifyAsync)
             .AllowAnonymous()
             .RequireRateLimiting(SecurityRegistrationExtensions.CredentialRateLimit)
             .WithName("VerifyMfa")
             .WithSummary("Exchange an MFA challenge and code for an access token.");

        group.MapPost("/mfa/enroll", EnrollAsync)
             .RequireAuthorization()
             .WithName("EnrollMfa")
             .WithSummary("Begin authenticator enrollment for the signed-in user.");

        group.MapPost("/mfa/confirm", ConfirmAsync)
             .RequireAuthorization()
             .WithName("ConfirmMfa")
             .WithSummary("Confirm enrollment and receive recovery codes.");

        group.MapPost("/mfa/recovery-codes", RegenerateAsync)
             .RequireAuthorization()
             .WithName("RegenerateRecoveryCodes")
             .WithSummary("Replace the signed-in user's recovery codes.");

        group.MapDelete("/mfa", DisableAsync)
             .RequireAuthorization()
             .WithName("DisableMfa")
             .WithSummary("Turn off the second factor for the signed-in user.");

        return group;
    }

    private static async Task<Results<Ok<SignInResponse>, ProblemHttpResult>> VerifyAsync(
        [FromBody] MfaVerifyRequest request,
        MfaChallengeIssuer challengeIssuer,
        MfaService mfa,
        SignInService signIn,
        AccessTokenIssuer tokens,
        AmsDbContext db,
        IClock clock,
        CancellationToken cancellationToken)
    {
        int? userId = challengeIssuer.ReadUserId(request.ChallengeToken);

        if (userId is null)
        {
            return TypedResults.Problem(
                "This sign-in attempt has expired. Sign in again.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        // Split query for the same reason as sign-in: three collection includes
        // against one root multiply into a result set that repeats the whole
        // user row, secrets and all, once per combination.
        User? user = await db.Set<User>()
            .AsSplitQuery()
            .Include(entity => entity.Roles)
            .Include(entity => entity.Branches)
            .Include(entity => entity.CapabilityOverrides)
            .FirstOrDefaultAsync(entity => entity.Id == userId.Value, cancellationToken)
            .ConfigureAwait(false);

        if (user is null || !user.IsActive || user.IsLocked)
        {
            return TypedResults.Problem(
                "This account can no longer sign in.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        if (!await mfa.VerifyAsync(user, request.Code, cancellationToken).ConfigureAwait(false))
        {
            return TypedResults.Problem(
                "That code is not valid.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        user.LastLoginOnUtc = clock.UtcNow;

        AccessTokenSubject subject = await signIn.BuildSubjectAsync(user, cancellationToken).ConfigureAwait(false);
        AccessToken token = tokens.Issue(subject);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new SignInResponse(
            token.Token,
            token.ExpiresOnUtc,
            subject.UserId,
            subject.DisplayName,
            subject.Roles,
            subject.Capabilities,
            subject.BranchIds,
            subject.HasAllBranches,
            user.MustChangePassword));
    }

    private static async Task<Results<Ok<MfaEnrollmentResponse>, ProblemHttpResult>> EnrollAsync(
        IUserContext caller,
        MfaService mfa,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        User? user = await LoadCallerAsync(caller, db, cancellationToken).ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("Signed-in user not found.", statusCode: StatusCodes.Status404NotFound);
        }

        MfaEnrollment enrollment = await mfa.BeginEnrollmentAsync(user, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new MfaEnrollmentResponse(enrollment.Secret, enrollment.ProvisioningUri));
    }

    private static async Task<Results<Ok<RecoveryCodesResponse>, ProblemHttpResult>> ConfirmAsync(
        [FromBody] MfaConfirmRequest request,
        IUserContext caller,
        MfaService mfa,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        User? user = await LoadCallerAsync(caller, db, cancellationToken).ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("Signed-in user not found.", statusCode: StatusCodes.Status404NotFound);
        }

        IReadOnlyCollection<string>? codes = await mfa
            .ConfirmAsync(user, request.Code, cancellationToken)
            .ConfigureAwait(false);

        if (codes is null)
        {
            return TypedResults.Problem(
                "That code did not match. Check the authenticator app and try again.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        return TypedResults.Ok(new RecoveryCodesResponse(codes));
    }

    private static async Task<Results<Ok<RecoveryCodesResponse>, ProblemHttpResult>> RegenerateAsync(
        IUserContext caller,
        MfaService mfa,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        User? user = await LoadCallerAsync(caller, db, cancellationToken).ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("Signed-in user not found.", statusCode: StatusCodes.Status404NotFound);
        }

        IReadOnlyCollection<string> codes = await mfa
            .ReplaceRecoveryCodesAsync(user, cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok(new RecoveryCodesResponse(codes));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DisableAsync(
        IUserContext caller,
        MfaService mfa,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        User? user = await LoadCallerAsync(caller, db, cancellationToken).ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("Signed-in user not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (user.MfaEnrollmentRequired)
        {
            return TypedResults.Problem(
                "An administrator requires multi-factor authentication on this account.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        await mfa.DisableAsync(user, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static Task<User?> LoadCallerAsync(
        IUserContext caller,
        AmsDbContext db,
        CancellationToken cancellationToken) =>
        db.Set<User>().FirstOrDefaultAsync(user => user.Id == caller.UserId, cancellationToken);
}
