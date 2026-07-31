using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Security;
using AMS.Api.Modules.Identity.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Identity.Features.ChangePassword;

/// <summary>The current password and the one to replace it with.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>
/// Lets a signed-in user change their own password.
/// </summary>
/// <remarks>
/// This endpoint's absence was a live defect. Sign-in sets and returns
/// <c>MustChangePassword</c>, and administration creates accounts with a
/// temporary one — so every such account was told to change its password by a
/// system that offered no way to do it. A flag with no exit is worse than no
/// flag.
/// <para>
/// Carries the credential rate-limit policy: it takes a password and is
/// therefore somewhere to guess one.
/// </para>
/// </remarks>
internal static class ChangePasswordEndpoint
{
    /// <summary>
    /// Shortest password accepted. Long enough to matter, short enough that
    /// nobody writes it on a card — length is the only property here worth
    /// enforcing, and composition rules mostly produce Password1!.
    /// </summary>
    private const int MinimumLength = 12;

    public static RouteGroupBuilder MapChangePassword(this RouteGroupBuilder group)
    {
        group.MapPost("/change-password", HandleAsync)
             .RequireAuthorization()
             .RequireRateLimiting(SecurityRegistrationExtensions.CredentialRateLimit)
             .WithName("ChangePassword")
             .WithSummary("Change the signed-in user's own password.");

        return group;
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        [FromBody] ChangePasswordRequest request,
        AmsDbContext db,
        IUserContext caller,
        IPasswordHasher<object> hasher,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < MinimumLength)
        {
            return TypedResults.Problem(
                $"The new password must be at least {MinimumLength} characters.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            return TypedResults.Problem(
                "The new password must be different from the current one.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        User? user = await db.Set<User>()
            .FirstOrDefaultAsync(candidate => candidate.Id == caller.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return TypedResults.Problem("Signed-in user not found.", statusCode: StatusCodes.Status404NotFound);
        }

        // The current password is required even though the caller is already
        // authenticated. A token left open on an unattended machine should not
        // be enough to take the account over permanently.
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword)
            == PasswordVerificationResult.Failed)
        {
            return TypedResults.Problem(
                "The current password is incorrect.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        user.MustChangePassword = false;

        // Existing tokens stay valid until they expire. Revoking them would need
        // a token blacklist, which is a different piece of work — worth doing,
        // and worth not pretending is already done.
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
